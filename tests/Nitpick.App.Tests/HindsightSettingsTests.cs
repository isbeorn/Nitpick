using NUnit.Framework;

namespace Nitpick.App.Tests;

public sealed class HindsightSettingsTests
{
    [Test]
    public void Parse_SettingsOfTheFirstHindsight_StayAutomatic()
    {
        AppSettings settings = SettingsFile.Parse("""{ "hindsight": { "isOn": true, "seconds": 30, "messages": true } }""");

        Assert.That(settings.Hindsight, Is.EqualTo(new HindsightSettings { Automatic = true, Seconds = 30 }));
    }

    [Test]
    public void Identify_GameWithoutHindsight_IsStillAGame()
    {
        const string executable = @"C:\Games\test.exe";

        GameIdentity? game = new GameLibrary().Identify(executable, [new GameOverride(executable, "Test", Hindsight: false)]);

        Assert.That(game, Is.EqualTo(new GameIdentity("Test", Hindsight: false)));
    }
}
