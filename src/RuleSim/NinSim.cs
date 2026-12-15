using RaidReplay.Core.Model;
using WrathCombo.CustomRules;
using static SharedBuiltins;

/// <summary> Ninja action ids (WrathCombo's NIN_Helper.cs and RoleActions.cs; Deathfrog Medium from the game data). </summary>
internal static class NA
{
    public const uint SpinningEdge = 2240, ShadeShift = 2241, GustSlash = 2242, Hide = 2245, Assassinate = 2246, ThrowingDaggers = 2247, Mug = 2248,
        DeathBlossom = 2254, AeolianEdge = 2255, TrickAttack = 2258, Ten = 2259, Ninjutsu = 2260, Chi = 2261, Shukuchi = 2262, Jin = 2263,
        Kassatsu = 2264, FumaShuriken = 2265, Katon = 2266, Raiton = 2267, Hyoton = 2268, Huton = 2269, Doton = 2270, Suiton = 2271, Rabbit = 2272,
        ArmorCrush = 3563, DreamWithinADream = 3566, HellfrogMedium = 7401, Bhavacakra = 7402, TenChiJin = 7403, HakkeMujinsatsu = 16488,
        Meisui = 16489, GokaMekkyaku = 16491, HyoshoRanryu = 16492, Bunshin = 16493, TenCombo = 18805, ChiCombo = 18806, JinCombo = 18807,
        TcjFumaTen = 18873, TcjFumaChi = 18874, TcjFumaJin = 18875, TcjKaton = 18876, TcjRaiton = 18877, TcjHyoton = 18878, TcjHuton = 18879,
        TcjDoton = 18880, TcjSuiton = 18881, PhantomKamaitachi = 25774, ForkedRaiju = 25777, FleetingRaiju = 25778, Dokumori = 36957,
        KunaisBane = 36958, DeathfrogMedium = 36959, ZeshoMeppo = 36960, TenriJindo = 36961,
        TrueNorth = 7546, Feint = 7549, Bloodbath = 7542, SecondWind = 7541, LegSweep = 7863, ArmsLength = 7548, Sprint = 3, Wait = 1_000_004;

    /// <summary> Melee weaponskills: any of them ends Raiju Ready (Raiton's tooltip). </summary>
    public static readonly uint[] Melee = [SpinningEdge, GustSlash, AeolianEdge, ArmorCrush, DeathBlossom, HakkeMujinsatsu];
    /// <summary> Weaponskills a Bunshin shadow copies (a stack and 5 Ninki each). Phantom Kamaitachi is the shadow's own and takes no stack. </summary>
    public static readonly uint[] Shadowed = [SpinningEdge, GustSlash, AeolianEdge, ArmorCrush, DeathBlossom, HakkeMujinsatsu, ThrowingDaggers, ForkedRaiju, FleetingRaiju];
    public static readonly uint[] Mudras = [Ten, Chi, Jin, TenCombo, ChiCombo, JinCombo];
    public static readonly uint[] Jutsus = [FumaShuriken, Katon, Raiton, Hyoton, Huton, Doton, Suiton, GokaMekkyaku, HyoshoRanryu, Rabbit];
    public static readonly uint[] TcjJutsus = [TcjFumaTen, TcjFumaChi, TcjFumaJin, TcjKaton, TcjRaiton, TcjHyoton, TcjHuton, TcjDoton, TcjSuiton];
    public static readonly uint[] NinkiSpenders = [Bhavacakra, ZeshoMeppo, HellfrogMedium, DeathfrogMedium];
}

/// <summary> Ninja statuses (WrathCombo's NIN.Buffs/Debuffs, the role buffs; Shade Shift 488 from the game data). </summary>
internal static class NS
{
    public const uint Mudra = 496, Kassatsu = 497, ShadeShift = 488, Doton = 501, TenChiJin = 1186, Bunshin = 1954, Meisui = 2689, RaijuReady = 2690,
        PhantomReady = 2723, ShadowWalker = 3848, Dokumori = 3849, Higi = 3850, TenriJindoReady = 3851, KunaisBane = 3906,
        TrueNorth = 1250, Feint = 1195, Bloodbath = 84, ArmsLength = 1209, Sprint = 50, DirectionalDisregard = 3808;

    public static string Name(uint s) => s switch
    {
        Mudra => "Mudra", Kassatsu => "Kassatsu", TenChiJin => "Ten Chi Jin", Bunshin => "Bunshin", Meisui => "Meisui", RaijuReady => "Raiju Ready",
        PhantomReady => "Phantom Kamaitachi Ready", ShadowWalker => "Shadow Walker", Higi => "Higi", TenriJindoReady => "Tenri Jindo Ready", _ => s.ToString(),
    };
}

/// <summary>
///     A Ninja action at level 100 (game data, 2026-12-13: tools/GameDump --job=30). Kind Gcd covers weaponskills, mudras and
///     Ninjutsu: they share the global cooldown. RecastMs is the cooldown they start when it isn't the skill-speed GCD (mudra 0.5 s,
///     Ninjutsu 1.5 s, Ten Chi Jin's Fuma/Katon/Raiton/Hyoton 1.0 s). Aoe: the radius around the target it also hits (0 = one target).
/// </summary>
internal sealed record NDef(uint Id, string Name, AKind Kind, int CooldownMs = 0, int Charges = 1, int Potency = 0, double Range = 3,
    bool NeedsTarget = true, int RecastMs = 0, double Aoe = 0);

/// <summary>
///     The simulated Ninja (2026-12-13, user: "build the model in RuleSim"): the rules choose its actions; position, target,
///     movement, hits, deaths, enemy casts and other players' buffs come from the logged player (World.Me) and the pull.
///
///     Mudras and Ninjutsu. Ten/Chi/Jin share two charges (20 s each). The first mudra takes a charge unless Kassatsu is up and
///     gives the Mudra status (496, 6 s from the first mudra) whose stack value is what the game reports and Wrath reads:
///     first mudra Ten 1 / Chi 2 / Jin 3, second x4, third x16, 255 after a repeated mudra (Rabbit Medium). buffStacks(Mudra)
///     returns it. Ninjutsu (2260, or the jutsu's own id as Wrath returns it) casts what the mudras make: one = Fuma Shuriken;
///     second Ten = Katon (Goka Mekkyaku under Kassatsu), Chi = Raiton, Jin = Hyoton (Hyosho Ranryu); third Ten = Huton, Chi =
///     Doton, Jin = Suiton. Kassatsu adds 30% and is spent by any Ninjutsu. Any other action while Mudra is up loses it (and the
///     charge). Ten Chi Jin (1186, 6 s, stack value by the same scheme): only its own Ninjutsu can be pressed, a mudra can't
///     repeat, it ends after the third or on movement, and it can't start under Kassatsu.
///
///     Gauge and procs. Ninki (cap 100): Spinning Edge 5, Gust Slash 5 and Aeolian Edge / Armor Crush 15 in combo, Throwing Dagger
///     5, Raiju 5, Phantom Kamaitachi 10, Dokumori 40, Meisui 50, each Bunshin shadow hit 5; Bhavacakra, Zesho Meppo, Hellfrog,
///     Deathfrog and Bunshin cost 50. Kazematoi (cap 5): Armor Crush in combo +2, Aeolian Edge -1 for +100 potency. Raiju Ready:
///     a stack per Raiton (3, 30 s), gone on any melee weaponskill. Bunshin: 5 stacks for 30 s, one per weaponskill (160 potency,
///     80 a target for the AoE ones), and Phantom Kamaitachi Ready for 45 s. Meisui's bonus and Higi are spent by the first
///     Bhavacakra / Zesho Meppo (the five top FFLogs Ninjas' buff events, 2026-12-13).
///
///     Timing. Weaponskills start the skill-speed GCD (measured from the log), mudras 0.5 s, Ninjutsu 1.5 s. Kunai's Bane lasts
///     16.25 s and Dokumori 21.0 s from the press, and your own buffs 0.1 to 1 s past their tooltips (the same events).
///
///     Score: potency x Kunai's Bane (+10%, your hits on that target) x your Dokumori (+5%) x other players' raid buffs
///     (World.RaidBuffs). Positionals from the log's geometry and True North, or always hit (PosAlways: FFLogs rebuilds have no
///     usable facing). While the logged player is in a Limit Break the replay does nothing either. Not modelled: auto-attacks, the shadow's lower pet damage, Doton's ground damage, Shukuchi's movement,
///     server latency on the Mudra status (it shows at once here; live it lags a press).
///
///     ReplayLogged runs the logged player's own actions through the same state machine, so the real play is scored by the same
///     table, and counts what the model says couldn't have happened (Ninki below a cost, a Raiju without a stack...).
/// </summary>
internal sealed class NinSim : IRuleRuntime
{
    public readonly World W;
    public int T;
    public readonly int GcdMs;
    public uint Trigger = NA.SpinningEdge;
    public bool PosAlways, TcjBreaksOnMove = true;
    /// <summary> The rules never see you moving (an FFLogs rebuild's positions come only with events, so its "moving" is wrong about half the time). </summary>
    public bool StillAlways;
    /// <summary>
    ///     The logged player's Limit Breaks stop the replay too (the cast and its animation lock): the rules don't press one, and
    ///     a party's melee Limit Break is the party's call, so that time isn't the rotation's to use.
    /// </summary>
    public bool LimitBreakLock = true;
    private static readonly Dictionary<string, int> LimitBreaks = new(StringComparer.OrdinalIgnoreCase) { ["Braver"] = 2000, ["Bladedance"] = 3000, ["Chimatsuri"] = 4500 };
    private readonly List<(int From, int To)> lbLocks = new();
    public int LimitBreakMs;
    /// <summary>
    ///     How the button is really pressed (all off by default, so a press at every step sees the game's state at once, as in the
    ///     other replays). PressEveryMs: the gap between presses (a held key repeats about every 33 ms; mashing is 150 to 300).
    ///     QueueMs: a weaponskill, mudra or Ninjutsu pressed this close to the end of the recast is queued, and what goes out is
    ///     what that press chose, not what the rules would say when it fires. StatusLagMs: how long after an action the rules (and
    ///     the game's own button swaps) still see your statuses as they were. Together they are what makes a second Ten after
    ///     the first a Rabbit Medium live: the Mudra status hasn't shown, the rules say Ten again, and the queue fires it.
    /// </summary>
    public int PressEveryMs, QueueMs = 500, StatusLagMs;
    private int nextPressAt = int.MinValue;
    private (uint Id, string Rule, Actor? Target)? queued;
    private readonly Dictionary<uint, (int At, bool Had, int Stacks, int Expire)> prior = new();
    public int Rabbits, QueuedFired;
    public bool InLimitBreak => LimitBreakLock && lbLocks.Any(l => T >= l.From && T < l.To);

