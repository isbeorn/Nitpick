using System.Windows.Forms;
using NUnit.Framework;

namespace Nitpick.App.Tests;

public sealed class HotkeyTests
{
    [TestCase("PrintScreen", HotkeyModifiers.None, Keys.PrintScreen)]
    [TestCase("ctrl + shift + prtscn", HotkeyModifiers.Control | HotkeyModifiers.Shift, Keys.PrintScreen)]
    [TestCase("Win+4", HotkeyModifiers.Windows, Keys.D4)]
    [TestCase("Alt+F9", HotkeyModifiers.Alt, Keys.F9)]
    public void Parse_ValidText_ReturnsCombination(string text, object modifiers, Keys key)
    {
        Assert.That(Hotkey.Parse(text), Is.EqualTo(new Hotkey((HotkeyModifiers)modifiers, key)));
    }

    [TestCase("Ctrl")]
    [TestCase("Ctrl+")]
    [TestCase("A+B")]
    [TestCase("44")]
    [TestCase("Bogus")]
    public void Parse_InvalidText_Throws(string text)
    {
        Assert.That(() => Hotkey.Parse(text), Throws.TypeOf<FormatException>());
    }

    [Test]
    public void ToString_EveryKey_CanBeParsedAgain()
    {
        const HotkeyModifiers all = HotkeyModifiers.Control | HotkeyModifiers.Alt | HotkeyModifiers.Shift | HotkeyModifiers.Windows;
        foreach (Keys key in Enum.GetValues<Keys>().Where(k => k is > Keys.None and < Keys.KeyCode).Distinct())
        {
            var hotkey = new Hotkey(all, key);
            Assert.That(Hotkey.Parse(hotkey.ToString()), Is.EqualTo(hotkey), hotkey.ToString());
        }
    }

    [TestCase("A", true)]
    [TestCase("Shift+Enter", true)]
    [TestCase("Ctrl+A", false)]
    [TestCase("F9", false)]
    [TestCase("PrintScreen", false)]
    public void BlocksTyping_KeyWithoutShortcutModifier_IsRecognized(string text, bool expected)
    {
        Assert.That(Hotkey.Parse(text).BlocksTyping, Is.EqualTo(expected));
    }

    [Test]
    public void Build_PlainCaptureKey_AlsoWorksWithMovementKeysHeld()
    {
        Dictionary<Hotkey, CaptureCommand> map = HotkeyMap.Build(new AppSettings());

        Assert.That(map[Hotkey.Parse("PrintScreen")], Is.EqualTo(CaptureCommand.Automatic));
        Assert.That(map[Hotkey.Parse("Shift+PrintScreen")], Is.EqualTo(CaptureCommand.Automatic));
        Assert.That(map[Hotkey.Parse("Ctrl+PrintScreen")], Is.EqualTo(CaptureCommand.Automatic));
        Assert.That(map[Hotkey.Parse("Ctrl+Shift+PrintScreen")], Is.EqualTo(CaptureCommand.Alternate));
    }

    [Test]
    public void Build_UserAssignedMovementCombination_IsKept()
    {
        Dictionary<Hotkey, CaptureCommand> map = HotkeyMap.Build(new AppSettings { Hotkeys = new HotkeySettings { RepeatRegion = "Shift+PrintScreen" } });

        Assert.That(map[Hotkey.Parse("Shift+PrintScreen")], Is.EqualTo(CaptureCommand.RepeatRegion));
    }

    [Test]
    public void Build_SameCombinationTwice_Throws()
    {
        Assert.That(() => HotkeyMap.Build(new AppSettings { Hotkeys = new HotkeySettings { RepeatRegion = "PrtScn" } }), Throws.TypeOf<FormatException>());
    }

    [TestCase(CaptureCommand.Automatic, false, true, CaptureTarget.DrawnRegion)]
    [TestCase(CaptureCommand.Automatic, true, true, CaptureTarget.GameMonitor)]
    [TestCase(CaptureCommand.Automatic, true, false, CaptureTarget.DrawnRegion)]
    [TestCase(CaptureCommand.Alternate, false, true, CaptureTarget.CursorMonitor)]
    [TestCase(CaptureCommand.Alternate, true, true, CaptureTarget.DrawnRegion)]
    [TestCase(CaptureCommand.Alternate, true, false, CaptureTarget.GameMonitor)]
    public void Choose_CaptureKeys_SwapInFullscreenGamesIfWanted(object command, bool fullscreenGame, bool fullScreenInGames, object expected)
    {
        CaptureTarget target = CapturePlan.Choose((CaptureCommand)command, fullscreenGame, fullScreenInGames, hasLastRegion: false);

        Assert.That(target, Is.EqualTo((CaptureTarget)expected));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Build_HindsightKey_IsOnlyTakenWhileHindsightIsOn(bool isOn)
    {
        Dictionary<Hotkey, CaptureCommand> map = HotkeyMap.Build(new AppSettings { Hindsight = new HindsightSettings { IsOn = isOn } });

        Assert.That(map.ContainsValue(CaptureCommand.SaveHindsight), Is.EqualTo(isOn));
    }

    [Test]
    public void Build_WithoutHindsight_LeavesItsKeyToOthers()
    {
        var settings = new AppSettings { Hindsight = new HindsightSettings { IsOn = true } };

        Assert.That(HotkeyMap.Build(settings, withoutHindsight: true).ContainsValue(CaptureCommand.SaveHindsight), Is.False);
    }
}
