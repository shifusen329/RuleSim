namespace RuleSim.Actions.Tests;

public class HealingTests
{
    private static (Bench Bench, FakeActor Near, FakeActor Far) Party(Job job)
    {
        var b = new Bench(job);
        var near = new FakeActor(0x10000002, Job.Warrior) { Position = new System.Numerics.Vector3(8f, 0f, 0f) };
        var far = new FakeActor(0x10000003, Job.Sage) { Position = new System.Numerics.Vector3(40f, 0f, 0f) };
        b.World.PartyList.AddRange([near, far]);
        return (b, near, far);
    }

    private static float PotencyOn(ActionResult result, FakeActor target) => result.Heals.Where(h => h.Target == target.Id).Sum(h => h.Potency);

    [Test]
    public void ASingleTargetHealLandsOnItsTargetAlone()
    {
        var (b, near, _) = Party(Job.WhiteMage);
        var result = b.Press(135, near.Id);
        Assert.That(result.Heals.Single(), Is.EqualTo(new HealResult(near.Id, 800f, HealSource.Healer)));
        Assert.That(result.Targets, Does.Contain(near.Id));
    }

    [Test]
    public void AHealAimedAtAnEnemyLandsOnTheCaster()
    {
        var (b, _, _) = Party(Job.WhiteMage);
        Assert.That(b.Press(135).Heals.Single().Target, Is.EqualTo(Bench.PlayerId));
    }

    [Test]
    public void APartyHealReachesThoseInRange()
    {
        var (b, near, far) = Party(Job.WhiteMage);
        var result = b.Press(124, Bench.PlayerId);
        Assert.That(PotencyOn(result, b.Player), Is.EqualTo(400f));
        Assert.That(PotencyOn(result, near), Is.EqualTo(400f));
        Assert.That(PotencyOn(result, far), Is.Zero);
    }

    [Test]
    public void CureThreeIsAroundItsTarget()
    {
        var (b, _, far) = Party(Job.WhiteMage);
        var beside = new FakeActor(0x10000004, Job.Bard) { Position = new System.Numerics.Vector3(45f, 0f, 0f) };
        b.World.PartyList.Add(beside);
        var result = b.Press(131, far.Id);
        Assert.That(PotencyOn(result, far), Is.EqualTo(600f));
        Assert.That(PotencyOn(result, beside), Is.EqualTo(600f));
        Assert.That(PotencyOn(result, b.Player), Is.Zero);
    }

    [Test]
    public void BenedictionRestoresEverything()
    {
        var (b, near, _) = Party(Job.WhiteMage);
        Assert.That(b.Press(140, near.Id).Heals.Single(), Is.EqualTo(new HealResult(near.Id, 0f, HealSource.Healer, ToFull: true)));
    }

    [Test]
    public void TheCastersAndTheTargetsModifiersMultiply()
    {
        var (b, near, _) = Party(Job.WhiteMage);
        b.Player.StatusList.Add(new StatusView(1872, 0, 20f));   // Temperance
        near.StatusList.Add(new StatusView(1191, 0, 20f));       // Rampart
        Assert.That(PotencyOn(b.Press(135, near.Id), near), Is.EqualTo(800f * 1.2f * 1.15f).Within(0.01f));
    }

    [TestCase(1f, 400f)]
    [TestCase(0.65f, 750f)]
    [TestCase(0.3f, 1100f)]
    [TestCase(0.1f, 1100f)]
    public void EssentialDignityGrowsWithWhatsMissing(float hp, float potency)
    {
        var (b, near, _) = Party(Job.Astrologian);
        near.HpFraction = hp;
        Assert.That(PotencyOn(b.Press(3614, near.Id), near), Is.EqualTo(potency).Within(0.01f));
    }

    [Test]
    public void ZoeBoostsTheHealAsWellAsTheBarrier()
    {
        var (b, near, _) = Party(Job.Sage);
        b.Press(24300, Bench.PlayerId);
        var result = b.Press(24291, near.Id);
        Assert.That(PotencyOn(result, near), Is.EqualTo(450f));
        Assert.That(result.Statuses.Single(s => s.Status == 2607).ShieldScale, Is.EqualTo(1.5f));
        Assert.That(b.Player.Has(2611), Is.False);
    }

    [Test]
    public void ATanksHealRunsOnATanksStats()
    {
        var b = new Bench(Job.Warrior);
        var result = b.Press(3552, Bench.PlayerId);
        Assert.That(result.Heals.Single(), Is.EqualTo(new HealResult(Bench.PlayerId, 1200f, HealSource.Tank)));
        Assert.That(b.Player.Has(2681), "and leaves its regen");
    }

    [TestCase(false, 200f)]
    [TestCase(true, 400f)]
    public void HoroscopeAgainHealsItsHolders(bool upgraded, float potency)
    {
        var (b, near, far) = Party(Job.Astrologian);
        b.Press(16557, Bench.PlayerId);
        if (upgraded) b.Press(37030, Bench.PlayerId);
        var result = b.Press(16558, Bench.PlayerId);
        Assert.That(PotencyOn(result, near), Is.EqualTo(potency));
        Assert.That(PotencyOn(result, far), Is.Zero);
    }

    [Test]
    public void MicrocosmosReturnsHalfTheDamageTakenUnderMacrocosmos()
    {
        var (b, near, _) = Party(Job.Astrologian);
        b.Press(25874, Bench.PlayerId);
        var i = near.StatusList.FindIndex(s => s.Id == 2718);
        near.StatusList[i] = near.StatusList[i] with { Remaining = 9f };
        var heal = b.Press(25875, Bench.PlayerId).Heals.Single(h => h.Target == near.Id);
        Assert.That(heal.Potency, Is.EqualTo(200f));
        Assert.That(heal.DamageShare, Is.EqualTo(0.5f));
        Assert.That(heal.DamageWindow, Is.EqualTo(6f));
    }

    [Test]
    public void ARegenTicksOnWhoeverHoldsItAtTheirOwnModifiers()
    {
        var (b, near, _) = Party(Job.WhiteMage);
        b.Press(137, near.Id);
        b.Press(133, Bench.PlayerId);
        near.StatusList.Add(new StatusView(2622, 0, 10f));   // Krasis
        var ticks = Healing.RegenTick(b.World);
        Assert.That(ticks.Single(t => t.Target == near.Id), Is.EqualTo(new HealResult(near.Id, (250f + 150f) * 1.2f, HealSource.Healer)));
        Assert.That(ticks.Single(t => t.Target == Bench.PlayerId).Potency, Is.EqualTo(150f));
    }

    [Test]
    public void ATanksRegenTicksOnATanksStats()
    {
        var b = new Bench(Job.Warrior);
        b.Press(3552, Bench.PlayerId);
        Assert.That(Healing.RegenTick(b.World).Single(), Is.EqualTo(new HealResult(Bench.PlayerId, 200f, HealSource.Tank)));
    }

    [Test]
    public void TheDeadAreNotHealed()
    {
        var (b, near, _) = Party(Job.WhiteMage);
        near.IsAlive = false;
        Assert.That(b.Press(135, near.Id).Heals, Is.Empty);
        near.StatusList.Add(new StatusView(158, 0, 18f));
        Assert.That(Healing.RegenTick(b.World), Is.Empty);
    }
}
