using RaidReplay.Core.Model;

/// <summary>
///     Dancing Mad Phase 3's Earthquake as a model the Astrologian rules heal for real (2026-12-18, user: "just make sure the
///     accretions are removed before they expire without killing anyone"). The plain replay shows the rules the logged
///     party's HP and Accretions, and that party's own pure healer takes the Accretions off before the plan gets to;
///     here, from Earthquake's hit to 26 s after its cast, the party's HP, the Accretions, the Primordial Crusts and the
///     earth crystal's pulses are simulated:
///
///       - the drop (cast +7.05, not the action's line at +5.0) leaves everyone alive on 1 HP; the Crusts and the two logged holders' Accretions (14 s) come at +7.33;
///       - heals: the rules' own (potency x HP per potency), and every logged heal and heal tick of that window except a pure
///         healer's (White Mage, Astrologian: the role the rules are standing in for) at its raw amount, capped at max HP;
///       - damage: every logged hit of the window except the logged pulses and the Earthquake itself (boss auto-attacks stay);
///       - an Accretion comes off when its holder is at full HP; a hit that would kill someone with a Crust leaves them on 1 HP
///         and breaks it; either makes a pulse 1.1 s later: PulsePct of max HP on everyone alive and a 1.96 s vulnerability;
///         a pulse on someone inside that vulnerability is the wipe;
///       - an Accretion still up 14 s after it landed has expired.
///
///     The rules see the model's HP and its Accretion / Crust / vulnerability statuses (and when one was last lost) in place
///     of the log's for that window. Everything else about the pull is the log.
/// </summary>
internal sealed class AstEqModel
{
    public const uint Accretion = 1604, Crust = 5454, Vuln = 3372;

    private sealed class Member
    {
        public Actor A = null!;
        public double Hp, Max;
        public bool Alive = true, HasCrust, HasAcc;
        public int VulnUntil = int.MinValue, AccOff = int.MinValue;
        public string AccBy = "";
    }

    private readonly World w;
    private readonly double hpPerPot;
    private readonly int eq, hitAt, accAt, accEnd, end;
    private readonly Dictionary<uint, Member> members = new();
    private readonly List<(int T, uint Target, double Amount, bool Heal, string Src)> events = new();
    private int ei;
    private readonly List<(int T, string Why)> pendingPulses = new();
    private int lastAccOff = -1, lastCrustOff = -1;
    private bool started, accGiven, expiredChecked;

    public readonly double PulsePct;
    /// <summary> The pull's own first and second Accretion pulses (largest hit as % of max HP, a shield's share included), when logged and not a wipe's. </summary>
    private readonly List<(double Pct, double Flat, double TankFlat)> loggedPulses = new();
    private int closeAt = int.MaxValue;
    public bool LogEnded;
    public readonly List<string> Log = new();
    public bool Wipe, Expired;
    public int Deaths, CrustBreaks, Pulses;
    /// <summary> The lowest HP % any pulse left someone on (100: no pulse). </summary>
    public double LowestAfterPulse = 100;
    public readonly List<(string Holder, string Role, double OffAt, string By)> Off = new();
    public int EqMs => eq;
    /// <summary> The logged player the rules stand in for holds an Accretion and is no healer: the rules read "the healer's" and "the DPS's" by job, so that pull's order is not the rules'. </summary>
    public bool StandInHolds => holders.Contains(w.Me.Id) && !World.IsHealer(w.Me);

    public static AstEqModel? TryCreate(World w, AstSim? sim, double hpPerPot, double pulsePct)
    {
        var casts = w.R.Casts.Where(c => c.Name == "Earthquake" && !c.Source.IsPlayer).Select(c => c.StartMs).OrderBy(t => t).ToList();
        if (casts.Count == 0 || hpPerPot <= 0) return null;
        var m = new AstEqModel(w, hpPerPot, pulsePct, casts[0]);
        return m.members.Count >= 4 && m.holders.Count >= 1 ? m : null;
    }

    private readonly HashSet<uint> holders = new();
    private readonly List<(int T, double Pct, double Flat, double TankFlat)> pulseSeen = new();

