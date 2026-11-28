namespace RuleSim.Actions;

// Whose stats a heal runs on: the same potency restores more HP from a healer than from a tank.
public enum HealSource { Healer, Tank, Dps }

// One heal on one target: potency after the caster's and the target's healing modifiers, or the
// target's whole HP. DamageShare of the damage the target took in the last DamageWindow seconds
// comes on top (Microcosmos).
public readonly record struct HealResult(ulong Target, float Potency, HealSource Source, bool ToFull = false,
    float DamageShare = 0f, float DamageWindow = 0f);

// Healing potency: what raises or lowers it, and the regens the server ticks on its own.
public static class Healing
{
    // The server's tick for regens and damage over time.
    public const float TickSeconds = 3f;

    // Multiplies the heals its holder casts.
    internal static readonly Dictionary<ushort, float> Outgoing = new()
    {
        [1872] = 1.20f,   // Temperance
        [1892] = 1.20f,   // Neutral Sect
        [791]  = 1.20f,   // Dissipation
        [317]  = 1.10f,   // Fey Illumination
        [3898] = 1.20f,   // Philosophia
    };

    // Multiplies the heals its holder receives.
    internal static readonly Dictionary<ushort, float> Incoming = new()
    {
        [1912] = 1.10f,   // Asylum, on whoever stands in it
        [2621] = 1.10f,   // Autophysis (Physis II)
        [2622] = 1.20f,   // Krasis
        [2710] = 1.10f,   // Protraction
        [1191] = 1.15f,   // Rampart
        [87]   = 1.20f,   // Thrill of Battle
    };

    // Potency per tick, and whose stats it runs on.
    internal static readonly Dictionary<ushort, (float Potency, HealSource Source)> Regens = new()
    {
        [158]  = (250f, HealSource.Healer),   // Regen
        [150]  = (150f, HealSource.Healer),   // Medica II
        [3880] = (175f, HealSource.Healer),   // Medica III
        [1912] = (100f, HealSource.Healer),   // Asylum: its zone heals whoever holds its other half
        [315]  = (80f, HealSource.Healer),    // Whispering Dawn
        [3885] = (100f, HealSource.Healer),   // Seraphism
        [299]  = (100f, HealSource.Healer),   // Sacred Soil; UNVERIFIED that the regen rides the mitigation's id
        [835]  = (250f, HealSource.Healer),   // Aspected Benefic
        [836]  = (150f, HealSource.Healer),   // Aspected Helios
        [3894] = (175f, HealSource.Healer),   // Helios Conjunction
        [1879] = (100f, HealSource.Healer),   // Opposition
        [956]  = (100f, HealSource.Healer),   // Wheel of Fortune
        [2938] = (100f, HealSource.Healer),   // Kerakeia
        [2620] = (130f, HealSource.Healer),   // Physis II
        [2681] = (200f, HealSource.Tank),     // Equilibrium
        [1835] = (200f, HealSource.Tank),     // Aurora
        [2676] = (250f, HealSource.Tank),     // Knight's Benediction
    };

    public static HealSource SourceOf(Job job) => job switch
    {
        Job.WhiteMage or Job.Scholar or Job.Astrologian or Job.Sage => HealSource.Healer,
        Job.Paladin or Job.Warrior or Job.DarkKnight or Job.Gunbreaker => HealSource.Tank,
        _ => HealSource.Dps,
    };

    // The status changes what some heal restores: a regen, or a modifier on either end.
    public static bool Affects(ushort status) => Regens.ContainsKey(status) || Outgoing.ContainsKey(status) || Incoming.ContainsKey(status);

    // One server tick of every regen the party holds: one heal per member and source, at the
    // target's own modifiers. A regen keeps none of what its caster had up when it was cast.
    public static IReadOnlyList<HealResult> RegenTick(IWorld world)
    {
        var heals = new List<HealResult>();
        foreach (var member in world.Party)
        {
            if (!member.IsAlive) continue;
            var incoming = IncomingOf(member);
            foreach (var source in member.Statuses.Where(s => Regens.ContainsKey(s.Id)).GroupBy(s => Regens[s.Id].Source))
                heals.Add(new HealResult(member.Id, source.Sum(s => Regens[s.Id].Potency) * incoming, source.Key));
        }
        return heals;
    }

    internal static float OutgoingOf(IActor caster) => Product(caster, Outgoing);

    internal static float IncomingOf(IActor target) => Product(target, Incoming);

    private static float Product(IActor actor, Dictionary<ushort, float> table)
    {
        var scale = 1f;
        foreach (var id in actor.Statuses.Select(s => s.Id).Distinct())
            if (table.TryGetValue(id, out var factor)) scale *= factor;
        return scale;
    }
}