    // gauge
    public int Ninki, Kazematoi, BunshinStacks, RaijuStacks;

    // combo
    public uint ComboAction;
    public int ComboUntil = int.MinValue;
    public double ComboTimer => ComboUntil > T ? (ComboUntil - T) / 1000.0 : 0;

    // timing
    public int GcdReadyAt = -100_000, LockUntil = -100_000, LastGcdAt = int.MinValue, Weaves;
    private readonly Dictionary<uint, SamCd> cds = new();
    private readonly Dictionary<uint, int> lastUse = new();
    private readonly Dictionary<uint, (int Expire, int Stacks)> self = new();
    private readonly Dictionary<(uint Target, uint Status), int> onTarget = new();
    private int lastMovingAt = int.MinValue, movingSince = int.MinValue;
    private bool wasDead, forced;
    private int? windowStart;
    private bool inWindow;
    private (uint, string) lastChoice;
    private Actor? pendingTarget;
    private readonly List<(int T, string Name, double Pct, Actor Source)> hits;
    private int hitIndex;
    public IReadOnlyList<(int T, string Name, double Pct, Actor Source)> HitsOnMe => hits;
    private double shadeLeft;

    // ---------------- results ----------------
    public readonly List<SimEvent> Log = new();
    public readonly List<(int T, string Name, double Potency, double Mult, bool InKunai)> Damage = new();
    public readonly Dictionary<string, int> RuleFires = new(), Uses = new(), UsesInKunai = new(), Expired = new(), Violations = new(), NoHit = new();
    public readonly List<(int T, string Reason, string Rule, int Ms)> Idle = new();
    public readonly List<(int T, string Name, bool Needed, bool Geometry, bool TrueNorth, string Angle)> Positionals = new();
    public readonly List<(int T, Actor? Target, string Rule)> Feints = new();
    public readonly List<(int T, string Rule, double Absorbed, string FirstHit)> ShadeShifts = new();
    public readonly List<int> KunaiAt = new();
    public int Gcds, Unmodelled, AvailMs, BusyMs, DeadMs, OutOfMeleeMs, MudraCapMs;
    public int NinkiGained, NinkiSpent, NinkiWasted, KazematoiWasted, RaijuLost, MudrasBroken, TcjBroken, BunshinLeft;
    public bool Trace; public int TraceFrom, TraceTo;
    /// <summary> After every resolved action: (time, action, Ninki, Kazematoi), for checking the model against a real log's gauge lines. </summary>
    public readonly List<(int T, string Name, int Ninki, int Kazematoi)> GaugeTrace = new();

    private const int SkillSpeedGcd = 0;   // RecastMs 0 = the skill-speed GCD

    public static readonly Dictionary<uint, NDef> Defs = new NDef[]
    {
        new(NA.SpinningEdge, "Spinning Edge", AKind.Gcd, Potency: 300),
        new(NA.GustSlash, "Gust Slash", AKind.Gcd, Potency: 240),
        new(NA.AeolianEdge, "Aeolian Edge", AKind.Gcd, Potency: 220),
        new(NA.ArmorCrush, "Armor Crush", AKind.Gcd, Potency: 240),
        new(NA.DeathBlossom, "Death Blossom", AKind.Gcd, Potency: 100, Range: 5, Aoe: 5),
        new(NA.HakkeMujinsatsu, "Hakke Mujinsatsu", AKind.Gcd, Potency: 100, Range: 5, Aoe: 5),
        new(NA.ThrowingDaggers, "Throwing Dagger", AKind.Gcd, Potency: 200, Range: 20),
        new(NA.PhantomKamaitachi, "Phantom Kamaitachi", AKind.Gcd, Potency: 700, Range: 20, Aoe: 5),
        new(NA.ForkedRaiju, "Forked Raiju", AKind.Gcd, Potency: 700, Range: 20),
        new(NA.FleetingRaiju, "Fleeting Raiju", AKind.Gcd, Potency: 700),
        // mudras: the charged ones and the ones used while Mudra or Kassatsu is up
        new(NA.Ten, "Ten", AKind.Gcd, CooldownMs: 20000, Charges: 2, NeedsTarget: false, RecastMs: 500),
        new(NA.Chi, "Chi", AKind.Gcd, NeedsTarget: false, RecastMs: 500),
        new(NA.Jin, "Jin", AKind.Gcd, NeedsTarget: false, RecastMs: 500),
        new(NA.TenCombo, "Ten", AKind.Gcd, NeedsTarget: false, RecastMs: 500),
        new(NA.ChiCombo, "Chi", AKind.Gcd, NeedsTarget: false, RecastMs: 500),
        new(NA.JinCombo, "Jin", AKind.Gcd, NeedsTarget: false, RecastMs: 500),
        // Ninjutsu
        new(NA.FumaShuriken, "Fuma Shuriken", AKind.Gcd, Potency: 500, Range: 25, RecastMs: 1500),
        new(NA.Katon, "Katon", AKind.Gcd, Potency: 350, Range: 20, RecastMs: 1500, Aoe: 5),
        new(NA.Raiton, "Raiton", AKind.Gcd, Potency: 740, Range: 20, RecastMs: 1500),
        new(NA.Hyoton, "Hyoton", AKind.Gcd, Potency: 350, Range: 25, RecastMs: 1500),
        new(NA.Huton, "Huton", AKind.Gcd, Potency: 240, Range: 20, RecastMs: 1500, Aoe: 5),
        new(NA.Doton, "Doton", AKind.Gcd, NeedsTarget: false, RecastMs: 1500),
        new(NA.Suiton, "Suiton", AKind.Gcd, Potency: 580, Range: 20, RecastMs: 1500),
        new(NA.GokaMekkyaku, "Goka Mekkyaku", AKind.Gcd, Potency: 850, Range: 20, RecastMs: 1500, Aoe: 5),
        new(NA.HyoshoRanryu, "Hyosho Ranryu", AKind.Gcd, Potency: 1300, Range: 25, RecastMs: 1500),
        new(NA.Rabbit, "Rabbit Medium", AKind.Gcd, NeedsTarget: false, RecastMs: 1500),
        new(NA.TcjFumaTen, "Fuma Shuriken", AKind.Gcd, Potency: 500, Range: 25, RecastMs: 1000),
        new(NA.TcjFumaChi, "Fuma Shuriken", AKind.Gcd, Potency: 500, Range: 25, RecastMs: 1000),
        new(NA.TcjFumaJin, "Fuma Shuriken", AKind.Gcd, Potency: 500, Range: 25, RecastMs: 1000),
        new(NA.TcjKaton, "Katon", AKind.Gcd, Potency: 350, Range: 20, RecastMs: 1000, Aoe: 5),
        new(NA.TcjRaiton, "Raiton", AKind.Gcd, Potency: 740, Range: 20, RecastMs: 1000),
        new(NA.TcjHyoton, "Hyoton", AKind.Gcd, Potency: 350, Range: 25, RecastMs: 1000),
        new(NA.TcjHuton, "Huton", AKind.Gcd, Potency: 240, Range: 20, RecastMs: 1500, Aoe: 5),
        new(NA.TcjDoton, "Doton", AKind.Gcd, NeedsTarget: false, RecastMs: 1500),
        new(NA.TcjSuiton, "Suiton", AKind.Gcd, Potency: 580, Range: 20, RecastMs: 1500),
        // abilities
        new(NA.Kassatsu, "Kassatsu", AKind.Ogcd, CooldownMs: 60000, NeedsTarget: false),
        new(NA.Bunshin, "Bunshin", AKind.Ogcd, CooldownMs: 90000, NeedsTarget: false),
        new(NA.TenChiJin, "Ten Chi Jin", AKind.Ogcd, CooldownMs: 120000, NeedsTarget: false),
        new(NA.TenriJindo, "Tenri Jindo", AKind.Ogcd, CooldownMs: 1000, Potency: 1100, Range: 20, Aoe: 5),
        new(NA.DreamWithinADream, "Dream Within a Dream", AKind.Ogcd, CooldownMs: 60000, Potency: 540),
        new(NA.Meisui, "Meisui", AKind.Ogcd, CooldownMs: 120000, NeedsTarget: false),
        new(NA.Bhavacakra, "Bhavacakra", AKind.Ogcd, CooldownMs: 1000, Potency: 400),
        new(NA.ZeshoMeppo, "Zesho Meppo", AKind.Ogcd, Potency: 700),
        new(NA.HellfrogMedium, "Hellfrog Medium", AKind.Ogcd, Potency: 250, Range: 25, Aoe: 6),
        new(NA.DeathfrogMedium, "Deathfrog Medium", AKind.Ogcd, Potency: 400, Range: 25, Aoe: 6),
        new(NA.Dokumori, "Dokumori", AKind.Ogcd, CooldownMs: 120000, Potency: 400, Range: 8, Aoe: 5),
        new(NA.KunaisBane, "Kunai's Bane", AKind.Ogcd, CooldownMs: 60000, Potency: 700, Aoe: 5),
        new(NA.ShadeShift, "Shade Shift", AKind.Ogcd, CooldownMs: 120000, NeedsTarget: false),
        new(NA.Hide, "Hide", AKind.Ogcd, CooldownMs: 20000, NeedsTarget: false),
        new(NA.Shukuchi, "Shukuchi", AKind.Ogcd, CooldownMs: 60000, Charges: 2, NeedsTarget: false),
        new(NA.TrueNorth, "True North", AKind.Ogcd, CooldownMs: 45000, Charges: 2, NeedsTarget: false),
        new(NA.Feint, "Feint", AKind.Ogcd, CooldownMs: 90000, Range: 10),
        new(NA.Bloodbath, "Bloodbath", AKind.Ogcd, CooldownMs: 90000, NeedsTarget: false),
        new(NA.SecondWind, "Second Wind", AKind.Ogcd, CooldownMs: 120000, NeedsTarget: false),
        new(NA.LegSweep, "Leg Sweep", AKind.Ogcd, CooldownMs: 40000),
        new(NA.ArmsLength, "Arm's Length", AKind.Ogcd, CooldownMs: 120000, NeedsTarget: false),
        new(NA.Sprint, "Sprint", AKind.Ogcd, CooldownMs: 60000, NeedsTarget: false),
        new(NA.Wait, "Wait", AKind.Wait),
    }.ToDictionary(d => d.Id);