    private AstEqModel(World w, double hpPerPot, double pulsePct, int eq)
    {
        this.w = w; this.hpPerPot = hpPerPot; PulsePct = pulsePct; this.eq = eq;
        // 2026-12-30: the party's HP drops 7.05 s after the cast starts, with the Accretions (+7.33), not at the action's own
        // line (+4.96): every one of the 36 Earthquakes of Dec 24-30 reads 1 HP from +7.02 to +7.08. Until then the party is at
        // its logged HP (full). The model had the drop at +5.0, which gave the rules a Helios and 2 s of healing before the
        // Accretions that no live pull has (it called the Dec 30 13:59 wipe "ok").
        hitAt = eq + 7050; accAt = eq + 7330; accEnd = accAt + 14000; end = eq + 26000;
        var r = w.R;
        foreach (var p in w.Party.Where(p => p.MaxHp > 0 && !w.Dead(p, hitAt)))
            members[p.Id] = new Member { A = p, Max = p.MaxHp, Hp = p.Hp.At(hitAt - 1, p.MaxHp) };
        foreach (var s in r.Statuses.Where(s => s.StatusId == Accretion && s.StartMs >= eq && s.StartMs <= eq + 12000 && members.ContainsKey(s.Target.Id)))
            holders.Add(s.Target.Id);
        bool Pure(Actor a) => (int)a.Job is 24 or 33;   // White Mage, Astrologian: the healer the rules replace
        foreach (var a in r.Actions)
        {
            if (!a.Source.IsPlayer && a.Source.Kind != ActorKind.Pet)
            {
                if (a.Name == "Earthquake")
                {
                    // the cast's own hit and the logged pulses: the model makes its own, at the logged pulses' size
                    foreach (var g in a.Hits.Where(x => x.T > accAt && x.T <= end && x.Target.MaxHp > 0 && x.Damage > 0).GroupBy(x => x.T / 400))
                    {
                        var top = g.MaxBy(x => 100.0 * x.Damage / x.Target.MaxHp)!;
                        var pct = 100.0 * top.Damage / top.Target.MaxHp;
                        // What the tanks took of it (their mitigation and all): 12-13% of max HP on Dec 30 13:59 against 33-35% on the
                        // rest; 65% of the others' hit when the log has no tank in it.
                        var tankTop = g.Where(x => World.IsTank(x.Target)).Select(x => (double)x.Damage).DefaultIfEmpty(0.65 * top.Damage).Max();
                        if (pct is > 5 and < 45) pulseSeen.Add((g.Min(x => x.T), pct, top.Damage, tankTop));
                    }
                    continue;
                }
                foreach (var x in a.Hits.Where(x => x.T > hitAt && x.T <= end && members.ContainsKey(x.Target.Id) && x.Kind is HitKind.Damage or HitKind.Blocked or HitKind.Parried && x.Damage > 0))
                    events.Add((x.T, x.Target.Id, x.Damage, false, a.Name));
                continue;
            }
            if (Pure(a.Source) || a.Source.Id == w.Me.Id && Pure(w.Me)) continue;
            if (a.Name is "Stellar Explosion" or "Stellar Burst") continue;   // the logged Astrologian's Earthly Star (its own actor)
            foreach (var x in a.Hits.Where(x => x.T > hitAt && x.T <= end && members.ContainsKey(x.Target.Id) && x.Kind == HitKind.Heal && x.Heal > 0))
                events.Add((x.T, x.Target.Id, x.Heal, true, $"{a.Source.Name}'s {a.Name}"));
        }
        foreach (var tk in r.Ticks.Where(tk => tk.IsHeal && tk.T > hitAt && tk.T <= end && members.ContainsKey(tk.Target.Id) && tk.Amount > 0 && (tk.Source is null || !Pure(tk.Source))))
            events.Add((tk.T, tk.Target.Id, tk.Amount, true, "a logged heal tick"));
        events.Sort((x, y) => x.T != y.T ? x.T.CompareTo(y.T) : x.Heal.CompareTo(y.Heal));
        loggedPulses.AddRange(pulseSeen.OrderBy(x => x.T).Select(x => (x.Pct, x.Flat, x.TankFlat)));
        LogEnded = r.EndMs < accEnd;
    }

    // Damage the model dealt (the drop to 1 HP, pulses, logged hits), for Macrocosmos's compiled heal: the drop counts
    // (2026-12-30 13:59: its heal at expiry restored 74% of max HP, half of the drop plus the first pulse, and 200 potency).
    private readonly List<(int T, uint Target, double Dmg)> taken = new();

