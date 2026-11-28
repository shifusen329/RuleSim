namespace RuleSim.Actions.Tests;

public class AstrologianTests
{
    private const uint HoroscopeAction = 16557, HoroscopeAgain = 16558, Helios = 3600, AspectedHelios = 3601, HeliosConjunction = 37030;
    private const uint Lightspeed = 3606, Macrocosmos = 25874, Microcosmos = 25875;
    private const ushort Horoscope = 1890, HoroscopeHelios = 1891, LightspeedStatus = 841, MacrocosmosStatus = 2718;

    private static (Bench Bench, FakeActor Near, FakeActor Far) Party()
    {
        var b = new Bench(Job.Astrologian);
        var near = new FakeActor(0x10000002, Job.Warrior) { Position = new System.Numerics.Vector3(10f, 0f, 0f) };
        var far = new FakeActor(0x10000003, Job.Sage) { Position = new System.Numerics.Vector3(40f, 0f, 0f) };
        b.World.PartyList.AddRange([near, far]);
        return (b, near, far);
    }

    [Test]
    public void HoroscopeGoesOnThePartyAround()
    {
        var (b, near, far) = Party();
        b.Press(HoroscopeAction, Bench.PlayerId);
        Assert.That(b.Player.Has(Horoscope));
        Assert.That(near.Has(Horoscope));
        Assert.That(far.Has(Horoscope), Is.False);
    }

    [TestCase(Helios)]
    [TestCase(AspectedHelios)]
    [TestCase(HeliosConjunction)]
    public void AHeliosTurnsHoroscopeIntoHoroscopeHelios(uint helios)
    {
        var (b, near, _) = Party();
        b.Press(HoroscopeAction, Bench.PlayerId);
        b.Press(helios, Bench.PlayerId);
        foreach (var member in new[] { b.Player, near })
        {
            Assert.That(member.Has(Horoscope), Is.False);
            Assert.That(member.Has(HoroscopeHelios));
        }
    }

    [Test]
    public void AHeliosWithoutHoroscopeGrantsNoHoroscopeHelios()
    {
        var (b, near, _) = Party();
        b.Press(HeliosConjunction, Bench.PlayerId);
        Assert.That(b.Player.Has(HoroscopeHelios), Is.False);
        Assert.That(near.Has(HoroscopeHelios), Is.False);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void HoroscopeAgainEndsItOnEveryone(bool upgraded)
    {
        var (b, near, _) = Party();
        b.Press(HoroscopeAction, Bench.PlayerId);
        if (upgraded) b.Press(HeliosConjunction, Bench.PlayerId);
        b.Press(HoroscopeAgain, Bench.PlayerId);
        foreach (var member in new[] { b.Player, near })
        {
            Assert.That(member.Has(Horoscope), Is.False);
            Assert.That(member.Has(HoroscopeHelios), Is.False);
        }
    }

    [Test]
    public void MicrocosmosEndsMacrocosmosOnEveryone()
    {
        var (b, near, _) = Party();
        b.Press(Macrocosmos, Bench.PlayerId);
        Assert.That(near.Has(MacrocosmosStatus));
        b.Press(Microcosmos, Bench.PlayerId);
        Assert.That(b.Player.Has(MacrocosmosStatus), Is.False);
        Assert.That(near.Has(MacrocosmosStatus), Is.False);
    }

    [Test]
    public void LightspeedCarriesItsCastTimeCutAsTheServerDoes()
    {
        var b = new Bench(Job.Astrologian);
        b.Press(Lightspeed, Bench.PlayerId);
        Assert.That(b.Player.StatusList.Single(s => s.Id == LightspeedStatus).Param, Is.EqualTo(65511));
    }
}