    /// <summary> Shared recasts: the three mudras' charges, and the 1 s of the Ninki spenders. </summary>
    private static uint CdKey(uint id) => id switch
    {
        NA.Chi or NA.Jin => NA.Ten,
        NA.ZeshoMeppo or NA.HellfrogMedium or NA.DeathfrogMedium => NA.Bhavacakra,
        _ => id,
    };

    public const double KunaiMult = 1.10, DokumoriMult = 1.05, KassatsuMult = 1.30;
    // Durations from the press, as the five top FFLogs Ninjas' buff events show them run out (2026-12-13): the tooltips say 15 and
    // 20 s for the two debuffs and 20 / 30 / 30 / 30 / 45 / 30 / 10 s for the rest.
    public const int KunaiMs = 16250, DokumoriMs = 21000, ShadowWalkerMs = 20100, HigiMs = 31000, MeisuiMs = 30600, TenriMs = 30400, PhantomMs = 45100,
        RaijuMs = 30700, TrueNorthMs = 10500;

    public NinSim(World w, int gcdMs)
    {
        W = w;
        GcdMs = gcdMs;
        foreach (var d in Defs.Values.Where(d => d.CooldownMs > 0)) cds[d.Id] = new SamCd(d.CooldownMs, d.Charges);
        lock (SharedGate)
            foreach (var (actor, radius) in SamSim.RadiusFixes(w)) radiusFix[actor] = radius;
        knockbacks = w.R.Actions.SelectMany(a => a.Hits).Where(h => h.Target.Id == w.Me.Id && h.Knockback).Select(h => h.T).OrderBy(x => x).ToList();
        foreach (var a in w.R.Actions.Where(a => a.Source.Id == w.Me.Id && LimitBreaks.ContainsKey(a.Name)))
            lbLocks.Add((a.T - LimitBreaks[a.Name] - 100, a.T + 3900));
        // As the Samurai replay: one ability's simultaneous hits are one hit; mis-decoded and unnamed ones dropped.
        hits = new();
        foreach (var h in w.HitsOn(w.Me).Where(h => h.Pct <= 150 && !h.Name.StartsWith("unknown_")))
            if (hits.Count > 0 && h.T - hits[^1].T < 150) hits[^1] = hits[^1] with { Pct = hits[^1].Pct + h.Pct };
            else hits.Add(h);
    }

    // ---------------- state helpers ----------------

    public bool Has(uint status) => self.TryGetValue(status, out var s) && s.Expire > T;
    public double Left(uint status) => self.TryGetValue(status, out var s) && s.Expire > T ? (s.Expire - T) / 1000.0 : 0;
    private void Mark(uint status) { if (StatusLagMs > 0) prior[status] = (T, Has(status), StacksOf(status), self.TryGetValue(status, out var s) ? s.Expire : 0); }
    private void Give(uint status, int ms, int stacks = 0) { Mark(status); self[status] = (T + ms, stacks); }
    private void Drop(uint status) { Mark(status); self.Remove(status); }

    // What the client shows (the rules and the game's button swaps read this): the state from before a change for StatusLagMs after it.
    private bool Lagging(uint status, out (int At, bool Had, int Stacks, int Expire) p) => prior.TryGetValue(status, out p) && StatusLagMs > 0 && T < p.At + StatusLagMs;
    public bool Sees(uint status) => Lagging(status, out var p) ? p.Had && p.Expire > T : Has(status);
    public int SeesStacks(uint status) => Lagging(status, out var p) ? (p.Had && p.Expire > T ? p.Stacks : 0) : StacksOf(status);
    public double SeesLeft(uint status) => Lagging(status, out var p) ? (p.Had && p.Expire > T ? (p.Expire - T) / 1000.0 : 0) : Left(status);
    private int StacksOf(uint status) => status switch
    {
        NS.Bunshin => Has(NS.Bunshin) ? BunshinStacks : 0,
        NS.RaijuReady => Has(NS.RaijuReady) ? RaijuStacks : 0,
        _ => self.TryGetValue(status, out var s) && s.Expire > T ? s.Stacks : 0,
    };

    public int MudraFlags => StacksOf(NS.Mudra);
    public int TcjFlags => StacksOf(NS.TenChiJin);
    private int SeenTcjFlags => SeesStacks(NS.TenChiJin);
    public int MudraCharges => cds[NA.Ten].Charges(T);

    /// <summary> 1 Ten, 2 Chi, 3 Jin for a mudra or a Ten Chi Jin Ninjutsu's button; 0 otherwise. </summary>
    private static int MudraOf(uint id) => id switch
    {
        NA.Ten or NA.TenCombo or NA.TcjFumaTen or NA.TcjKaton or NA.TcjHuton => 1,
        NA.Chi or NA.ChiCombo or NA.TcjFumaChi or NA.TcjRaiton or NA.TcjDoton => 2,
        NA.Jin or NA.JinCombo or NA.TcjFumaJin or NA.TcjHyoton or NA.TcjSuiton => 3,
        _ => 0,
    };

    private static (int First, int Second, int Third) Split(int flags) => (flags & 3, (flags >> 2) & 3, (flags >> 4) & 3);

    private static bool UsedIn(int flags, int mudra)
    {
        var (a, b, c) = Split(flags);
        return a == mudra || b == mudra || c == mudra;
    }

    /// <summary> What Ninjutsu is right now (Wrath's JutsuFromFlags): 0 with no mudra made. </summary>
    public uint CurrentJutsu() => JutsuOf(Sees(NS.Mudra), SeesStacks(NS.Mudra), Sees(NS.Kassatsu));

    /// <summary> The same for the server's state: what a Ninjutsu press really casts. </summary>
    private uint TrueJutsu() => JutsuOf(Has(NS.Mudra), MudraFlags, Has(NS.Kassatsu));

    private static uint JutsuOf(bool mudra, int flags, bool kassatsu)
    {
        if (!mudra) return 0;
        if (flags == 255) return NA.Rabbit;
        var (a, b, c) = Split(flags);
        if (c != 0) return c == 1 ? NA.Huton : c == 2 ? NA.Doton : NA.Suiton;
        if (b != 0) return b == 1 ? (kassatsu ? NA.GokaMekkyaku : NA.Katon) : b == 2 ? NA.Raiton : kassatsu ? NA.HyoshoRanryu : NA.Hyoton;
        return a != 0 ? NA.FumaShuriken : 0;
    }

    private List<(int T, Actor Target)>? hitsCache;

    /// <summary> GnbSim.Target's rule (the logged player's last damaging action's target within 15 s, else the biggest targetable boss), and in combat only an enemy that is really there (Hittable). </summary>
    public Actor? Target
    {
        get
        {
            if (hitsCache is null)
            {
                hitsCache = new();
                Actor? last = null;
                foreach (var a in W.R.Actions.Where(a => a.Source.Id == W.Me.Id).OrderBy(a => a.T))
                {
                    var damaged = a.Hits.Where(h => h.Kind == HitKind.Damage && h.Damage > 0 && !h.Target.IsPlayer).ToList();
                    if (damaged.Count == 0) continue;
                    var tgt = last is not null && damaged.Any(h => h.Target == last) ? last
                        : a.PrimaryTarget is { IsPlayer: false } p && damaged.Any(h => h.Target == p) ? p : damaged[0].Target;
                    hitsCache.Add((damaged[0].T, tgt));
                    last = tgt;
                }
            }
            int lo = 0, hi = hitsCache.Count - 1, ans = -1;
            while (lo <= hi) { var mid = (lo + hi) / 2; if (hitsCache[mid].T <= T) { ans = mid; lo = mid + 1; } else hi = mid - 1; }
            if (T < 0) return W.Bosses.Where(b => b.IsPresent(T) && b.IsTargetable(T) && !b.IsHidden(T)).MaxBy(b => b.MaxHp) ?? W.Bosses.Where(b => b.IsPresent(0) && b.IsTargetable(0)).MaxBy(b => b.MaxHp);
            if (ans >= 0 && hitsCache[ans].T >= T - 15000 && hitsCache[ans].Target is var lt && lt.IsPresent(T) && lt.IsTargetable(T) && Hittable(lt)) return lt;
            return W.Bosses.Where(b => b.IsPresent(T) && b.IsTargetable(T) && !b.IsHidden(T) && Hittable(b)).MaxBy(b => b.MaxHp);
        }
    }