    /// <summary> Damage the model dealt to the player from <paramref name="from" /> to <paramref name="to" />; null outside the model. </summary>
    public double? Taken(Actor p, int from, int to) =>
        !started || to < hitAt || !members.ContainsKey(p.Id) ? null : taken.Where(x => x.Target == p.Id && x.T >= from && x.T <= to).Sum(x => x.Dmg);

    public bool Verbose;
    /// <summary> Logged heals of other players may take an Accretion off (the loose model); off: only the rules' own can. </summary>
    public bool OthersRemove;
    private (int T, string Src) lastRulesHeal;
    private int nextSnap = int.MinValue;
    public bool Active(int t) => t >= hitAt && t <= Math.Min(end, closeAt);

    /// <summary> HP % as the rules see it inside the window; null outside it or for someone the model doesn't hold. </summary>
    public double? Pct(Actor p, int t) => Active(t) && started && members.TryGetValue(p.Id, out var m) ? (m.Alive ? Math.Clamp(100.0 * m.Hp / m.Max, 0, 100) : 0) : null;

    /// <summary> The model's Accretion, Crust and vulnerability inside the window; null: not the model's to say. </summary>
    public bool? Status(Actor p, uint status, int t)
    {
        if (status is not (Accretion or Crust or Vuln) || !Active(t) || !started) return null;
        if (!members.TryGetValue(p.Id, out var m) || !m.Alive) return false;
        return status == Accretion ? m.HasAcc : status == Crust ? m.HasCrust : m.VulnUntil > t;
    }

    /// <summary> When the party last lost the status (ms), -1 never; null: not the model's to say. </summary>
    public int? LastLost(uint status, int t) => !Active(t) || !started ? null : status == Accretion ? lastAccOff : status == Crust ? lastCrustOff : null;

    public void AdvanceTo(int t)
    {
        if (t < hitAt || t > Math.Min(end, closeAt) + 20) return;
        if (!started)
        {
            started = true;
            foreach (var m in members.Values) { taken.Add((hitAt, m.A.Id, Math.Max(0, m.Hp - 1))); m.Hp = 1; }
            Say(hitAt, "Earthquake's drop: everyone on 1 HP (the Crusts and Accretions come at +7.3)");
            foreach (var m in members.Values.Where(m => World.IsTank(m.A)))
            {
                var inv = w.R.Statuses.Where(st => st.Target.Id == m.A.Id && st.StatusId is 82 or 409 or 810 or 811 or 3255 or 1836 && st.EndMs > hitAt && st.StartMs < end).ToList();
                if (inv.Count > 0) Say(hitAt, $"   {m.A.Name} ({World.JobAbbr(m.A)}): {string.Join(", ", inv.Select(st => $"{st.Name} +{(st.StartMs - eq) / 1000.0:0.0} to +{(st.EndMs - eq) / 1000.0:0.0}"))}");
            }
        }
        while (true)
        {
            var nextEvent = ei < events.Count ? events[ei].T : int.MaxValue;
            var nextPulse = pendingPulses.Count > 0 ? pendingPulses.Min(p => p.T) : int.MaxValue;
            var nextAcc = !accGiven ? accAt : int.MaxValue;
            var next = Math.Min(nextEvent, Math.Min(nextPulse, nextAcc));
            if (next > t) break;
            if (next == nextAcc)
            {
                accGiven = true;
                foreach (var m in members.Values.Where(m => m.Alive)) m.HasCrust = true;
                foreach (var m in members.Values.Where(m => m.Alive && holders.Contains(m.A.Id))) { m.HasAcc = true; m.Hp = Math.Min(m.Hp, m.Max - 1); }
                Say(accAt, $"Accretion on {string.Join(" and ", members.Values.Where(m => m.HasAcc).Select(m => $"{m.A.Name} ({World.RoleOf(m.A)})"))}");
            }
            else if (next == nextPulse)
            {
                var p = pendingPulses.First(x => x.T == nextPulse);
                pendingPulses.Remove(p);
                Pulse(p.T, p.Why);
            }
            else
            {
                var e = events[ei++];
                if (!members.TryGetValue(e.Target, out var m) || !m.Alive) continue;
                if (e.Heal) Heal(m, e.T, e.Amount, e.Src, rules: false);
                else if (e.T >= accAt) Hit(m, e.T, e.Amount, e.Src);   // nothing logged kills in the 2.4 s between the hit and the Crusts
            }
        }
        if (Verbose && started && t >= nextSnap && t <= Math.Min(end, closeAt))
        {
            nextSnap = (nextSnap == int.MinValue ? hitAt : nextSnap) + 1500;
            var alive = members.Values.Where(m => m.Alive).ToList();
            var others = alive.Where(m => !m.HasAcc && !World.IsTank(m.A)).Select(m => 100 * m.Hp / m.Max).OrderBy(x => x).ToList();
            Say(t, $"   HP: tanks {string.Join("/", alive.Where(m => World.IsTank(m.A)).Select(m => $"{100 * m.Hp / m.Max:0}"))}  holders {string.Join("/", alive.Where(m => m.HasAcc).Select(m => $"{World.RoleOf(m.A)} {100 * m.Hp / m.Max:0}"))}  others {string.Join("/", others.Select(x => $"{x:0}"))}");
        }
        if (!expiredChecked && t >= accEnd)
        {
            expiredChecked = true;
            foreach (var m in members.Values.Where(m => m.Alive && m.HasAcc))
            {
                Expired = true; m.HasAcc = false;
                Say(accEnd, $"EXPIRED: {m.A.Name}'s Accretion ran its 14 s (HP {100 * m.Hp / m.Max:0}%)");
            }
            if (closeAt == int.MaxValue) closeAt = accEnd + 100;
        }
    }

