using System.Runtime.InteropServices;
using NUnit.Framework;

namespace Nitpick.App.Tests;

[Apartment(ApartmentState.STA)]
public sealed class HelperProtocolTests
{
    [Test]
    public void Register_Hotkey_IsPublishedUntilItIsReleased()
    {
        Hotkey hotkey = Hotkey.Parse("Ctrl+Alt+Shift+F23");
        nint name = HelperProtocol.PropertyOf((uint)hotkey.Modifiers, (uint)hotkey.Key);
        using var window = new HotkeyWindow();

        Assert.That(window.Register(new() { [hotkey] = CaptureCommand.Record }), Is.Empty);
        Assert.That(GetProp(window.Handle, name), Is.EqualTo((nint)1));

        window.Register([]);
        Assert.That(GetProp(window.Handle, name), Is.EqualTo((nint)0));
    }

    [TestCase("Shift+A", false)]
    [TestCase("Enter", false)]
    [TestCase("D5", false)]
    [TestCase("PrintScreen", true)]
    [TestCase("Shift+F5", true)]
    [TestCase("Ctrl+A", true)]
    public void IsShortcut_TypedKeys_AreNotReported(string keys, bool expected)
    {
        Hotkey hotkey = Hotkey.Parse(keys);

        Assert.That(HelperProtocol.IsShortcut((uint)hotkey.Modifiers, (uint)hotkey.Key), Is.EqualTo(expected));
    }

    [DllImport("user32.dll", EntryPoint = "GetPropW")]
    private static extern nint GetProp(nint window, nint name);
}