    /// <summary> Yalms to the target's hitbox edge, with the Samurai replay's inferred hitbox sizes; the pull's first position before it. </summary>
    public double Dist(Actor? t)
    {
        if (t is null) return 99;
        var at = Math.Max(0, T);
        return Math.Max(0, System.Numerics.Vector2.Distance(W.Pos(W.Me, at), W.Pos(t, at)) - World.Radius(W.Me) - (radiusFix.TryGetValue(t, out var r) ? r : t.Radius));
    }

    // The Samurai replay's hitbox inference keeps its results in static dictionaries, which the Ninja's pulls (run in parallel)
    // must not touch together: they are read once here, under a lock.
    private static readonly object SharedGate = new();
    private readonly Dictionary<Actor, float> radiusFix = new();
    private readonly List<int> knockbacks;

    /// <summary> Why the logged player can't act now (SamSim.Incapacitated's rule): a status that stops actions, or the first second after a knockback. </summary>
    private string? Incapacitated()
    {
        foreach (var n in SamSim.Incapacitating)
            if (W.OthersHaveNamed(W.Me, n, T, out _)) return n;
        var i = knockbacks.BinarySearch(T); if (i < 0) i = ~i - 1;
        return i >= 0 && T < knockbacks[i] + 1000 ? "knockback" : null;
    }

    private Dictionary<uint, List<int>>? damagedAt;

    /// <summary>
    ///     An enemy is really there to hit when some player damages it between 0.3 s ago and 2 s from now. The log's own
    ///     targetable/present flags aren't enough: Dancing Mad keeps untouchable copies of its bosses on the field, and in an
    ///     FFLogs rebuild a boss that leaves on a timer (Phase 4's end, 5 s into Ultima Upsurge #2) stays targetable, which had
    ///     the replay attacking through 33 s the real player couldn't. Eight players leave no 2 s hole while a boss can be hit.
    /// </summary>
    private bool Hittable(Actor e)
    {
        if (damagedAt is null)
        {
            damagedAt = new();
            foreach (var a in W.R.Actions.Where(a => a.Source.IsPlayer || a.Source.Kind == ActorKind.Pet))
                foreach (var h in a.Hits)
                    if (!h.Target.IsPlayer && h.Kind == HitKind.Damage && h.Damage > 0)
                        (damagedAt.TryGetValue(h.Target.Id, out var l) ? l : damagedAt[h.Target.Id] = []).Add(h.T);
            foreach (var l in damagedAt.Values) l.Sort();
        }
        if (!damagedAt.TryGetValue(e.Id, out var hitsOn)) return false;
        var i = hitsOn.BinarySearch(T - 300); if (i < 0) i = ~i;
        return i < hitsOn.Count && hitsOn[i] <= T + 2000;
    }

    private IEnumerable<Actor> Enemies() =>
        W.R.Actors.Where(a => a.Kind is ActorKind.Boss or ActorKind.Enemy && a.MaxHp > 0 && a.IsPresent(T) && a.IsTargetable(T) && !a.IsHidden(T) && Hittable(a));

    /// <summary> The target and the enemies within r yalms of it (to their hitbox edge). </summary>
    private List<Actor> Around(Actor target, double r, bool toEdge = AoeToEdge)
    {
        var l = new List<Actor> { target };
        if (r <= 0) return l;
        var at = W.Pos(target, Math.Max(0, T));
        l.AddRange(Enemies().Where(e => e.Id != target.Id && System.Numerics.Vector2.Distance(at, W.Pos(e, Math.Max(0, T))) - (toEdge ? World.Radius(e) : 0) <= r));
        return l;
    }

    /// <summary> Area attacks reach an enemy whose hitbox edge is in the radius (true) or whose centre is (false); AoeCheck says which fits the log. </summary>
    public const bool AoeToEdge = false;   // the five top Ninjas' kills: 257 enemies really hit; centre 263, edge 280
    /// <summary> ReplayLogged's check of that: enemies the logged area attacks really hit, and what each rule would have said. </summary>
    public (int Actual, int ToEdge, int ToCentre) AoeCheck;

    public bool DebuffOn(Actor? t, uint status) => TargetLeft(t, status) > 0;
    public double TargetLeft(Actor? t, uint status) => t is not null && onTarget.TryGetValue((t.Id, status), out var e) && e > T ? (e - T) / 1000.0 : 0;
    public bool NeedsPositionals(Actor? t) => t is not null && !t.IsPlayer && !W.OthersHave(t, NS.DirectionalDisregard, T);

    /// <summary> Wrath's AngleToTarget (as SamSim.AngleTo): front / flank / rear 90-degree arcs. </summary>
    public string AngleTo(Actor? t)
    {
        if (t is null || !t.Track.TrySample(T, out var tp, out var th)) return "unknown";
        var rot = Angles.Toward(tp, W.Pos(W.Me, T)) - th;
        var deg = rot * 180 / MathF.PI + (rot < 0 ? 360 : 0);
        return deg switch { >= 315f or <= 45f => "front", >= 45f and <= 135f => "flank", >= 135f and <= 225f => "rear", >= 225f and <= 315f => "flank", _ => "unknown" };
    }

    // ---------------- IRuleRuntime ----------------

    public bool CanWeave()
    {
        var lockRem = Math.Max(0, LockUntil - T);
        var gcdRem = Math.Max(0, GcdReadyAt - T);
        return Weaves < 2 && gcdRem > 600 + lockRem;
    }

    public uint OriginalHook(uint id)
    {
        switch (id)
        {
            case NA.Assassinate: return NA.DreamWithinADream;
            case NA.Mug: return NA.Dokumori;
            case NA.TrickAttack: return NA.KunaisBane;
            case NA.Bhavacakra: return Sees(NS.Higi) ? NA.ZeshoMeppo : id;
            case NA.HellfrogMedium: return Sees(NS.Higi) ? NA.DeathfrogMedium : id;
            case NA.TenChiJin: return Sees(NS.TenriJindoReady) && !Sees(NS.TenChiJin) ? NA.TenriJindo : id;
            case NA.Ninjutsu: return CurrentJutsu() is var j and not 0 ? j : id;
            case NA.Ten or NA.Chi or NA.Jin:
            {
                var m = MudraOf(id);
                if (Sees(NS.TenChiJin))
                {
                    var (a, b, _) = Split(SeenTcjFlags);
                    if (a == 0) return m == 1 ? NA.TcjFumaTen : m == 2 ? NA.TcjFumaChi : NA.TcjFumaJin;
                    if (b == 0) return m == 1 ? NA.TcjKaton : m == 2 ? NA.TcjRaiton : NA.TcjHyoton;
                    return m == 1 ? NA.TcjHuton : m == 2 ? NA.TcjDoton : NA.TcjSuiton;
                }
                return Sees(NS.Mudra) || Sees(NS.Kassatsu) ? (m == 1 ? NA.TenCombo : m == 2 ? NA.ChiCombo : NA.JinCombo) : id;
            }
            default: return id;
        }
    }

    /// <summary>
    ///     The game's own usability for the action as it is now (the id adjusted first, like the Samurai replay's): charges and
    ///     cooldowns, Ninki, the Ready statuses, the mudra state. Range and the GCD aren't part of it. With Ten Chi Jin up only its
    ///     own Ninjutsu are usable.
    /// </summary>
    public bool ActionReady(uint id) => Usable(id, false);

    /// <summary> server: by the real state (what the game accepts when the press arrives); otherwise by what the client shows. </summary>
    private bool Usable(uint id, bool server)
    {
        if (id == 0) return false;
        if (id >= 1_000_000) return true;
        if (!server) id = OriginalHook(id);
        if (!Defs.TryGetValue(id, out var d)) return false;
        if (W.Dead(W.Me, T)) return false;
        bool H(uint st) => server ? Has(st) : Sees(st);
        var tcj = H(NS.TenChiJin);
        if (NA.TcjJutsus.Contains(id))
        {
            if (!tcj) return false;
            var flags = server ? TcjFlags : SeenTcjFlags;
            var (a, b, c) = Split(flags);
            var step = a == 0 ? 1 : b == 0 ? 2 : c == 0 ? 3 : 4;
            var want = id is NA.TcjFumaTen or NA.TcjFumaChi or NA.TcjFumaJin ? 1 : id is NA.TcjKaton or NA.TcjRaiton or NA.TcjHyoton ? 2 : 3;
            return step == want && !UsedIn(flags, MudraOf(id));
        }
        if (tcj) return false;
        var usable = id switch
        {
            // The server takes a charged mudra as the combo one while Mudra or Kassatsu is up (that is the Rabbit Medium case).
            NA.Ten or NA.Chi or NA.Jin => cds[NA.Ten].Charges(T) >= 1 || server && (Has(NS.Mudra) || Has(NS.Kassatsu)),
            NA.TenCombo or NA.ChiCombo or NA.JinCombo => H(NS.Mudra) || H(NS.Kassatsu),
            NA.PhantomKamaitachi => H(NS.PhantomReady),
            NA.ForkedRaiju or NA.FleetingRaiju => (server ? StacksOf(NS.RaijuReady) : SeesStacks(NS.RaijuReady)) > 0,
            NA.Bunshin => Ninki >= 50,
            NA.Bhavacakra or NA.HellfrogMedium => Ninki >= 50,
            NA.ZeshoMeppo or NA.DeathfrogMedium => Ninki >= 50 && H(NS.Higi),
            NA.TenChiJin => !H(NS.Kassatsu) && !H(NS.Mudra) && T >= 0,
            NA.TenriJindo => H(NS.TenriJindoReady),
            NA.Meisui => H(NS.ShadowWalker) && T >= 0,
            NA.KunaisBane => H(NS.ShadowWalker),
            NA.Hide => T < 0,
            // A Ninjutsu named by its own id must be the one the mudras make; the server casts whatever they make.
            _ => !NA.Jutsus.Contains(id) || (server ? TrueJutsu() != 0 : CurrentJutsu() == id),
        };
        if (!usable) return false;
        if (NA.Mudras.Contains(id)) return true;
        return !cds.TryGetValue(CdKey(id), out var cd) || cd.Charges(T) >= 1;
    }

