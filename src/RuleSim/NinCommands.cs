using System.Collections.Concurrent;
using Newtonsoft.Json;
using RaidReplay.Core.Encounters;
using RaidReplay.Core.Indexing;
using RaidReplay.Core.Loading;
using RaidReplay.Core.Model;
using WrathCombo.CustomRules;

/// <summary>
///     The Ninja replay's commands (2026-12-13, user: "build the model in RuleSim"). Every Ninja in every Dancing Mad pull (or --me
///     only) is replayed through the NIN rule files (the Spinning Edge button: the job's layers, then --select) and scored against
///     that Ninja's own logged play run through the same model (NinSim.ReplayLogged):
///
///   run       all|&lt;log&gt; nin [--me=HEX] [--rules=DIR] [--select=NIN_ST.json] [--set=a=b,...] [--ab=a=b,...] [--from=YYYYMMDD]
///             [--file=substr] [--zone=1363|any] [--min-active=60] [--until=P2] [--pos=geo|hit] [--tcj-break=0|1]
///             [--press=MS] [--queue=500] [--lag=MS] [--detail] [--fires] [--idle] [--lost] [--by-action [--phase=P5]]
///   timeline  &lt;log&gt; &lt;pull&gt; nin [--me=HEX] [--from=s --to=s] [--trace] [--set=a=b,...] [--pos=...] [--model] [--gauge-dump=FILE]
///
/// Score: potency x Kunai's Bane x Dokumori x other players' raid buffs. --pos: positionals from the log's geometry (geo) or
/// always hit (hit); the default is hit for an FFLogs rebuild (Network_39999_*, no usable facing) and geo for a real ACT log.
/// --tcj-break: Ten Chi Jin ends when the logged player moves and the rules see that movement (1, the default for a real ACT log), or
/// neither (0, the default for a rebuild, whose positions come only with events). --press / --queue / --lag: press the button every MS (default: every step),
/// queue a GCD pressed within --queue of the recast's end, and show the rules your statuses --lag late (NinSim.PressEveryMs):
/// a file that would make a Rabbit Medium live makes one here. --ab replays every pull a second
/// time with those defines on top of --set. The "model check" lines count what the logged play did that the model says is
/// impossible: near zero means the gauge, charges and procs follow the game.
/// </summary>
internal static class NinCommands
{
    public const byte NinJob = 30;
    private static string[] A = [];
    private static string Opt(string name, string def) => A.FirstOrDefault(a => a.StartsWith($"--{name}=")) is { } a ? a[(name.Length + 3)..] : def;
    private const string RepoRules = @"C:\Users\quanh\Workspace\WrathCombo\WrathCombo\CustomRules\Examples";
    private static readonly string LogsDir = Environment.GetEnvironmentVariable("RR_LOGS") is { Length: > 0 } rrLogs ? rrLogs : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Advanced Combat Tracker", "FFXIVLogs");
    private static readonly string CacheDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RaidReplay", "index");

    public static bool Handles(string[] args) => args.Length > 2 && args[0] is "run" or "timeline" or "plan" or "bursts" && (args[2] == "nin" || args.Contains("--job=nin") || args.Length > 3 && args[3] == "nin");

    public static int Main(string[] args, EncounterRegistry registry)
    {
        A = args;
        return args[0] == "timeline" ? Timeline(registry) : args[0] == "plan" ? PlanAudit(registry) : args[0] == "bursts" ? Bursts(registry) : Run(registry);
    }

    private static FileIndex Index(string path, EncounterRegistry reg)
    {
        var prev = IndexStore.Load(CacheDir, path);
        var idx = IndexStore.IndexFile(path, prev, new EncounterObserverFactory(reg), reg.HashFor);
        if (!ReferenceEquals(idx, prev)) IndexStore.Save(CacheDir, idx);
        return idx;
    }

    private static List<string> Logs(string spec)
    {
        if (spec != "all") return [File.Exists(spec) ? spec : Path.Combine(LogsDir, spec)];
        var from = Opt("from", "20260918");
        var only = Opt("file", "");
        return Directory.GetFiles(LogsDir, "Network_*.log")
            .Where(f => string.Compare(Path.GetFileNameWithoutExtension(f)[^8..], from, StringComparison.Ordinal) >= 0 && (only == "" || f.Contains(only)))
            .OrderBy(f => Path.GetFileNameWithoutExtension(f)[^8..]).ThenBy(f => f).ToList();
    }

    private static string SymbolsPath()
    {
        var p = Path.Combine(AppContext.BaseDirectory, "nin_symbols.json");
        return File.Exists(p) ? p : Path.Combine(Directory.GetCurrentDirectory(), "nin_symbols.json");
    }

    private static readonly ConcurrentDictionary<string, string> fileTexts = new();

    /// <summary> RuleEngine.FilesFor for a Ninja single-target mode (Spinning Edge): the job's layers for the button in name order, then --select. </summary>
    public static List<CompiledRuleSet> Compile(NinSim sim, string rulesDir, string set)
    {
        var symbols = new SimSymbols(SymbolsPath(), sim.Gauge);
        var selected = Opt("select", "NIN_ST.json");
        var layers = new List<CompiledRuleSet>(); var others = new List<CompiledRuleSet>();
        foreach (var path in Directory.GetFiles(rulesDir, "*.json").Order(StringComparer.OrdinalIgnoreCase))
        {
            var text = fileTexts.GetOrAdd(path, File.ReadAllText);
            var file = JsonConvert.DeserializeObject<RuleSetFile>(text);
            if (file is null || !string.Equals(file.Job, "NIN", StringComparison.OrdinalIgnoreCase)) continue;
            foreach (var kv in set.Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                var (k, v) = (kv[..kv.IndexOf('=')], kv[(kv.IndexOf('=') + 1)..]);
                if (file.Define.ContainsKey(k)) file.Define[k] = v;
            }
            var errors = new List<string>();
            var compiled = RuleSetCompiler.Compile(file, Path.GetFileNameWithoutExtension(path), symbols, _ => sim.Functions(), errors, NA.SpinningEdge);
            if (compiled is null) throw new InvalidOperationException($"{Path.GetFileName(path)} doesn't compile:\n    " + string.Join("\n    ", errors));
            var forButton = compiled.Replaces.Count == 0 || compiled.Replaces.Contains(NA.SpinningEdge);
            if (!forButton) continue;
            if (compiled.Layer) layers.Add(compiled);
            else if (Path.GetFileName(path).Equals(selected, StringComparison.OrdinalIgnoreCase)) others.Add(compiled);
        }
        if (others.Count == 0) throw new InvalidOperationException($"no Ninja rule file named {selected} in {rulesDir} (--rules, --select)");
        return layers.Concat(others).ToList();
    }