    /// <summary> A heal of the rules' (potency already multiplied out). </summary>
    public void RulesHeal(int t, Actor target, double potency, string src, string rule)
    {
        if (!Active(t) || !started || !members.TryGetValue(target.Id, out var m) || !m.Alive) return;
        if (Verbose && (lastRulesHeal.T != t || lastRulesHeal.Src != src)) { lastRulesHeal = (t, src); Say(t, $"   rules: {src} [{rule.Replace("DMU mitigation plan (Astrologian): ", "plan: ")}] ({potency:0} potency on {target.Name}...)"); }
        Heal(m, t, potency * hpPerPot, $"the rules' {src} [{rule}]", rules: true);
    }

    // The Astrologian is the one who takes the Accretions off (user, 2026-12-18): a logged heal of anyone else's brings a
    // holder up but never completes it (their heals were sized for the HP of the real pull, not this one's), so every
    // removal here is the rules' own doing, wanted or not.
    private void Heal(Member m, int t, double amount, string src, bool rules)
    {
        m.Hp = Math.Min(m.HasAcc && !rules && !OthersRemove ? m.Max - 1 : m.Max, m.Hp + amount);
        if (rules || OthersRemove) Fill(m, t, src);
    }

    private void Fill(Member m, int t, string src)
    {
        if (!m.HasAcc || m.Hp < m.Max || t < accAt) return;
        m.HasAcc = false; m.AccOff = t; m.AccBy = src;
        var since = lastAccOff < 0 ? "" : $", {(t - lastAccOff) / 1000.0:0.0} s after the other";
        lastAccOff = t;
        Off.Add((m.A.Name, World.RoleOf(m.A), (t - eq) / 1000.0, src));
        var others = members.Values.Where(x => x.Alive && !x.HasAcc && x != m).ToList();
        var low = others.Count == 0 ? 100 : others.Min(x => 100 * x.Hp / x.Max);
        var tanks = members.Values.Where(x => x.Alive && World.IsTank(x.A)).Select(x => 100 * x.Hp / x.Max).DefaultIfEmpty(100).Min();
        Say(t, $"Accretion OFF {m.A.Name} ({World.RoleOf(m.A)}) by {src}{since}; lowest other {low:0}%, lowest tank {tanks:0}%");
        pendingPulses.Add((t + 1100, $"{m.A.Name}'s Accretion"));
        // Both off: the model ends once the last pulse and its vulnerability are over (what follows is the next mechanic).
        if (accGiven && members.Values.All(x => !x.HasAcc)) closeAt = t + 3300;
    }

