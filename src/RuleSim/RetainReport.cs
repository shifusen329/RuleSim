using RaidReplay.Core.Model;

/// <summary>
///     RETAIN_REPORT=1 (2026-12-29, user: "run the new rulesets with the gauge hold options through the sim"): what each job's
///     replay did inside the Dancing Mad gauge hold and right after it, the same for every job. The hold is the rule files'
///     `retain`: Phase 1's Kefka under 15% (before 205 s), or the target at 0.1% or less after that, read from the logged HP of
///     the logged player's target. Per run: seconds inside the hold, the rules' potency in it (wasted on a boss that needs no
///     more), in the 30 s after the boss is next hittable (where what was kept is spent), over the whole pull, and what was
///     pressed inside the hold. Run a job twice (the file as it is, then --set=optRetainP1Hp=0,optRetainFloor=0) and compare.
/// </summary>
internal static class RetainReport
{
    private static readonly object Lock = new();
    private static readonly Dictionary<string, Acc> Jobs = new();
    private static bool hooked;
    public static bool On => Environment.GetEnvironmentVariable("RETAIN_REPORT") == "1";

    private sealed class Acc
    {
        public int Runs; public double P1S, FloorS, P1Pot, FloorPot, AfterP1, AfterFloor, Whole, WholeS;
        // By phase (2026-12-31, "would the Dancer benefit from holding Flourish at the end of P1?"): Phase 1 is everything
        // before 205 s, Phase 2 from there to 384 s (Kefka leaves 44.8 s after the third Light of Judgment), the rest after;
        // "Useful" leaves out what landed inside the hold (Kefka under 15% in Phase 1, at 0.1% in Phase 2). The 4-minute
        // burst is 236 to 266 s. Replays that reach the phase only.
        public double Ph1, Ph1Useful, Ph2, Ph2Useful, Ph2Burst, Ph3; public int N2, N3;
        public readonly Dictionary<string, double> In = new();
    }

    /// <summary> One finished replay of a pull: its damage events (time, action, potency with multipliers). </summary>
    public static void Add(string job, World w, int end, IEnumerable<(int T, string Name, double Pot)> damage)
    {
        if (!On) return;
        var dmg = damage.Where(d => d.T >= 0 && d.T < end).ToList();
        // the hold, in 250 ms steps of the logged target's HP
        var p1 = new List<int>(); var floor = new List<int>();
        for (var t = 0; t < end; t += 250)
        {
            if (w.Target(t) is not { } tg || tg.MaxHp < 10_000_000) continue;
            var hp = w.HpPct(tg, t);
            if (t < 205_000 ? hp > 0 && hp < 15 : hp <= 0.1) (t < 205_000 ? p1 : floor).Add(t);
        }
        bool Held(List<int> l, int t) => l.Count > 0 && l.BinarySearch(t / 250 * 250) >= 0;
        // "after": the 30 s from the first moment something is hittable again once the hold's boss is gone
        int After(List<int> l)
        {
            if (l.Count == 0) return -1;
            for (var t = l[^1] + 250; t < end; t += 250)
                if (!Held(l, t) && w.Target(t) is { } tg && (t >= 205_000 || l != p1) && (l == p1 ? t >= 205_000 : w.HpPct(tg, t) > 0.1)) return t;
            return -1;
        }
        int a1 = After(p1), a2 = After(floor);
        lock (Lock)
        {
            if (!hooked) { hooked = true; AppDomain.CurrentDomain.ProcessExit += (_, _) => Print(); }
            var acc = Jobs.TryGetValue(job, out var x) ? x : Jobs[job] = new Acc();
            acc.Runs++; acc.P1S += p1.Count * 0.25; acc.FloorS += floor.Count * 0.25; acc.WholeS += end / 1000.0;
            if (end > 215_000) acc.N2++;
            if (end > 400_000) acc.N3++;
            foreach (var d in dmg)
            {
                acc.Whole += d.Pot;
                var inP1 = Held(p1, d.T); var inFloor = Held(floor, d.T);
                if (d.T < 205_000) { acc.Ph1 += d.Pot; if (!inP1) acc.Ph1Useful += d.Pot; }
                else if (d.T < 384_000) { acc.Ph2 += d.Pot; if (!inFloor) acc.Ph2Useful += d.Pot; if (d.T >= 236_000 && d.T < 266_000) acc.Ph2Burst += d.Pot; }
                else acc.Ph3 += d.Pot;
                if (inP1) acc.P1Pot += d.Pot;
                if (inFloor) acc.FloorPot += d.Pot;
                if (inP1 || inFloor) acc.In[d.Name] = acc.In.GetValueOrDefault(d.Name) + 1;
                // RETAIN_DEBUG=<part of an action's name>: each such press inside the hold, with the seconds since the hold began
                if ((inP1 || inFloor) && Environment.GetEnvironmentVariable("RETAIN_DEBUG") is { Length: > 0 } dbg && dbg.Split(',').Any(x => d.Name.Contains(x, StringComparison.OrdinalIgnoreCase)))
                    Console.WriteLine($"RETAINDBG {job} {d.Name} at {d.T / 1000.0:0.0} s, {(d.T - (inP1 ? p1[0] : floor[0])) / 1000.0:0.00} s into the {(inP1 ? "Phase 1" : "0.1%")} hold");
                if (a1 >= 0 && d.T >= a1 && d.T < a1 + 30_000) acc.AfterP1 += d.Pot;
                if (a2 >= 0 && d.T >= a2 && d.T < a2 + 30_000) acc.AfterFloor += d.Pot;
            }
        }
    }

    private static void Print()
    {
        lock (Lock)
            foreach (var (job, a) in Jobs.OrderBy(kv => kv.Key))
            {
                double n = Math.Max(1, a.Runs);
                Console.WriteLine($"RETAIN {job}: {a.Runs} replays; per replay: Phase 1 under 15% {a.P1S / n:0.0} s, potency in it {a.P1Pot / n:0}, in the next 30 s with a target {a.AfterP1 / n:0}; " +
                                  $"at 0.1% after Phase 1 {a.FloorS / n:0.0} s, potency in it {a.FloorPot / n:0}, in the next 30 s with a target {a.AfterFloor / n:0}; whole pull {a.Whole / n:0}");
                Console.WriteLine($"RETAIN {job} by phase, per replay that reaches it: Phase 1 {a.Ph1 / n:0} (outside the hold {a.Ph1Useful / n:0}); Phase 2 ({a.N2 / (double)Math.Max(1, a.Runs) * 100:0}% of replays) {a.Ph2 / Math.Max(1, a.N2):0} (outside the hold {a.Ph2Useful / Math.Max(1, a.N2):0}; the 4-minute burst, 236-266 s, {a.Ph2Burst / Math.Max(1, a.N2):0}); after Phase 2 {a.Ph3 / Math.Max(1, a.N3):0}");
                Console.WriteLine($"RETAIN {job} pressed inside the hold, per replay: " + string.Join(", ", a.In.OrderByDescending(kv => kv.Value).Take(14).Select(kv => $"{kv.Key} {kv.Value / n:0.00}")));
            }
    }
}