    private static readonly HashSet<string> Weaponskills = new(StringComparer.OrdinalIgnoreCase)
        { "Spinning Edge", "Gust Slash", "Aeolian Edge", "Armor Crush", "Throwing Dagger", "Phantom Kamaitachi", "Forked Raiju", "Fleeting Raiju" };
    private static readonly HashSet<string> GcdLike = new(Weaponskills, StringComparer.OrdinalIgnoreCase)
        { "Ten", "Chi", "Jin", "Fuma Shuriken", "Katon", "Raiton", "Hyoton", "Huton", "Doton", "Suiton", "Goka Mekkyaku", "Hyosho Ranryu", "Rabbit Medium", "Death Blossom", "Hakke Mujinsatsu" };

    /// <summary> Median gap after a weaponskill to the logged Ninja's next GCD action (1.9-2.4 s), else 2120. </summary>
    private static int MeasureGcd(World w)
    {
        var l = w.R.Actions.Where(a => a.Source.Id == w.Me.Id && GcdLike.Contains(a.Name)).GroupBy(a => a.Sequence != 0 ? (long)a.Sequence : ((long)a.ActionId << 32) + a.T)
            .Select(g => g.First()).OrderBy(a => a.T).ToList();
        var iv = l.Zip(l.Skip(1), (a, b) => (a.Name, D: b.T - a.T)).Where(x => Weaponskills.Contains(x.Name) && x.D is >= 1900 and <= 2400).Select(x => x.D).OrderBy(x => x).ToList();
        return iv.Count >= 5 ? iv[iv.Count / 2] : 2120;
    }

    /// <summary> The countdown the replay gets: the pull's (up to 30 s), else 0. </summary>
    private static int StartMs(PullSummary s) => s.CountdownSeconds > 0 ? -Math.Min(s.CountdownSeconds, 30) * 1000 : 0;

    private static int EndOf(PullReplay r)
    {
        var until = Opt("until", "");
        if (until == "") return r.EndMs;
        var phases = r.Phases.Where(p => !p.IsSegment).OrderBy(p => p.StartMs).ToList();
        var i = phases.FindIndex(p => p.Name.Split(' ')[0].Equals(until, StringComparison.OrdinalIgnoreCase));
        return i >= 0 && i + 1 < phases.Count ? Math.Min(r.EndMs, phases[i + 1].StartMs) : r.EndMs;
    }

    private static bool PosHit(string path) => Opt("pos", Path.GetFileName(path).StartsWith("Network_39999") ? "hit" : "geo") == "hit";

    public sealed record NinRun(double Pot, double PotInKunai, int Gcds, Dictionary<string, int> Uses, Dictionary<string, int> InKunai, Dictionary<string, int> Fires,
        Dictionary<string, int> Lost, Dictionary<string, int> Violations, Dictionary<string, double> PhasePot, Dictionary<string, int> IdleMs, List<int> KunaiAt,
        int NinkiWasted, int KazematoiWasted, int RaijuLost, int MudrasBroken, int TcjBroken, int BunshinLeft, double MudraCapS, int PosMissed, int Positionals,
        int Unmodelled, double ActiveMin, double BusyMin, double OutOfMeleeMin, Dictionary<string, double> PotBy, Dictionary<string, int> NoHit, int Rabbits, int QueuedFired, (int Actual, int ToEdge, int ToCentre) Aoe);

    private static NinSim Reported(NinSim sim, World w) { RetainReport.Add("NIN", w, Math.Min(w.R.EndMs, sim.T), sim.Damage.Select(d => (d.T, d.Name, d.Potency * d.Mult))); return sim; }

    private static NinRun Summarize(NinSim sim, World w) => new(
        sim.Damage.Sum(d => d.Potency * d.Mult), sim.Damage.Where(d => d.InKunai).Sum(d => d.Potency * d.Mult), sim.Gcds, new(sim.Uses), new(sim.UsesInKunai), new(sim.RuleFires),
        new(sim.Expired), new(sim.Violations),
        sim.Damage.GroupBy(d => w.R.PhaseAt(d.T)).ToDictionary(g => g.Key, g => g.Sum(d => d.Potency * d.Mult)),
        sim.Idle.GroupBy(i => i.Reason).ToDictionary(g => g.Key, g => g.Sum(i => i.Ms)), sim.KunaiAt.ToList(),
        sim.NinkiWasted, sim.KazematoiWasted, sim.RaijuLost, sim.MudrasBroken, sim.TcjBroken, sim.BunshinLeft, sim.MudraCapMs / 1000.0,
        sim.Positionals.Count(p => p.Needed && !p.Geometry && !p.TrueNorth), sim.Positionals.Count, sim.Unmodelled,
        sim.AvailMs / 60000.0, sim.BusyMs / 60000.0, sim.OutOfMeleeMs / 60000.0,
        sim.Damage.Where(d => Opt("phase", "") is var ph && (ph == "" || w.R.PhaseAt(d.T).StartsWith(ph, StringComparison.OrdinalIgnoreCase))).GroupBy(d => d.Name).ToDictionary(g => g.Key, g => g.Sum(d => d.Potency * d.Mult)), new(sim.NoHit), sim.Rabbits, sim.QueuedFired, sim.AoeCheck);

    /// <summary> Ten Chi Jin ends on logged movement: on for a real ACT log, off for an FFLogs rebuild (its positions come only with events). </summary>
    private static bool TcjBreak(string path) => Opt("tcj-break", Path.GetFileName(path).StartsWith("Network_39999") ? "0" : "1") == "1";

    private static NinSim NewSim(World w, int gcd, string path) => new(w, gcd)
    {
        PosAlways = PosHit(path), TcjBreaksOnMove = TcjBreak(path), StillAlways = !TcjBreak(path),
        PressEveryMs = int.Parse(Opt("press", "0")), QueueMs = int.Parse(Opt("queue", "500")), StatusLagMs = int.Parse(Opt("lag", "0")),
    };