    private void Hit(Member m, int t, double dmg, string src)
    {
        // A tank's logged invulnerability: Hallowed Ground takes nothing; Holmgang, Superbolide and Living Dead hold at 1 HP
        // without the Crust being what saves them.
        if (w.OthersHave(m.A, 82, t) || HasOwn(m.A, 82, t)) return;
        if (new uint[] { 409, 1836, 810, 811, 3255 }.Any(st => w.OthersHave(m.A, st, t) || HasOwn(m.A, st, t))) { m.Hp = Math.Max(1, m.Hp - dmg); return; }
        taken.Add((t, m.A.Id, Math.Min(dmg, Math.Max(0, m.Hp - (m.HasCrust ? 1 : 0)))));
        m.Hp -= dmg;
        if (m.Hp > 0) return;
        if (m.HasCrust)
        {
            m.Hp = 1; m.HasCrust = false; lastCrustOff = t; CrustBreaks++;
            Say(t, $"CRUST BREAKS on {m.A.Name} ({World.RoleOf(m.A)}) from {src}");
            pendingPulses.Add((t + 1100, $"{m.A.Name}'s Crust"));
            return;
        }
        m.Alive = false; m.Hp = 0; m.HasAcc = false; Deaths++;
        Say(t, $"DEATH {m.A.Name} ({World.RoleOf(m.A)}) from {src}");
    }

    private bool HasOwn(Actor a, uint status, int t) => w.R.Statuses.Any(st => st.StatusId == status && st.Target.Id == a.Id && st.StartMs <= t && st.EndMs > t);

    private void Pulse(int t, string why)
    {
        Pulses++;
        var inVuln = members.Values.Where(m => m.Alive && m.VulnUntil > t).ToList();
        if (inVuln.Count > 0)
        {
            Wipe = true;
            Say(t, $"WIPE: the pulse from {why} lands inside the last one's vulnerability ({inVuln.Count} players)");
            foreach (var m in members.Values.Where(m => m.Alive)) { m.Alive = false; m.Hp = 0; }
            return;
        }
        // The pull's own pulses by order when it logged them (the largest hit as % of max HP), else PulsePct.
        // 2026-12-30: the DPS and healers take the logged pulse's largest hit, the tanks what the log's tanks took of it (the
        // Dec 30 13:59 pulse: 33-35% on the DPS and healers, 12-13% on the tanks). It used to take the same % from the tanks,
        // which kept the rules on them; in 72 logged removals a Crust broke after 4, whatever the tanks' HP was.
        var ownDps = members.Values.Where(m => !World.IsTank(m.A)).Select(m => m.Max).DefaultIfEmpty(200000).Max();
        var fallback = (Pct: PulsePct, Flat: PulsePct / 100.0 * ownDps, TankFlat: 0.65 * PulsePct / 100.0 * ownDps);
        var logged = Pulses <= loggedPulses.Count ? loggedPulses[Pulses - 1] : loggedPulses.Count > 0 ? loggedPulses.MaxBy(x => x.Pct) : fallback;
        if (Pulses > loggedPulses.Count && logged.Pct < PulsePct) logged = fallback;
        var size = logged.Pct; var flat = logged.Flat; var tankFlat = logged.TankFlat;
        double Dmg(Member m) => World.IsTank(m.A) ? Math.Min(tankFlat, flat) : Math.Min(flat, size / 100.0 * m.Max);
        Say(t, $"pulse from {why}: {size:0}% of a DPS's max HP ({flat / 1000:0}k) on everyone");
        // What the pulse leaves: the lowest HP % among those it hit (0: a Crust held them or they died). The margin of the plan.
        var before = members.Values.Where(m => m.Alive).Select(m => 100.0 * (m.Hp - Dmg(m)) / m.Max).DefaultIfEmpty(100).Min();
        LowestAfterPulse = Math.Min(LowestAfterPulse, Math.Max(0, before));
        foreach (var m in members.Values.Where(m => m.Alive).ToList())
        {
            m.VulnUntil = t + 1960;
            Hit(m, t, Dmg(m), "the pulse");
        }
        Say(t, $"   the pulse leaves the lowest on {Math.Max(0, before):0}%");
    }

    private void Say(int t, string s) => Log.Add($"+{(t - eq) / 1000.0,5:0.0}  {s}");

    public bool BothOff => !Expired && members.Values.All(m => !m.HasAcc) && Off.Count >= holders.Count(h => members.ContainsKey(h));
    public string Verdict => Wipe ? "WIPE" : Expired ? "EXPIRED" : Deaths > 0 ? "DEATH" : LogEnded && !BothOff ? "log ended" : !BothOff ? "NOT OFF" : "ok";
}
