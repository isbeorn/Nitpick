using NUnit.Framework;

namespace Nitpick.App.Tests;

public sealed class HindsightSettingsTests
{
    [TestCase(1.2, "second")]
    [TestCase(23.4, "23 seconds")]
    [TestCase(60, "60 seconds")]
    [TestCase(90, "90 seconds")]
    [TestCase(120, "2 minutes")]
    public void Describe_Length_CompletesTheSentence(double seconds, string expected)
    {
        Assert.That(HindsightSettings.Describe(TimeSpan.FromSeconds(seconds)), Is.EqualTo(expected));
    }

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