    private static (NinRun Run, NinSim Sim) Simulate(PullSummary s, World w, PullReplay r, string rulesDir, string set, int gcd, string path, bool trace = false, int from = 0, int to = 0)
    {
        var sim = NewSim(w, gcd, path);
        sim.Trace = trace; sim.TraceFrom = from; sim.TraceTo = to;
        var files = Compile(sim, rulesDir, set);
        sim.T = StartMs(s);
        var end = EndOf(r);
        while (sim.T < end)
        {
            sim.Press(files);
            var next = Math.Min(sim.NextWake(20), end);
            if (next <= sim.T) break;
            sim.Advance(next - sim.T);
        }
        return (Summarize(Reported(sim, w), w), sim);
    }

    private static (NinRun Run, NinSim Sim) Logged(World w, PullReplay r, int gcd, string path)
    {
        var sim = NewSim(w, gcd, path);
        sim.ReplayLogged(EndOf(r));
        return (Summarize(sim, w), sim);
    }

    public sealed record Outcome(string Key, string Name, uint Id, int GcdMs, double EndS, NinRun Real, NinRun Base, NinRun? Alt, string Phase);

    private static Outcome One(PullSummary s, Actor nin, PullReplay r, string rulesDir, string key, string path)
    {
        var w = new World(r, nin.Id);
        var gcd = MeasureGcd(w);
        var set = Opt("set", "");
        var ab = Opt("ab", "");
        var real = Logged(w, r, gcd, path).Run;
        var b = Simulate(s, w, r, rulesDir, set, gcd, path).Run;
        var alt = ab == "" ? null : Simulate(s, w, r, rulesDir, set == "" ? ab : set + "," + ab, gcd, path).Run;
        var end = EndOf(r);
        return new Outcome(key, nin.Name, nin.Id, gcd, end / 1000.0, real, b, alt, r.PhaseAt(end - 1));
    }

    private static readonly string[] Shown =
    [
        "Kunai's Bane", "Dokumori", "Kassatsu", "Hyosho Ranryu", "Goka Mekkyaku", "Ten Chi Jin", "Tenri Jindo", "Meisui", "Bunshin", "Phantom Kamaitachi",
        "Dream Within a Dream", "Raiton", "Suiton", "Fuma Shuriken", "Huton", "Katon", "Hyoton", "Rabbit Medium", "Fleeting Raiju", "Forked Raiju", "Bhavacakra", "Zesho Meppo",
        "Hellfrog Medium", "Deathfrog Medium", "Spinning Edge", "Gust Slash", "Aeolian Edge", "Armor Crush", "Throwing Dagger", "Bunshin shadow", "True North", "Feint", "Shade Shift",
    ];

