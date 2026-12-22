using NUnit.Framework;

namespace Nitpick.App.Tests;

public sealed class HindsightSwitchTests
{
    private const int Game = 1;
    private const int OtherGame = 2;

    private readonly HashSet<int> _running = [];

    [SetUp]
    public void StartGame() => _running.Add(Game);

    [TearDown]
    public void CloseGames() => _running.Clear();

    [TestCase(true)]
    [TestCase(false)]
    public void Update_GameCloses_ReturnsToTheSetting(bool automatic)
    {
        var hindsight = new HindsightSwitch { Automatic = automatic };
        hindsight.Toggle();

        Assert.That(hindsight.IsOn, Is.EqualTo(!automatic));
        Assert.That(Update(hindsight, active: Game), Is.False);
        Assert.That(Update(hindsight, active: null), Is.False, "The game still runs in the background");

        _running.Clear();

        Assert.That(Update(hindsight, active: null));
        Assert.That(hindsight.IsOn, Is.EqualTo(automatic));
    }

    [Test]
    public void Update_NoGameYet_WaitsForOne()
    {
        var hindsight = new HindsightSwitch();
        hindsight.Toggle();

        Assert.That(Update(hindsight, active: null), Is.False);
        Assert.That(hindsight.IsOn);
    }

    [Test]
    public void Update_ClosedGameCanStillBeSaved_StaysOn()
    {
        var hindsight = new HindsightSwitch();
        hindsight.Toggle();
        Update(hindsight, active: Game);
        _running.Clear();

        Assert.That(Update(hindsight, active: null, hasContent: true), Is.False);
        Assert.That(Update(hindsight, active: null, hasContent: false));
        Assert.That(hindsight.IsOn, Is.False);
    }

    [Test]
    public void Update_GameStartsAgain_StaysOnForIt()
    {
        var hindsight = new HindsightSwitch();
        hindsight.Toggle();
        Update(hindsight, active: Game);
        _running.Clear();
        _running.Add(OtherGame);

        Assert.That(Update(hindsight, active: OtherGame, hasContent: true), Is.False);
        Assert.That(Update(hindsight, active: null, hasContent: false), Is.False);
        Assert.That(hindsight.IsOn);
    }

    [Test]
    public void Toggle_Twice_IsNoExceptionAnyMore()
    {
        var hindsight = new HindsightSwitch();
        hindsight.Toggle();
        hindsight.Toggle();

        Assert.That(hindsight.IsOn, Is.False);
        Assert.That(hindsight.NeedsGames, Is.False);
    }

    [Test]
    public void Automatic_Changed_EndsTheException()
    {
        var hindsight = new HindsightSwitch();
        hindsight.Toggle();

        hindsight.Automatic = true;

        Assert.That(hindsight.IsOn);
    }

    private bool Update(HindsightSwitch hindsight, int? active, bool hasContent = false) =>
        hindsight.Update(active, hasContent, _running.Contains);
}
