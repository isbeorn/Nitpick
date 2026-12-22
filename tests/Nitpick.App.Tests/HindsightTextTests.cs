using NUnit.Framework;

namespace Nitpick.App.Tests;

[SetUICulture("en")]
public sealed class HindsightTextTests
{
    [TestCase(1.2, "Save the last second")]
    [TestCase(23.4, "Save the last 23 seconds")]
    [TestCase(60, "Save the last 60 seconds")]
    [TestCase(90, "Save the last 90 seconds")]
    [TestCase(120, "Save the last 2 minutes")]
    public void Save_Length_PicksTheRightUnit(double seconds, string expected) =>
        Assert.That(HindsightText.Save(TimeSpan.FromSeconds(seconds)), Is.EqualTo(expected));

    [Test]
    public void Started_Hotkey_IsPartOfTheSentence() => Assert.That(
        HindsightText.Started(Hotkey.Parse("Alt+F10"), TimeSpan.FromSeconds(60)),
        Is.EqualTo("Hindsight is on. Alt+F10 saves the last 60 seconds."));
}