    private static int Run(EncounterRegistry registry)
    {
        var rulesDir = Opt("rules", RepoRules);
        var minActive = double.Parse(Opt("min-active", "60")) / 60;
        var zone = Opt("zone", "1363");
        uint? me = Opt("me", "") is { Length: > 0 } m ? Convert.ToUInt32(m, 16) : null;
        var jobs = new List<(PullSummary S, string Key, string Path)>();
        foreach (var path in Logs(A[1]))
        {
            FileIndex idx;
            try { idx = Index(path, registry); } catch (Exception e) { Console.Error.WriteLine($"{path}: {e.Message}"); continue; }
            foreach (var s in idx.Pulls.Where(p => (zone == "any" || p.ZoneId.ToString() == zone) && p.HasDirector && p.EndTicks - p.StartTicks > 15 * TimeSpan.TicksPerSecond
                                                    && p.Party.Any(x => x.Job == NinJob && (me is null || x.Id == me))))
                jobs.Add((s, $"{Path.GetFileNameWithoutExtension(path)[^8..]}_{s.Ordinal:D3}", path));
        }
        Console.Error.WriteLine($"{jobs.Count} pulls; rules {rulesDir}; select {Opt("select", "NIN_ST.json")}; set {Opt("set", "-")}; ab {Opt("ab", "-")}");
        var results = new ConcurrentBag<Outcome>();
        var done = 0;
        Parallel.ForEach(jobs, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 2) }, job =>
        {
            PullReplay r;
            try { r = PullLoader.Load(job.S, null, registry); } catch { return; }
            var nins = r.Party.Count > 0 ? r.Party : r.Players.ToList();
            foreach (var g in nins.Where(x => x.Job == NinJob && (me is null || x.Id == me)))
            {
                try { results.Add(One(job.S, g, r, rulesDir, job.Key, job.Path)); }
                catch (InvalidOperationException e) { Console.Error.WriteLine(e.Message); Environment.Exit(2); }
                catch (Exception e) { Console.Error.WriteLine($"{job.Key} {g.Name}: {e.GetType().Name} {e.Message}\n{e.StackTrace}"); }
            }
            if (Interlocked.Increment(ref done) % 50 == 0) Console.Error.WriteLine($"  {done}/{jobs.Count}");
        });
        var R = results.Where(o => o.Base.ActiveMin >= minActive && o.Real.Pot > 0).OrderBy(o => o.Key).ThenBy(o => o.Name).ToList();
        Console.WriteLine($"\n{R.Count} Ninja pulls with >= {minActive * 60:0} s active ({results.Count} total), rules {Path.GetFileName(rulesDir)} / {Opt("select", "NIN_ST.json")}, set {Opt("set", "-")}");
        if (R.Count == 0) return 0;
        if (A.Contains("--detail"))
            foreach (var o in R)
                Console.WriteLine($"{o.Key} {o.Name,-20} gcd {o.GcdMs} {o.Base.ActiveMin,5:0.0}m {o.Phase,-22} pot/min rules {o.Base.Pot / o.Base.ActiveMin,7:0} logged {o.Real.Pot / o.Base.ActiveMin,7:0} ({100 * (o.Base.Pot / o.Real.Pot - 1),+6:0.0}%)" +
                    (o.Alt is { } alt ? $"  alt {alt.Pot / o.Base.ActiveMin,7:0} ({100 * (alt.Pot / o.Base.Pot - 1),+6:0.00}%)" : "") + $"  gcd {o.Base.Gcds}/{o.Real.Gcds}  Kunai's Bane {o.Base.KunaiAt.Count}/{o.Real.KunaiAt.Count}");

        Console.WriteLine($"{"Ninja",-22} {"pulls",5} {"min",6} {"pot/min rules",13} {"logged",7} {"diff",7} {"GCD/min rules",13} {"logged",6} {"in Kunai rules",14} {"logged",6}");
        void Line(string name, List<Outcome> L)
        {
            var act = L.Sum(o => o.Base.ActiveMin);
            double sp = L.Sum(o => o.Base.Pot), rp = L.Sum(o => o.Real.Pot);
            Console.WriteLine($"{name,-22} {L.Count,5} {act,6:0} {sp / act,13:0} {rp / act,7:0} {100 * (sp / rp - 1),+6:0.0}% {L.Sum(o => o.Base.Gcds) / act,13:0.00} {L.Sum(o => o.Real.Gcds) / act,6:0.00} " +
                              $"{100 * L.Sum(o => o.Base.PotInKunai) / sp,13:0.0}% {100 * L.Sum(o => o.Real.PotInKunai) / rp,5:0.0}%");
        }
        foreach (var g in R.GroupBy(o => o.Name).OrderByDescending(g => g.Count()).ThenBy(g => g.Key)) Line(g.Key, g.ToList());
        if (R.Select(o => o.Name).Distinct().Count() > 1) Line("ALL", R);

        var n = (double)R.Count;
        Console.WriteLine($"\nper pull, rules / logged (inside Kunai's Bane in brackets):");
        foreach (var name in Shown)
        {
            double b = R.Sum(o => o.Base.Uses.GetValueOrDefault(name)) / n, l = R.Sum(o => o.Real.Uses.GetValueOrDefault(name)) / n;
            if (name == "Bunshin shadow") { b = R.Sum(o => o.Base.Uses.GetValueOrDefault("Bunshin") * 5 - o.Base.BunshinLeft) / n; l = R.Sum(o => o.Real.Uses.GetValueOrDefault("Bunshin") * 5 - o.Real.BunshinLeft) / n; }
            if (b == 0 && l == 0) continue;
            double bk = R.Sum(o => o.Base.InKunai.GetValueOrDefault(name)) / n, lk = R.Sum(o => o.Real.InKunai.GetValueOrDefault(name)) / n;
            Console.WriteLine($"  {name,-22} {b,6:0.0} / {l,6:0.0}" + (name == "Bunshin shadow" ? "" : $"   [{bk,5:0.0} / {lk,5:0.0}]"));
        }
        string Phases(Func<Outcome, NinRun> pick) => string.Join("  ", R.SelectMany(o => pick(o).PhasePot).GroupBy(kv => kv.Key.Split(' ')[0]).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Sum(kv => kv.Value) / n:0}"));
        Console.WriteLine($"\npotency per pull by phase: rules  {Phases(o => o.Base)}");
        Console.WriteLine($"                           logged {Phases(o => o.Real)}");
        string Losses(Func<Outcome, NinRun> pick) =>
            $"Ninki over the cap {R.Sum(o => pick(o).NinkiWasted) / n:0.0}, Kazematoi over the cap {R.Sum(o => pick(o).KazematoiWasted) / n:0.0}, Raiju stacks lost {R.Sum(o => pick(o).RaijuLost) / n:0.0}, " +
            $"Bunshin stacks unused {R.Sum(o => pick(o).BunshinLeft) / n:0.0}, mudras broken {R.Sum(o => pick(o).MudrasBroken) / n:0.0}, Ten Chi Jin broken by movement {R.Sum(o => pick(o).TcjBroken) / n:0.0}, " +
            $"both mudra charges up {R.Sum(o => pick(o).MudraCapS) / n:0} s, positionals missed {R.Sum(o => pick(o).PosMissed) / n:0.0} of {R.Sum(o => pick(o).Positionals) / n:0.0}, " +
            $"Rabbit Medium {R.Sum(o => pick(o).Rabbits) / n:0.0}";
        Console.WriteLine($"\nlosses per pull, rules:  {Losses(o => o.Base)}");
        Console.WriteLine($"                 logged: {Losses(o => o.Real)}");
        Console.WriteLine($"time per pull: active {R.Sum(o => o.Base.ActiveMin) / n:0.00} min; GCD rolling rules {100 * R.Sum(o => o.Base.BusyMin) / R.Sum(o => o.Base.ActiveMin):0.0}%; out of melee (the logged position) {100 * R.Sum(o => o.Base.OutOfMeleeMin) / R.Sum(o => o.Base.ActiveMin):0.0}%");
        if (Opt("press", "0") != "0" || Opt("lag", "0") != "0")
            Console.WriteLine($"pressing: every {Opt("press", "0")} ms, queue {Opt("queue", "500")} ms, statuses seen {Opt("lag", "0")} ms late; presses that went out from the queue per pull {R.Sum(o => o.Base.QueuedFired) / n:0}");
        Console.WriteLine($"Kunai's Bane at (s): rules  {string.Join(" ", R[0].Base.KunaiAt.Select(t => $"{t / 1000.0:0}"))}");
        Console.WriteLine($"   ({R[0].Key} {R[0].Name})  logged {string.Join(" ", R[0].Real.KunaiAt.Select(t => $"{t / 1000.0:0}"))}");
        var viol = R.SelectMany(o => o.Real.Violations).GroupBy(kv => kv.Key).Select(g => $"{g.Key} x{g.Sum(x => x.Value)}").ToList();
        Console.WriteLine($"model check (the logged play through the model, {R.Count} pulls): {(viol.Count == 0 ? "nothing impossible" : string.Join("; ", viol))}");
        Console.WriteLine($"area attacks (logged): enemies really hit {R.Sum(o => o.Real.Aoe.Actual)}; by centre in the radius (the model's rule) {R.Sum(o => o.Real.Aoe.ToCentre)}, by hitbox edge {R.Sum(o => o.Real.Aoe.ToEdge)}");
        var noHit = R.SelectMany(o => o.Real.NoHit).GroupBy(kv => kv.Key).Select(g => $"{g.Key} x{g.Sum(x => x.Value)}").ToList();
        if (noHit.Count > 0) Console.WriteLine($"logged attacks with no damage in the log (not scored): {string.Join(", ", noHit)}");
        var simViol = R.SelectMany(o => o.Base.Violations).GroupBy(kv => kv.Key).Select(g => $"{g.Key} x{g.Sum(x => x.Value)}").ToList();
        if (simViol.Count > 0) Console.WriteLine($"model check (the rules' run): {string.Join("; ", simViol)}");
        Console.WriteLine($"unmodelled presses per pull: {R.Average(o => (double)o.Base.Unmodelled):0}");

        if (R.Any(o => o.Alt is not null))
        {
            Console.WriteLine($"\nA/B: --ab={Opt("ab", "")} (alt) against the base (same pulls)");
            void Ab(string name, List<Outcome> L)
            {
                if (L.Count == 0) return;
                var act = L.Sum(o => o.Base.ActiveMin);
                double b = L.Sum(o => o.Base.Pot), a = L.Sum(o => o.Alt!.Pot);
                var better = L.Count(o => o.Alt!.Pot > o.Base.Pot + 1); var worse = L.Count(o => o.Alt!.Pot < o.Base.Pot - 1);
                Console.WriteLine($"  {name,-30} {L.Count,4} pulls {act,6:0} min: pot/min base {b / act,7:0} alt {a / act,7:0} ({100 * (a / b - 1),+6:0.00}% alt vs base); alt better in {better}, worse in {worse}");
            }
            Ab("all", R);
            Ab("pulls under 3:20 (Phase 1)", R.Where(o => o.EndS < 200).ToList());
            Ab("pulls 3:20 to 9:00", R.Where(o => o.EndS is >= 200 and < 540).ToList());
            Ab("pulls 9:00 or more", R.Where(o => o.EndS >= 540).ToList());
            Console.WriteLine($"  losses, alt: {Losses(o => o.Alt!)}");
        }
        if (A.Contains("--by-action"))
        {
            Console.WriteLine("\npotency per pull by action, rules / logged:");
            foreach (var name in R.SelectMany(o => o.Base.PotBy.Keys.Concat(o.Real.PotBy.Keys)).Distinct().OrderByDescending(k => R.Sum(o => o.Real.PotBy.GetValueOrDefault(k) + o.Base.PotBy.GetValueOrDefault(k))))
                Console.WriteLine($"  {name,-22} {R.Sum(o => o.Base.PotBy.GetValueOrDefault(name)) / n,9:0} / {R.Sum(o => o.Real.PotBy.GetValueOrDefault(name)) / n,9:0}");
        }
        if (A.Contains("--lost"))
        {
            Console.WriteLine("\nlost or run out, per pull (rules):");
            foreach (var g in R.SelectMany(o => o.Base.Lost).GroupBy(kv => kv.Key).OrderByDescending(g => g.Sum(x => x.Value)))
                Console.WriteLine($"  {g.Sum(x => x.Value) / n,6:0.0} {g.Key}");
        }
        if (A.Contains("--idle"))
        {
            Console.WriteLine("\nGCD free and nothing pressed, s per pull (rules), by reason:");
            foreach (var g in R.SelectMany(o => o.Base.IdleMs).GroupBy(kv => kv.Key).OrderByDescending(g => g.Sum(x => x.Value)).Take(25))
                Console.WriteLine($"  {g.Sum(x => x.Value) / 1000.0 / n,7:0.0} {g.Key}");
        }
        if (A.Contains("--fires"))
        {
            Console.WriteLine("\nrule fires per pull:");
            foreach (var g in R.SelectMany(o => o.Base.Fires).GroupBy(kv => kv.Key).OrderByDescending(g => g.Sum(x => x.Value)))
                Console.WriteLine($"  {g.Sum(x => x.Value) / n,7:0.0} {g.Key}");
        }
        return 0;
    }

    /// <summary>
    ///     plan &lt;log&gt; nin [--me=HEX] [--slot=1|2] [--rules=DIR] [--zone=1363]: every window of the Dancing Mad plan layer
    ///     (DMU_Mit_NIN.json: the d1* / d2* Feint defines and the s* Shade Shift defines) against what the logged player did.
    ///     The logged play runs through the model; every 100 ms the plan's own defines are read, so a window is exactly when the
    ///     rule file says it is. For each window that opened: pressed (and when), or not, with what stood in the way for how
    ///     long: the cooldown, a mudra or Ten Chi Jin (the plan stands aside), another Feint on the target, dead, no target, or
    ///     nothing ("free": the button wasn't pressed, or no weave slot came). The melee slot is taken from the Feints the
    ///     player really pressed unless --slot says. User, 2026-12-14: an audit means every plan window checked.
    /// </summary>
    private static int PlanAudit(EncounterRegistry registry)
    {
        var rulesSrc = Opt("rules", RepoRules);
        var zone = Opt("zone", "1363");
        uint? me = Opt("me", "") is { Length: > 0 } m ? Convert.ToUInt32(m, 16) : null;
        var dir = Path.Combine(Path.GetTempPath(), $"rulesim_plan_{Environment.ProcessId}");
        Directory.CreateDirectory(dir);
        foreach (var f in new[] { "NIN_ST.json", "DMU_Mit_NIN.json" }) File.Copy(Path.Combine(rulesSrc, f), Path.Combine(dir, f), true);
        File.WriteAllText(Path.Combine(dir, "ZZ_probe.json"), """
            { "name": "probe", "job": "NIN", "layer": true, "replaces": ["SpinningEdge"],
              "define": { "pFeintCd": "cd(Feint)", "pShadeCd": "cd(ShadeShift)", "pFeintUp": "debuffAny(Feint)", "pTarget": "hasTarget",
                          "pMudra": "buff(Mudra)", "pTcj": "buff(TenChiJin)" },
              "rules": [ { "name": "x", "action": "Wait", "when": "0" } ] }
            """);
        string F(double t) => $"{(int)(t / 60)}:{t % 60:00.0}";
        var total = new Dictionary<string, int[]>();   // window -> opened, pressed, cooldown, other Feint, mudra/TCJ, dead/no target, free
        foreach (var path in Logs(A[1]))
        {
            var idx = Index(path, registry);
            foreach (var s in idx.Pulls.Where(p => (zone == "any" || p.ZoneId.ToString() == zone) && p.HasDirector && p.EndTicks - p.StartTicks > 30 * TimeSpan.TicksPerSecond
                                                   && p.Party.Any(x => x.Job == NinJob && (me is null || x.Id == me))))
            {
                var r = PullLoader.Load(s, null, registry);
                var party = r.Party.Count > 0 ? r.Party : r.Players.ToList();
                var meId = me ?? party.First(p => p.Job == NinJob).Id;
                var w = new World(r, meId);
                var sim = NewSim(w, MeasureGcd(w), path);
                var simMode = A.Any(a => a.StartsWith("--sim"));
                var files = Compile(sim, dir, simMode ? $"optMeleeSlot={Opt("slot", "1")},{Opt("set", "")}" : "");
                var plan = files.First(f => f.Defines.Any(d => d.Name == "feintWhen"));
                var probe = files.First(f => f.Defines.Any(d => d.Name == "pFeintCd")).Defines.ToDictionary(d => d.Name, d => d.Value);
                var wins = plan.Defines.Where(d => System.Text.RegularExpressions.Regex.IsMatch(d.Name, "^(d[12][a-zA-Z]|s[A-Z])")).ToList();
                var open = new Dictionary<string, List<(int From, int To)>>();
                var state = new List<(int T, bool Cd, bool ShadeCd, bool FeintUp, bool Busy, bool Away)>();
                var was = new Dictionary<string, bool>();
                sim.OnStep = () =>
                {
                    if (sim.T < 0) return;
                    foreach (var d in wins)
                    {
                        var on = d.Value() != 0;
                        if (on && !was.GetValueOrDefault(d.Name)) (open.TryGetValue(d.Name, out var l) ? l : open[d.Name] = []).Add((sim.T, sim.T));
                        else if (on) open[d.Name][^1] = (open[d.Name][^1].From, sim.T);
                        was[d.Name] = on;
                    }
                    state.Add((sim.T, probe["pFeintCd"]() > 0.05, probe["pShadeCd"]() > 0.05, probe["pFeintUp"]() != 0, probe["pMudra"]() != 0 || probe["pTcj"]() != 0,
                        w.Dead(w.Me, sim.T) || probe["pTarget"]() == 0));
                };
                var end = EndOf(r);
                List<(int T, string Name)> mine;
                if (simMode)
                {
                    // --sim: the rule files themselves play the pull (slot from --slot), so every window of a whole kill is tried.
                    sim.T = StartMs(s);
                    var nextSample = 0;
                    while (sim.T < end)
                    {
                        sim.Press(files);
                        var next = Math.Min(sim.NextWake(20), end);
                        if (next <= sim.T) break;
                        sim.Advance(next - sim.T);
                        if (sim.T >= nextSample) { sim.OnStep!(); nextSample = sim.T + sim.StepMs; }
                    }
                    mine = sim.Log.Where(e => e.T >= 0).Select(e => (e.T, e.What)).ToList();
                }
                else
                {
                    sim.ReplayLogged(end);
                    mine = r.Actions.Where(a => a.Source.Id == meId && a.T >= 0 && a.Name != "attack").GroupBy(a => a.Sequence != 0 ? (long)a.Sequence : ((long)a.ActionId << 32) + a.T)
                        .Select(g => g.First()).OrderBy(a => a.T).Select(a => (a.T, a.Name)).ToList();
                }
                var feints = mine.Where(a => a.Name == "Feint").Select(a => a.T).ToList();
                var shades = mine.Where(a => a.Name == "Shade Shift").Select(a => a.T).ToList();
                int In(string prefix) => feints.Count(t => open.Where(kv => kv.Key.StartsWith(prefix)).SelectMany(kv => kv.Value).Any(iv => t >= iv.From - 1500 && t <= iv.To + 1500));
                var slot = Opt("slot", "") is { Length: > 0 } sl ? int.Parse(sl) : In("d2") > In("d1") ? 2 : 1;
                Console.WriteLine($"\n===== {Path.GetFileNameWithoutExtension(path)[^8..]} #{s.Ordinal} {w.Me.Name}  {F(end / 1000.0)}  melee slot M{slot}"
                    + $" ({(simMode ? "the rule files playing" : Opt("slot", "") != "" ? "--slot" : $"from the Feints pressed: {In("d1")} in M1's windows, {In("d2")} in M2's")}); Feint x{feints.Count}, Shade Shift x{shades.Count}");
                var rows = new List<(int T, string Line)>();
                foreach (var (name, ivs) in open)
                {
                    var isFeint = name[0] == 'd';
                    if (isFeint && !name.StartsWith($"d{slot}")) continue;
                    var presses = isFeint ? feints : shades;
                    foreach (var iv in ivs)
                    {
                        var t = total.TryGetValue(name, out var tt) ? tt : total[name] = new int[7];
                        t[0]++;
                        var st = state.Where(x => x.T >= iv.From && x.T <= iv.To).ToList();
                        var len = (iv.To - iv.From + sim.StepMs) / 1000.0;
                        var press = presses.Where(p => p >= iv.From - 600 && p <= iv.To + 1200).Select(p => (int?)p).FirstOrDefault();
                        if (press is { } pt)
                        {
                            t[1]++;
                            rows.Add((iv.From, $"   ok      {(isFeint ? "Feint" : "Shade Shift"),-11} {name,-16} {F(iv.From / 1000.0)}-{F(iv.To / 1000.0)} ({len:0.0} s)  pressed {F(pt / 1000.0)}"));
                            continue;
                        }
                        double Sec(Func<(int T, bool Cd, bool ShadeCd, bool FeintUp, bool Busy, bool Away), bool> f) => st.Count(f) * sim.StepMs / 1000.0;
                        double cd = Sec(x => isFeint ? x.Cd : x.ShadeCd), other = isFeint ? Sec(x => !x.Cd && x.FeintUp) : 0, away = Sec(x => x.Away),
                            busy = Sec(x => !(isFeint ? x.Cd : x.ShadeCd) && !(isFeint && x.FeintUp) && !x.Away && x.Busy),
                            free = Sec(x => !(isFeint ? x.Cd : x.ShadeCd) && !(isFeint && x.FeintUp) && !x.Away && !x.Busy);
                        var nothing = !mine.Any(a => a.T >= iv.From && a.T <= iv.To + 500);
                        var why = cd >= len - 0.15 ? "on cooldown" : other >= len - cd - 0.35 ? "another Feint on the target" : away >= len - 0.15 ? "dead or no target"
                            : nothing ? "dead or no target (nothing at all was pressed in it)" : free < 0.65 && busy > 0 ? "MUDRA / TEN CHI JIN in the way" : "FREE but not pressed";
                        t[why == "on cooldown" ? 2 : why.StartsWith("another") ? 3 : why.StartsWith("MUDRA") ? 4 : why.StartsWith("dead") ? 5 : 6]++;
                        var during = string.Join(", ", mine.Where(a => a.T >= iv.From - 2500 && a.T <= iv.To + 1500).Select(a => $"{a.Name}{(a.T - iv.From) / 1000.0:+0.0;-0.0}"));
                        rows.Add((iv.From, $"   MISSED  {(isFeint ? "Feint" : "Shade Shift"),-11} {name,-16} {F(iv.From / 1000.0)}-{F(iv.To / 1000.0)} ({len:0.0} s)  {why}:"
                            + $" cooldown {cd:0.0} s, other Feint {other:0.0}, mudra/TCJ {busy:0.0}, dead/no target {away:0.0}, free {free:0.0}  [{during}]"));
                    }
                }
                foreach (var (_, line) in rows.OrderBy(x => x.T)) Console.WriteLine(line);
                // presses outside every window of the slot
                foreach (var p in feints.Where(p => !open.Where(kv => kv.Key.StartsWith($"d{slot}")).SelectMany(kv => kv.Value).Any(iv => p >= iv.From - 600 && p <= iv.To + 1200)))
                    Console.WriteLine($"   extra   Feint at {F(p / 1000.0)} outside M{slot}'s windows");
                foreach (var p in shades.Where(p => !open.Where(kv => kv.Key[0] == 's').SelectMany(kv => kv.Value).Any(iv => p >= iv.From - 600 && p <= iv.To + 1200)))
                    Console.WriteLine($"   extra   Shade Shift at {F(p / 1000.0)} outside the plan's windows");
            }
        }
        Console.WriteLine("\n===== all pulls: window, opened, pressed, then not pressed because: cooldown / another Feint / mudra or Ten Chi Jin / dead or no target / free");
        foreach (var (name, t) in total.OrderBy(kv => kv.Key))
            Console.WriteLine($"   {name,-16} opened {t[0],3}  pressed {t[1],3}  cooldown {t[2],3}  other Feint {t[3],3}  MUDRA/TCJ {t[4],3}  dead {t[5],3}  FREE {t[6],3}");
        try { Directory.Delete(dir, true); } catch { }
        return 0;
    }

    private static readonly string[] BurstActions = ["Kunai's Bane", "Dokumori", "Kassatsu", "Hyosho Ranryu", "Goka Mekkyaku", "Ten Chi Jin", "Meisui", "Zesho Meppo",
        "Tenri Jindo", "Dream Within a Dream", "Bunshin", "Phantom Kamaitachi"];

    /// <summary>
    ///     bursts &lt;log&gt; &lt;pull&gt; nin [--me=HEX] [--set=...] [--rules=DIR] [--min-buffs=2]: where the rule files put the big
    ///     cooldowns against the party's 2-minute windows. A window is every stretch with --min-buffs or more of the other
    ///     players' raid buffs up (on you, or debuffs on your target). Per window: its time, and each Kunai's Bane, Dokumori,
    ///     Kassatsu, Hyosho Ranryu / Goka Mekkyaku, Ten Chi Jin, Meisui, Zesho Meppo, Tenri Jindo, Dream Within a Dream,
    ///     Bunshin and Phantom Kamaitachi pressed in it (seconds after it opened). Then what was pressed outside every window,
    ///     with whether Kunai's Bane was up. Run it twice with --set to see what a change moves out of the windows
    ///     (2026-12-14, user: "See that your fix does not take high potency cooldowns out of the 2 minute burst window").
    /// </summary>
    private static int Bursts(EncounterRegistry registry)
    {
        var path = Logs(A[1])[0];
        var idx = Index(path, registry);
        if (A[2] == "all")
        {
            // every Ninja pull of the log that lasted --min-len seconds (150): one block each
            var minLen = double.Parse(Opt("min-len", "150"));
            foreach (var p in idx.Pulls.Where(p => p.HasDirector && (p.EndTicks - p.StartTicks) / (double)TimeSpan.TicksPerSecond >= minLen && p.Party.Any(x => x.Job == NinJob)))
                BurstsOne(registry, path, idx.Pulls.First(q => q.Ordinal == p.Ordinal));
            return 0;
        }
        return BurstsOne(registry, path, idx.Pulls.First(p => p.Ordinal == int.Parse(A[2])));
    }

    private static int BurstsOne(EncounterRegistry registry, string path, PullSummary s)
    {
        var ordinal = s.Ordinal;
        var r = PullLoader.Load(s, null, registry);
        var party = r.Party.Count > 0 ? r.Party : r.Players.ToList();
        var meId = Opt("me", "") is { Length: > 0 } m ? Convert.ToUInt32(m, 16) : party.First(p => p.Job == NinJob).Id;
        var w = new World(r, meId);
        var (run, sim) = Simulate(s, w, r, Opt("rules", RepoRules), Opt("set", ""), MeasureGcd(w), path);
        var end = EndOf(r);
        var need = int.Parse(Opt("min-buffs", "2"));
        var wins = new List<(int From, int To)>();
        for (var t = 0; t < end; t += 250)
        {
            if (w.RaidBuffs(w.Target(t), t).Count < need) continue;
            if (wins.Count > 0 && t - wins[^1].To <= 3000) wins[^1] = (wins[^1].From, t);
            else wins.Add((t, t));
        }
        wins = wins.Where(x => x.To - x.From >= 5000).ToList();
        string F(int t) => $"{t / 60000}:{t % 60000 / 1000.0:00.0}";
        bool Kunai(int t) => run.KunaiAt.Any(k => t >= k && t <= k + 16250);
        var acts = sim.Log.Where(e => e.T >= 0 && BurstActions.Contains(e.What)).Select(e => (e.T, e.What)).ToList();
        Console.WriteLine($"{Path.GetFileNameWithoutExtension(path)[^8..]} #{ordinal} {w.Me.Name}; set {Opt("set", "-")}; windows = {need}+ party raid buffs up");
        var inside = new HashSet<(int, string)>();
        foreach (var (from, to) in wins)
        {
            var mine = acts.Where(a => a.T >= from - 1000 && a.T <= to).ToList();
            foreach (var a in mine) inside.Add(a);
            Console.WriteLine($"  window {F(from)}-{F(to)} ({r.PhaseAt(from)[..2]}): " + string.Join(", ", mine.Select(a => $"{a.What} {(a.T - from) / 1000.0:+0.0;-0.0}")));
        }
        var outside = acts.Where(a => !inside.Contains(a)).ToList();
        Console.WriteLine("  outside every window:");
        foreach (var g in outside.GroupBy(a => a.What).OrderBy(g => Array.IndexOf(BurstActions, g.Key)))
            Console.WriteLine($"    {g.Key,-22} x{g.Count(),2}: " + string.Join(", ", g.Select(a => $"{F(a.T)}{(Kunai(a.T) ? "" : " (no Kunai's Bane)")}")));
        Console.WriteLine("  in a window / all: " + string.Join(", ", BurstActions.Select(n => $"{n} {acts.Count(a => a.What == n && inside.Contains(a))}/{acts.Count(a => a.What == n)}")));
        // Potency (before any multiplier) that lands while the windows are open: what "in the burst" is worth, without the
        // edge effect of a press a second before the first party buff.
        bool InWin(int t) => wins.Any(x => t >= x.From && t <= x.To);
        var dmg = sim.Damage.Where(d => d.T >= 0).ToList();
        double all = dmg.Sum(d => d.Potency), inw = dmg.Where(d => InWin(d.T)).Sum(d => d.Potency), ink = dmg.Where(d => d.InKunai).Sum(d => d.Potency),
            both = dmg.Where(d => d.InKunai && InWin(d.T)).Sum(d => d.Potency);
        Console.WriteLine($"  POTENCY total {all:0} | in a party window {inw:0} | under Kunai's Bane {ink:0} | under both {both:0} | scored (with buffs) {dmg.Sum(d => d.Potency * d.Mult):0}");
        string[] big = ["Hyosho Ranryu", "Goka Mekkyaku", "Fuma Shuriken", "Raiton", "Suiton", "Zesho Meppo", "Bhavacakra", "Tenri Jindo", "Dream Within a Dream", "Fleeting Raiju", "Phantom Kamaitachi", "Kunai's Bane", "Dokumori"];
        Console.WriteLine("  POTENCY in a party window by action: " + string.Join(", ", big.Select(n => $"{n} {dmg.Where(d => d.Name == n && InWin(d.T)).Sum(d => d.Potency):0}/{dmg.Where(d => d.Name == n).Sum(d => d.Potency):0}")));
        return 0;
    }

    private static int Timeline(EncounterRegistry registry)
    {
        var path = Logs(A[1])[0];
        var ordinal = int.Parse(A[2]);
        var idx = Index(path, registry);
        var s = idx.Pulls.First(p => p.Ordinal == ordinal);
        var r = PullLoader.Load(s, null, registry);
        var party = r.Party.Count > 0 ? r.Party : r.Players.ToList();
        var meId = Opt("me", "") is { Length: > 0 } m ? Convert.ToUInt32(m, 16) : party.First(p => p.Job == NinJob).Id;
        var w = new World(r, meId);
        int from = (int)(double.Parse(Opt("from", "-30")) * 1000), to = (int)(double.Parse(Opt("to", "9999")) * 1000);
        var gcd = MeasureGcd(w);
        var (run, sim) = Simulate(s, w, r, Opt("rules", RepoRules), Opt("set", ""), gcd, path, A.Contains("--trace"), from, to);
        var (real, realSim) = Logged(w, r, gcd, path);
        Console.WriteLine($"{Path.GetFileName(path)} #{ordinal} {w.Me.Name} gcd {gcd} countdown {s.CountdownSeconds} positionals {(PosHit(path) ? "always hit" : "from geometry")}; rules left, logged right");
        var logged = r.Actions.Where(a => a.Source.Id == meId && a.T >= from && a.T <= to && a.Name != "attack").GroupBy(a => a.Sequence != 0 ? (long)a.Sequence : ((long)a.ActionId << 32) + a.T)
            .Select(g => g.First()).Select(a => (a.T, Text: $"{"",-78} | {a.Name}")).ToList();
        var mine = sim.Log.Where(e => e.T >= from && e.T <= to).Select(e => (e.T, Text: $"{e.What,-26} {(e.Note.Length > 0 ? "(" + e.Note + ")" : ""),-18} {e.Rule.Split(": ").Last(),-32}|")).ToList();
        var boss = r.Casts.Where(c => c.Source.Kind is ActorKind.Boss && c.StartMs >= from && c.StartMs <= to).GroupBy(c => (c.Name, c.StartMs / 1000)).Select(g => g.First())
            .Select(c => (T: c.StartMs, Text: $"{"",-40} << {c.Name}")).ToList();
        foreach (var (t, text) in mine.Concat(logged).Concat(boss).OrderBy(x => x.T)) Console.WriteLine($"{SageSim.F(t),8} {text}");
        Console.WriteLine($"rules  potency {run.Pot:0} ({100 * run.PotInKunai / Math.Max(1, run.Pot):0.0}% in Kunai's Bane), GCDs {run.Gcds}, Kunai's Bane {run.KunaiAt.Count}, Ninki wasted {run.NinkiWasted}, Raiju lost {run.RaijuLost}, mudra cap {run.MudraCapS:0} s; {sim.State()}");
        Console.WriteLine($"logged potency {real.Pot:0} ({100 * real.PotInKunai / Math.Max(1, real.Pot):0.0}% in Kunai's Bane), GCDs {real.Gcds}, Kunai's Bane {real.KunaiAt.Count}, Ninki wasted {real.NinkiWasted}, Raiju lost {real.RaijuLost}, mudra cap {real.MudraCapS:0} s");
        if (real.Violations.Count > 0) Console.WriteLine("model check (logged): " + string.Join("; ", real.Violations.Select(kv => $"{kv.Key} x{kv.Value}")));
        if (A.Contains("--hits"))
            foreach (var h in sim.HitsOnMe.Where(h => h.T >= from && h.T <= to && h.Pct >= double.Parse(Opt("min-hit", "10")))) Console.WriteLine($"   hit {SageSim.F(h.T),8} {h.Pct,5:0}% {h.Name}");
        foreach (var sh in sim.ShadeShifts) Console.WriteLine($"   Shade Shift {SageSim.F(sh.T),8} took {sh.Absorbed:0}% of max HP (first hit: {(sh.FirstHit == "" ? "none" : sh.FirstHit)}) [{sh.Rule.Split(": ").Last()}]");
        foreach (var ft in sim.Feints) Console.WriteLine($"   Feint {SageSim.F(ft.T),8} on {ft.Target?.Name} [{ft.Rule.Split(": ").Last()}]");
        if (A.Contains("--model"))
            foreach (var e in realSim.Log.Where(e => (e.What.StartsWith("MODEL") || e.What.StartsWith("NINKI") || e.What.StartsWith("LOST")) && e.T >= from && e.T <= to)) Console.WriteLine($"   logged {SageSim.F(e.T),8} {e.What}");
        // --gauge-dump=FILE: the logged play's Ninki and Kazematoi after each action by the model, with wall-clock times, to set
        // against a real ACT log's gauge lines (scripts/nin_gauge_check.py).
        if (Opt("gauge-dump", "") is { Length: > 0 } dump)
            File.WriteAllLines(dump, realSim.GaugeTrace.Select(g => $"{new DateTime(r.StartTicks + g.T * TimeSpan.TicksPerMillisecond):yyyy-MM-ddTHH:mm:ss.fff}\t{g.T}\t{g.Name}\t{g.Ninki}\t{g.Kazematoi}"));
        return 0;
    }
}