    public uint Retarget(uint action, uint trigger, RuleTargetSpec[] targets)
    {
        foreach (var spec in targets)
        {
            bool Ok(Actor? a) => a is not null && spec.Filters.All(f => (f.AnyShield ? false : HasAnyOn(a, f.StatusId)) != f.Negate);
            IEnumerable<Actor> Living() => W.Party.Where(p => !W.Dead(p, T) && System.Numerics.Vector2.Distance(W.Pos(p, T), W.Pos(W.Me, T)) <= 30);
            Actor? Lowest(IEnumerable<Actor> l) => l.Where(Ok).MinBy(p => W.HpPct(p, T));
            var c = spec.Kind switch
            {
                RuleTarget.Self => Ok(W.Me) ? W.Me : null,
                RuleTarget.Lowest or RuleTarget.Heal => Lowest(Living()),
                RuleTarget.Tank => Lowest(Living().Where(p => World.IsTank(p) && p.Id != W.Me.Id)),
                RuleTarget.Healer => Lowest(Living().Where(p => World.IsHealer(p) && p.Id != W.Me.Id)),
                RuleTarget.Dps => Lowest(Living().Where(p => !World.IsTank(p) && !World.IsHealer(p) && p.Id != W.Me.Id)),
                RuleTarget.TargetsTarget => W.BossTarget(Target, T) is { } tt && !W.Dead(tt, T) && Ok(tt) ? tt : null,
                _ => null,
            };
            if (c is not null) { pendingTarget = c; return action; }
        }
        return 0;
    }

    private bool HasAnyOn(Actor a, uint status) => a.Id == W.Me.Id ? Has(status) || W.OthersHave(a, status, T) : DebuffOn(a, status) || W.OthersHave(a, status, T);

    // ---------------- the simulation step ----------------

    private void Lost(string what)
    {
        if (T >= 0) Expired[what] = Expired.GetValueOrDefault(what) + 1;
        Log.Add(new SimEvent(T, $"LOST {what}", "", ""));
    }

    public void Advance(int dt)
    {
        T += dt;
        var dead = W.Dead(W.Me, T);
        if (dead && !wasDead)
        {
            // Death clears the gauge, your statuses and your effects on enemies.
            self.Clear(); onTarget.Clear();
            Ninki = Kazematoi = BunshinStacks = RaijuStacks = 0; ComboUntil = int.MinValue; shadeLeft = 0;
            Log.Add(new SimEvent(T, "DIED", "", ""));
        }
        wasDead = dead;
        if (dead && T >= 0) DeadMs += dt;

        foreach (var st in new[] { NS.Mudra, NS.Kassatsu, NS.TenChiJin, NS.ShadowWalker, NS.TenriJindoReady, NS.PhantomReady, NS.RaijuReady, NS.Higi, NS.Meisui, NS.Bunshin })
            if (self.TryGetValue(st, out var e) && e.Expire <= T)
            {
                self.Remove(st);
                switch (st)
                {
                    case NS.Mudra: Lost("Mudra (ran out before its Ninjutsu)"); break;
                    case NS.TenChiJin: Lost("Ten Chi Jin (ran out unfinished)"); break;
                    case NS.RaijuReady: if (RaijuStacks > 0) { if (T >= 0) RaijuLost += RaijuStacks; Lost($"Raiju Ready x{RaijuStacks} (ran out)"); } RaijuStacks = 0; break;
                    case NS.Bunshin: if (BunshinStacks > 0) { if (T >= 0) BunshinLeft += BunshinStacks; Lost($"Bunshin x{BunshinStacks} (ran out)"); } BunshinStacks = 0; break;
                    case NS.ShadowWalker: Lost("Shadow Walker (ran out)"); break;
                    default: Lost(NS.Name(st) + " (ran out)"); break;
                }
            }
        if (ComboUntil != int.MinValue && ComboUntil <= T) ComboUntil = int.MinValue;

        var moving = W.Moving(T);
        if (moving) { if (movingSince == int.MinValue) movingSince = T; lastMovingAt = T; }
        else movingSince = int.MinValue;
        if (moving && TcjBreaksOnMove && !forced && Has(NS.TenChiJin))
        {
            Drop(NS.TenChiJin);
            if (T >= 0) TcjBroken++;
            Lost("Ten Chi Jin (moved)");
        }

        // Hits on the Ninja: Shade Shift's barrier takes up to 20% of max HP for its 20 s.
        while (hitIndex < hits.Count && hits[hitIndex].T <= T)
        {
            var h = hits[hitIndex++];
            if (h.T < 0 || W.Dead(W.Me, h.T) || !Has(NS.ShadeShift) || shadeLeft <= 0 || ShadeShifts.Count == 0) continue;
            var take = Math.Min(shadeLeft, h.Pct);
            shadeLeft -= take;
            var s = ShadeShifts[^1];
            ShadeShifts[^1] = s with { Absorbed = s.Absorbed + take, FirstHit = s.FirstHit == "" ? h.Name : s.FirstHit };
            if (shadeLeft <= 0) Drop(NS.ShadeShift);
        }

        var tgt = Target;
        if (T >= 0 && !dead && tgt is not null && InLimitBreak) LimitBreakMs += dt;
        if (T >= 0 && !dead && tgt is not null && Incapacitated() is null && !InLimitBreak)
        {
            AvailMs += dt;
            if (T < GcdReadyAt) BusyMs += dt;
            if (Dist(tgt) > 3) OutOfMeleeMs += dt;
            if (cds[NA.Ten].Charges(T) >= 2) MudraCapMs += dt;
        }
    }

    public int NextWake(int poll)
    {
        var next = T + poll;
        if (GcdReadyAt > T && GcdReadyAt < next) next = GcdReadyAt;
        if (LockUntil > T && LockUntil < next) next = LockUntil;
        return Math.Max(T + 1, next);
    }

    private void AddIdle(string reason, string rule)
    {
        if (T < 0 || Target is null) return;
        if (Idle.Count > 0 && Idle[^1] is var last && last.Reason == reason && last.Rule == rule && last.T + last.Ms >= T - 45)
            Idle[^1] = last with { Ms = T - last.T + 20 };
        else Idle.Add((T, reason, rule, 20));
    }

    public void Press(IReadOnlyList<CompiledRuleSet> files)
    {
        if (W.Dead(W.Me, T) || Incapacitated() is not null || InLimitBreak) { queued = null; return; }
        UpdateRaidWindow();
        // A queued action goes out the moment the recast and the animation lock allow, as the press that queued it chose it.
        if (queued is { } q && T >= GcdReadyAt && T >= LockUntil)
        {
            queued = null;
            pendingTarget = q.Target;
            if (T >= 0) QueuedFired++;
            Execute(OriginalHook(q.Id), q.Rule + " [queued]");
            return;
        }
        if (PressEveryMs > 0)
        {
            if (T < nextPressAt) return;
            nextPressAt = T + PressEveryMs;
        }
        pendingTarget = null;
        uint a = 0;
        var rule = "-";
        foreach (var f in files)
        {
            if (!f.Enabled) continue;
            a = f.Evaluate(Trigger, this);
            if (a != 0) { rule = $"{f.Name}: {(f.LastFired >= 0 ? f.Rules[f.LastFired].Name : "?")}"; break; }
        }
        if (a == 0) { a = Trigger; rule = "(no rule: the button's own action)"; }
        a = OriginalHook(a);
        if (Trace && T >= TraceFrom && T <= TraceTo && (a, rule) != lastChoice)
        {
            lastChoice = (a, rule);
            Console.WriteLine($"   trace {SageSim.F(T)} -> {(Defs.TryGetValue(a, out var dd) ? dd.Name : a.ToString())} ({rule}) gcdRem={Math.Max(0, GcdReadyAt - T)} lock={Math.Max(0, LockUntil - T)} moving={W.Moving(T)} tgt={Target?.Name ?? "none"} dist={Dist(Target):0.0} {AngleTo(Target)} ready={ActionReady(a)} {State()}");
        }
        Execute(a, rule);
    }

    /// <summary> One press of the (already adjusted) action: used now, queued for the end of the recast, or nothing. </summary>
    private void Execute(uint a, string rule)
    {
        var gcdFree = T >= GcdReadyAt;
        if (!Defs.TryGetValue(a, out var d)) { Unmodelled++; if (gcdFree) AddIdle($"unmodelled action {a}", rule); return; }
        if (d.Kind == AKind.Wait) { if (gcdFree) AddIdle("Wait", rule); return; }   // pressing nothing leaves the queue as it is
        var target = pendingTarget ?? Target;
        if (d.Kind == AKind.Ogcd)
        {
            if (T < LockUntil || !Usable(a, true)) return;
            if (d.NeedsTarget && (target is null || target.IsPlayer || Dist(target) > d.Range)) { if (gcdFree) AddIdle($"out of range: {d.Name}", rule); return; }
            Resolve(d, d.NeedsTarget ? target : W.Me, rule, null);
            LockUntil = T + 600;
            Weaves++;
            return;
        }
        if (!gcdFree || T < LockUntil)
        {
            // Not yet: the game queues it when the recast is nearly done and the client thinks it usable.
            if (PressEveryMs > 0 && Math.Max(GcdReadyAt, LockUntil) - T <= QueueMs && ActionReady(a) && !rule.EndsWith("[queued]")) queued = (a, rule, pendingTarget);
            else if (gcdFree) AddIdle("ability animation lock past the GCD", rule);
            return;
        }
        if (!Usable(a, true)) { AddIdle($"not ready: {d.Name}", rule); return; }
        if (d.NeedsTarget && (target is null || target.IsPlayer || Dist(target) > d.Range)) { AddIdle($"out of range: {d.Name}", rule); return; }
        // The server casts what the mudras really make, whatever the client showed on the button.
        if (NA.Jutsus.Contains(d.Id) && TrueJutsu() is var real and not 0 && real != d.Id) d = Defs[real];
        var mudra = NA.Mudras.Contains(d.Id);
        Weaves = 0;
        GcdReadyAt = T + (d.RecastMs > 0 ? d.RecastMs : GcdMs);
        LockUntil = T + (mudra ? 350 : 600);
        if (!mudra) { if (T >= 0) Gcds++; if (d.RecastMs == SkillSpeedGcd) LastGcdAt = T; }
        if (d.Id == NA.Rabbit && T >= 0) Rabbits++;
        Resolve(d, d.NeedsTarget ? target : W.Me, rule, null);
    }

    public string State()
    {
        string L(uint st) => Has(st) ? $"{Left(st):0}" : "-";
        return $"ninki {Ninki} kaze {Kazematoi} mudra {MudraCharges}ch/{cds[NA.Ten].ChargeRemaining(T):0}{(Has(NS.Mudra) ? $" flags {MudraFlags}" : "")}{(Has(NS.TenChiJin) ? $" tcj {TcjFlags}" : "")} " +
               $"kass {L(NS.Kassatsu)} shadow {L(NS.ShadowWalker)} raiju {StacksOf(NS.RaijuReady)} bunshin {StacksOf(NS.Bunshin)} pk {L(NS.PhantomReady)} higi {L(NS.Higi)} meisui {L(NS.Meisui)} tenri {L(NS.TenriJindoReady)} " +
               $"combo {(ComboTimer > 0 ? Defs[ComboAction].Name : "-")} kunai {Cd(NA.KunaisBane):0}{(DebuffOn(Target, NS.KunaisBane) ? $"(up {TargetLeft(Target, NS.KunaisBane):0})" : "")} doku {Cd(NA.Dokumori):0} " +
               $"kassCd {Cd(NA.Kassatsu):0} tcjCd {Cd(NA.TenChiJin):0} bunCd {Cd(NA.Bunshin):0} dwad {Cd(NA.DreamWithinADream):0} meisuiCd {Cd(NA.Meisui):0}";
    }

    private void Violation(string what)
    {
        if (T < 0) return;
        Violations[what] = Violations.GetValueOrDefault(what) + 1;
        Log.Add(new SimEvent(T, $"MODEL: {what}", "", ""));
    }

    private void AddNinki(int n)
    {
        var total = Ninki + n;
        if (total > 100) { if (T >= 0) { NinkiWasted += total - 100; Log.Add(new SimEvent(T, $"NINKI over the cap by {total - 100}", "", "")); } total = 100; }
        if (T >= 0) NinkiGained += total - Ninki;
        Ninki = total;
    }

    private void SpendNinki(int n, string what)
    {
        if (Ninki < n) { Violation($"{what} with {Ninki} Ninki"); Ninki = n; }
        Ninki -= n;
        if (T >= 0) NinkiSpent += n;
    }

    /// <summary> What the action does. logged: the enemies the real action damaged (ReplayLogged); null = the rules' own press. </summary>
    private void Resolve(NDef d, Actor? target, string rule, List<Actor>? logged)
    {
        lastUse[d.Id] = T;
        RuleFires[rule] = RuleFires.GetValueOrDefault(rule) + 1;
        if (cds.TryGetValue(CdKey(d.Id), out var cd) && !NA.Mudras.Contains(d.Id))
        {
            if (cd.Charges(T) >= 1) cd.Use(T);
            // The logged play: a press up to 1.5 s "early" is the log's timing, not the player's; the recast starts when it was due.
            else if (forced && cd.ChargeRemaining(T) <= 1.5) cd.Use(T + (int)(cd.ChargeRemaining(T) * 1000) + 1);
            else if (forced) Violation($"{d.Name} with {cd.ChargeRemaining(T):0} s of its recast left");
        }
        if (T >= -20000 && !NA.Mudras.Contains(d.Id))
        {
            Uses[d.Name] = Uses.GetValueOrDefault(d.Name) + 1;
            if (DebuffOn(Target, NS.KunaisBane) || d.Id == NA.KunaisBane) UsesInKunai[d.Name] = UsesInKunai.GetValueOrDefault(d.Name) + 1;
        }

        // Mudras: a charge for the first one unless Kassatsu pays; the status value says which were made.
        if (NA.Mudras.Contains(d.Id))
        {
            var m = MudraOf(d.Id);
            if (!Has(NS.Mudra))
            {
                if (!Has(NS.Kassatsu))
                {
                    var mc = cds[NA.Ten];
                    if (mc.Charges(T) >= 1) mc.Use(T);
                    else if (forced && mc.ChargeRemaining(T) <= 0.5) mc.Use(T + (int)(mc.ChargeRemaining(T) * 1000) + 1);
                    else if (T > 5000) Violation($"a mudra with no charge ({mc.ChargeRemaining(T):0.0} s to the next)");
                }
                Give(NS.Mudra, 6000, m);
            }
            else
            {
                var flags = MudraFlags;
                var (_, b, c) = Split(flags);
                var next = flags == 255 || UsedIn(flags, m) || c != 0 ? 255 : b == 0 ? flags | (m << 2) : flags | (m << 4);
                // The 6 s run from the first mudra: none of 367 Ninjutsu in the five top Ninjas' kills came later than 5.7 s
                // after its first mudra, so a later mudra isn't taken to refresh it.
                Mark(NS.Mudra);
                self[NS.Mudra] = (self[NS.Mudra].Expire, next);
            }
            Log.Add(new SimEvent(T, d.Name, "", rule, $"mudra {MudraFlags}"));
            return;
        }

        // Anything else while a mudra is up loses it: only its Ninjutsu may follow.
        var jutsu = NA.Jutsus.Contains(d.Id);
        var tcjJutsu = NA.TcjJutsus.Contains(d.Id);
        if (Has(NS.Mudra) && !jutsu)
        {
            Drop(NS.Mudra);
            if (T >= 0) MudrasBroken++;
            Lost($"Mudra (broken by {d.Name})");
        }

        double potency = d.Potency;
        var note = "";
        bool InCombo(uint from) => ComboUntil > T && ComboAction == from;
        void Combo(uint id) { ComboAction = id; ComboUntil = T + 30000; }
        void Positional(bool rear, int bonus)
        {
            var needed = NeedsPositionals(target);
            var angle = AngleTo(target);
            var geometry = PosAlways || angle == (rear ? "rear" : "flank");
            var tn = Has(NS.TrueNorth);
            Positionals.Add((T, d.Name, needed, geometry, tn, angle));
            if (!needed || geometry || tn) potency += bonus;
            note = !needed ? "no positional needed" : geometry ? (PosAlways ? "positional assumed" : $"{angle} hit") : tn ? $"True North ({angle})" : $"MISSED ({angle})";
        }

        if (jutsu || tcjJutsu)
        {
            if (jutsu)
            {
                if (Has(NS.Kassatsu)) { potency *= KassatsuMult; Drop(NS.Kassatsu); note = "Kassatsu"; }
                else if (d.Id is NA.HyoshoRanryu or NA.GokaMekkyaku) Violation($"{d.Name} without Kassatsu");
                Drop(NS.Mudra);
            }
            else
            {
                var m = MudraOf(d.Id);
                var flags = TcjFlags;
                var (a, b, _) = Split(flags);
                flags = a == 0 ? m : b == 0 ? flags | (m << 2) : flags | (m << 4);
                if ((flags >> 4) != 0) Drop(NS.TenChiJin);
                else self[NS.TenChiJin] = (self.TryGetValue(NS.TenChiJin, out var cur) ? cur.Expire : T + 6000, flags);
            }
            switch (d.Id)
            {
                case NA.Raiton or NA.TcjRaiton:
                    if (RaijuStacks >= 3 && Has(NS.RaijuReady)) { if (T >= 0) RaijuLost++; } else RaijuStacks = Has(NS.RaijuReady) ? RaijuStacks + 1 : 1;
                    Give(NS.RaijuReady, RaijuMs);
                    break;
                case NA.Suiton or NA.TcjSuiton or NA.Huton or NA.TcjHuton: Give(NS.ShadowWalker, ShadowWalkerMs); break;
                case NA.Doton or NA.TcjDoton: Give(NS.Doton, 18000); break;
            }
        }
        else
            switch (d.Id)
            {
                case NA.SpinningEdge: AddNinki(5); Combo(d.Id); break;
                case NA.GustSlash:
                    if (InCombo(NA.SpinningEdge)) { potency = 400; AddNinki(5); Combo(d.Id); }
                    else { ComboUntil = int.MinValue; if (forced) { potency = 400; AddNinki(5); Combo(d.Id); } }
                    break;
                case NA.AeolianEdge:
                    if (InCombo(NA.GustSlash) || forced) { potency = 400; AddNinki(15); }
                    if (Kazematoi > 0) { potency += 100; Kazematoi--; }
                    ComboUntil = int.MinValue;
                    Positional(true, 60);
                    break;
                case NA.ArmorCrush:
                    if (InCombo(NA.GustSlash) || forced)
                    {
                        potency = 440; AddNinki(15);
                        if (Kazematoi + 2 > 5 && T >= 0) KazematoiWasted += Kazematoi + 2 - 5;
                        Kazematoi = Math.Min(5, Kazematoi + 2);
                    }
                    ComboUntil = int.MinValue;
                    Positional(false, 60);
                    break;
                case NA.DeathBlossom: AddNinki(5); Combo(d.Id); break;
                case NA.HakkeMujinsatsu: if (InCombo(NA.DeathBlossom) || forced) { potency = 120; AddNinki(5); } ComboUntil = int.MinValue; break;
                case NA.ThrowingDaggers: AddNinki(5); break;
                case NA.PhantomKamaitachi:
                    if (!Has(NS.PhantomReady)) Violation("Phantom Kamaitachi without its Ready");
                    Drop(NS.PhantomReady); AddNinki(10);
                    break;
                case NA.ForkedRaiju or NA.FleetingRaiju:
                    if (StacksOf(NS.RaijuReady) <= 0) Violation("a Raiju without Raiju Ready");
                    else if (--RaijuStacks <= 0) Drop(NS.RaijuReady);
                    AddNinki(5);
                    break;
                case NA.Kassatsu: Give(NS.Kassatsu, 15000); break;
                case NA.Bunshin: SpendNinki(50, d.Name); Give(NS.Bunshin, 30000); BunshinStacks = 5; Give(NS.PhantomReady, PhantomMs); break;
                case NA.TenChiJin:
                    if (Has(NS.Kassatsu)) Violation("Ten Chi Jin under Kassatsu");
                    Give(NS.TenChiJin, 6000); Give(NS.TenriJindoReady, TenriMs);
                    break;
                case NA.TenriJindo:
                    if (!Has(NS.TenriJindoReady)) Violation("Tenri Jindo without its Ready");
                    Drop(NS.TenriJindoReady);
                    break;
                case NA.Meisui:
                    if (!Has(NS.ShadowWalker)) Violation("Meisui without Shadow Walker");
                    Drop(NS.ShadowWalker); AddNinki(50); Give(NS.Meisui, MeisuiMs);
                    break;
                case NA.Bhavacakra: SpendNinki(50, d.Name); if (Has(NS.Meisui)) { potency = 550; Drop(NS.Meisui); note = "Meisui"; } break;
                case NA.ZeshoMeppo:
                    SpendNinki(50, d.Name);
                    if (!Has(NS.Higi)) Violation("Zesho Meppo without Higi");
                    if (Has(NS.Meisui)) { potency = 850; Drop(NS.Meisui); note = "Meisui"; }
                    Drop(NS.Higi);
                    break;
                case NA.HellfrogMedium: SpendNinki(50, d.Name); break;
                case NA.DeathfrogMedium: SpendNinki(50, d.Name); Drop(NS.Higi); break;
                case NA.Dokumori: AddNinki(40); Give(NS.Higi, HigiMs); break;
                case NA.KunaisBane:
                    if (!Has(NS.ShadowWalker)) Violation("Kunai's Bane without Shadow Walker");
                    Drop(NS.ShadowWalker);
                    if (T >= 0) KunaiAt.Add(T);
                    break;
                case NA.TrueNorth: Give(NS.TrueNorth, TrueNorthMs); break;
                case NA.Feint:
                    if (target is { IsPlayer: false }) onTarget[(target.Id, NS.Feint)] = T + 15000;
                    Feints.Add((T, target, rule));
                    break;
                case NA.ShadeShift: Give(NS.ShadeShift, 20000); shadeLeft = 20; ShadeShifts.Add((T, rule, 0, "")); break;
                case NA.Bloodbath: Give(NS.Bloodbath, 20000); break;
                case NA.ArmsLength: Give(NS.ArmsLength, 6000); break;
                case NA.Sprint: Give(NS.Sprint, 10000); break;
                case NA.Hide: cds[NA.Ten] = new SamCd(20000, 2); break;
            }

        // A melee weaponskill ends Raiju Ready; a Bunshin shadow copies each weaponskill.
        var shadow = 0.0;
        if (NA.Melee.Contains(d.Id) && StacksOf(NS.RaijuReady) > 0)
        {
            if (T >= 0) RaijuLost += RaijuStacks;
            Lost($"Raiju Ready x{RaijuStacks} (ended by {d.Name})");
            RaijuStacks = 0; Drop(NS.RaijuReady);
        }
        if (NA.Shadowed.Contains(d.Id) && StacksOf(NS.Bunshin) > 0)
        {
            shadow = d.Aoe > 0 ? 80 : 160;
            AddNinki(5);
            if (--BunshinStacks <= 0) Drop(NS.Bunshin);
        }

        // Damage: per enemy hit, with your Kunai's Bane and Dokumori on it and the party's raid buffs.
        if ((potency > 0 || shadow > 0) && T >= -1000 && target is { IsPlayer: false })
        {
            var at = Math.Max(0, T);
            foreach (var e in logged ?? Around(target, d.Aoe))
            {
                var kunai = DebuffOn(e, NS.KunaisBane);
                var mult = (kunai ? KunaiMult : 1) * (DebuffOn(e, NS.Dokumori) ? DokumoriMult : 1) * W.RaidBuffs(e, at).Mult;
                if (potency > 0) Damage.Add((at, d.Name, potency, mult, kunai));
                if (shadow > 0) Damage.Add((at, "Bunshin shadow", shadow, mult, kunai));
            }
            // The debuffs go on after the hit that applies them.
            if (d.Id is NA.KunaisBane or NA.Dokumori)
                foreach (var e in logged ?? Around(target, d.Aoe))
                    onTarget[(e.Id, d.Id == NA.KunaisBane ? NS.KunaisBane : NS.Dokumori)] = T + (d.Id == NA.KunaisBane ? KunaiMs : DokumoriMs);
        }
        Log.Add(new SimEvent(T, d.Name, target is null || target == W.Me ? "" : target.Name, rule, note));
        GaugeTrace.Add((T, d.Name, Ninki, Kazematoi));
    }

    // ---------------- the logged player through the same model ----------------

    private static readonly Dictionary<string, uint> ByName = Defs.Values.Where(d => !NA.TcjJutsus.Contains(d.Id) && d.Id is not (NA.TenCombo or NA.ChiCombo or NA.JinCombo or NA.Wait))
        .GroupBy(d => d.Name).ToDictionary(g => g.Key, g => g.First().Id, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    ///     Runs the logged player's own actions (to endMs) through the state machine, at their logged times and on the enemies they
    ///     really hit: the same potencies, gauge and debuff windows as the rules get. Combo steps count as in combo. What the model
    ///     says couldn't have happened is counted in Violations (a check of the model, not of the player).
    /// </summary>
    /// <summary> ReplayLogged calls this every StepMs of the logged timeline (the plan audit reads the rule files' values there). </summary>
    public Action? OnStep;
    public int StepMs = 100;

    private void AdvanceTo(int t)
    {
        if (OnStep is null) { if (t > T) Advance(t - T); return; }
        while (T + StepMs < t) { Advance(StepMs); OnStep(); }
        if (t > T) { Advance(t - T); OnStep(); }
    }

    public void ReplayLogged(int endMs)
    {
        forced = true;
        var mine = W.R.Actions.Where(e => e.Source.Id == W.Me.Id && e.T < endMs).GroupBy(e => e.Sequence != 0 ? (long)e.Sequence : ((long)e.ActionId << 32) + e.T)
            .Select(g => g.First()).OrderBy(e => e.T).ToList();
        if (mine.Count > 0) T = Math.Min(0, mine[0].T) - 1;
        foreach (var e in mine)
        {
            AdvanceTo(e.T);
            if (W.Dead(W.Me, T) || !ByName.TryGetValue(e.Name, out var id)) continue;
            if (Has(NS.TenChiJin))
                id = id switch
                {
                    NA.FumaShuriken => NA.TcjFumaTen, NA.Katon => NA.TcjKaton, NA.Raiton => NA.TcjRaiton, NA.Hyoton => NA.TcjHyoton,
                    NA.Huton => NA.TcjHuton, NA.Doton => NA.TcjDoton, NA.Suiton => NA.TcjSuiton, _ => id,
                };
            var d = Defs[id];
            // Bloodbath's heals come through as more "Bloodbath" lines for its 20 s (FFLogs rebuilds): only the press counts.
            if (id == NA.Bloodbath && (Has(NS.Bloodbath) || cds[NA.Bloodbath].Charges(T) < 1)) continue;
            if (NA.Mudras.Contains(id))
            {
                // Only the charge matters here; the Ninjutsu's name says what was made.
                if (!Has(NS.Mudra) && !Has(NS.Kassatsu) && !Has(NS.TenChiJin)) Resolve(d, W.Me, "logged", null);
                else if (!Has(NS.TenChiJin)) Give(NS.Mudra, 6000, 1);
                continue;
            }
            var damaged = e.Hits.Where(h => h.Kind == HitKind.Damage && !h.Target.IsPlayer).Select(h => h.Target).Distinct().ToList();
            var tgt = e.PrimaryTarget is { IsPlayer: false } p ? p : damaged.FirstOrDefault() ?? Target;
            if (d.Kind == AKind.Gcd && T >= 0) { Gcds++; if (d.RecastMs == SkillSpeedGcd) LastGcdAt = T; }
            // Phantom Kamaitachi's damage is the shadow's (a pet in the log): the player's own line has no hit.
            if (d.Potency > 0 && damaged.Count == 0 && d.NeedsTarget && d.Id != NA.PhantomKamaitachi)
            {
                NoHit[d.Name] = NoHit.GetValueOrDefault(d.Name) + 1;
                continue;
            }
            if (d.Aoe > 0 && damaged.Count > 0 && tgt is { IsPlayer: false } && T >= 0)
                AoeCheck = (AoeCheck.Actual + damaged.Count, AoeCheck.ToEdge + Around(tgt, d.Aoe, true).Count, AoeCheck.ToCentre + Around(tgt, d.Aoe, false).Count);
            Resolve(d, d.NeedsTarget ? tgt : W.Me, "logged", damaged.Count > 0 ? damaged : null);
        }
        AdvanceTo(endMs);
    }

    private void UpdateRaidWindow()
    {
        if (T < 0) { windowStart = null; inWindow = false; return; }
        var up = W.RaidBuffs(Target, T).Count > 0;
        if (up && !inWindow) windowStart = T;
        inWindow = up;
    }

    /// <summary> RaidSchedule.SecondsUntilNext (as SamSim.RaidIn). </summary>
    public double RaidIn()
    {
        if (inWindow) return 0;
        if (T < 0) return 2;
        double next = windowStart is { } s ? s + 120000 : 2000 + 120000 * Math.Ceiling((T - 2000) / 120000.0);
        return Math.Max(0, next - T) / 1000.0;
    }

    public double StoodStill => W.Moving(T) ? 0 : (lastMovingAt == int.MinValue ? 999 : (T - lastMovingAt) / 1000.0);

    public double Cd(uint id)
    {
        id = OriginalHook(id);
        if (NA.TcjJutsus.Contains(id) || id is NA.TenCombo or NA.ChiCombo or NA.JinCombo) return Math.Max(0, GcdReadyAt - T) / 1000.0;
        if (cds.TryGetValue(CdKey(id), out var c)) return c.Remaining(T);
        return Defs.TryGetValue(id, out var d) && d.Kind == AKind.Gcd ? Math.Max(0, GcdReadyAt - T) / 1000.0 : 0;
    }

    /// <summary> Charges and the next charge are the mudras' own even while the game shows the combo or Ten Chi Jin buttons. </summary>
    private static uint ChargeKey(uint id) => MudraOf(id) != 0 ? NA.Ten : CdKey(id);

    public double Charges(uint id) => cds.TryGetValue(ChargeKey(id), out var c) ? c.Charges(T) : ActionReady(id) ? 1 : 0;
    public double ChargeCd(uint id) => cds.TryGetValue(ChargeKey(id), out var c) ? c.ChargeRemaining(T) : 0;
    public bool JustUsed(uint id, double secs) => lastUse.TryGetValue(id, out var t) && T - t <= secs * 1000;

    public bool InRange(uint id)
    {
        if (!Defs.TryGetValue(OriginalHook(id), out var d)) return false;
        return !d.NeedsTarget || Target is { } t && Dist(t) <= d.Range;
    }

    // ---------------- gauge fields (Dalamud's NINGauge) ----------------

    public Func<double>? Gauge(string field) => field.ToLowerInvariant() switch
    {
        "ninki" => () => Ninki,
        "kazematoi" => () => Kazematoi,
        _ => null,
    };

    // ---------------- the rule functions (RuleBuiltins.cs names and meanings) ----------------

    public IReadOnlyDictionary<string, RuleFunction> Functions()
    {
        var f = new Dictionary<string, RuleFunction>(StringComparer.OrdinalIgnoreCase);
        void F(string name, ParamKind[] p, int req, Func<RuleArg[], Func<double>> bind) => Fn(f, name, p, req, bind);
        void Val(string name, Func<double> get) => V(f, name, get);
        ParamKind[] Act = [ParamKind.Action], St = [ParamKind.Status];
        AddMath(f);
        AddEnemyCasts(f, W, () => T);
        AddWorld(f, W, () => T, () => Target);

        F("ready", Act, 1, a => { var id = a[0].Id; return () => B(ActionReady(id)); });
        F("cd", Act, 1, a => { var id = a[0].Id; return () => Cd(id); });
        F("charges", Act, 1, a => { var id = a[0].Id; return () => Charges(id); });
        F("chargeCd", Act, 1, a => { var id = a[0].Id; return () => ChargeCd(id); });
        F("justUsed", [ParamKind.Action, ParamKind.Number], 1, a => { var id = a[0].Id; var s = a[1].Value; return () => B(JustUsed(id, s?.Invoke() ?? 3)); });
        F("inRange", Act, 1, a => { var id = a[0].Id; return () => B(InRange(id)); });
        F("combo", Act, 1, a => { var id = a[0].Id; return () => B(ComboTimer > 0 && ComboAction == id); });
        F("enemies", Act, 1, a => { var id = a[0].Id; return () => Target is { } t ? Around(t, Defs.TryGetValue(OriginalHook(id), out var d) && d.Aoe > 0 ? d.Aoe : 5).Count : 0; });
        F("hook", Act, 1, a => { var id = a[0].Id; return () => OriginalHook(id); });
        F("buff", St, 1, a => { var id = a[0].Id; return () => B(Sees(id)); });
        F("buffTime", St, 1, a => { var id = a[0].Id; return () => SeesLeft(id); });
        F("buffStacks", St, 1, a => { var id = a[0].Id; return () => SeesStacks(id); });
        F("buffAny", St, 1, a => { var id = a[0].Id; return () => B(Sees(id) || W.OthersHave(W.Me, id, T)); });
        F("buffAnyTime", St, 1, a => { var id = a[0].Id; return () => Math.Max(SeesLeft(id), W.OthersTime(W.Me, id, T)); });
        F("debuff", St, 1, a => { var id = a[0].Id; return () => B(DebuffOn(Target, id)); });
        F("debuffTime", St, 1, a => { var id = a[0].Id; return () => TargetLeft(Target, id); });
        F("debuffAny", St, 1, a => { var id = a[0].Id; return () => Target is { } t ? B(DebuffOn(t, id) || W.OthersHave(t, id, T)) : 0; });
        F("debuffAnyTime", St, 1, a => { var id = a[0].Id; return () => Target is { } t ? Math.Max(TargetLeft(t, id), W.OthersTime(t, id, T)) : 0; });
        Val("gcd", () => GcdMs / 1000.0);
        Val("remainingGcd", () => Math.Max(0, GcdReadyAt - T) / 1000.0);
        Val("canWeave", () => B(CanWeave()));
        Val("moving", () => B(!StillAlways && W.Moving(T)));
        Val("stoodStill", () => StillAlways ? 999 : StoodStill);
        Val("movingTime", () => StillAlways || movingSince == int.MinValue ? 0 : (T - movingSince) / 1000.0);
        Val("sinceGcd", () => LastGcdAt == int.MinValue ? 99 : (T - LastGcdAt) / 1000.0);
        Val("inMelee", () => Target is { } t ? B(Dist(t) <= 3) : 0);
        Val("distance", () => Target is { } t ? Dist(t) : 0);
        Val("rear", () => B(PosAlways || AngleTo(Target) == "rear"));
        Val("flank", () => B(PosAlways || AngleTo(Target) == "flank"));
        Val("front", () => B(!PosAlways && AngleTo(Target) == "front"));
        Val("needsPositionals", () => B(NeedsPositionals(Target)));
        Val("countdown", () => T < 0 ? -T / 1000.0 : 0);
        Val("comboTimer", () => ComboTimer);
        Val("comboAction", () => ComboTimer > 0 ? ComboAction : 0);
        Val("mp", () => 10000);
        Val("casting", () => 0);
        Val("raidIn", RaidIn);
        foreach (var n in new[] { "raidwide", "stackMarker", "tankbuster", "canEsuna", "healCleansable", "selfShielded", "tanksUnshielded", "healersUnshielded", "dpsUnshielded", "partyUnshielded" }) Val(n, () => 0);
        Val("raidwideIn", () => 99);
        // Party values for the Dancing Mad plan layer, as in the Samurai and Gunbreaker replays.
        IEnumerable<Actor> Living(bool inRange = true) => W.Party.Where(p => !W.Dead(p, T) && (!inRange || p.Id == W.Me.Id || System.Numerics.Vector2.Distance(W.Pos(p, T), W.Pos(W.Me, T)) <= 30));
        F("partyJob", [ParamKind.Name], 1, a => { var ab = a[0].Name!.Trim().ToUpperInvariant(); return () => W.Party.Count(p => p.Id != W.Me.Id && World.JobAbbr(p) == ab); });
        Val("partyAvgHp", () => Living(false).Select(p => W.HpPct(p, T)).DefaultIfEmpty(100).Average());
        Val("partyLowestHp", () => Living().Select(p => W.HpPct(p, T)).DefaultIfEmpty(100).Min());
        F("partyBelow", [ParamKind.Number], 1, a => { var n = a[0].Value!; return () => Living().Count(p => W.HpPct(p, T) <= n()); });
        Val("partyAlive", () => Living(false).Count());
        Val("partyDead", () => W.Party.Count(p => W.Dead(p, T)));
        F("partyWith", St, 1, a => { var id = a[0].Id; return () => { var l = Living(false).ToList(); return l.Count == 0 ? 0 : 100.0 * l.Count(p => HasAnyOn(p, id)) / l.Count; }; });
        Val("partyInCombat", () => B(T >= 0));
        Val("tankHp", () => Living().Where(World.IsTank).Select(p => W.HpPct(p, T)).DefaultIfEmpty(100).Min());
        F("tankHas", St, 1, a => { var id = a[0].Id; return () => B(Living(false).Any(p => World.IsTank(p) && HasAnyOn(p, id))); });
        Actor? TT() => W.BossTarget(Target, T) is { } tt && !W.Dead(tt, T) ? tt : null;
        Val("ttIsParty", () => B(TT() is not null));
        Val("ttIsTank", () => B(TT() is { } t && World.IsTank(t)));
        Val("ttIsSelf", () => B(TT()?.Id == W.Me.Id));
        Val("ttHp", () => TT() is { } t ? W.HpPct(t, T) : 100);
        F("ttHas", St, 1, a => { var id = a[0].Id; return () => B(TT() is { } t && HasAnyOn(t, id)); });
        Val("canRaise", () => B(W.Party.Any(p => W.Dead(p, T))));
        Val("button", () => Trigger);
        Val("buttonType", () => 1);
        return f;
    }
}
