using Microsoft.Win32;
using NUnit.Framework;

namespace Nitpick.App.Tests;

public sealed class OtherReplayTests
{
    private const string TestKey = @"Software\NitpickTests\OtherReplay";
    private const string NvidiaKey = @"Software\NVIDIA Corporation\Global\ShadowPlay\NVSPCAPS";
    private const string NvidiaState = "{1B1D3DAA-601D-49E5-8508-81736CA28C6D}";
    private const string AmdKey = @"Software\AMD\DVR";
    private const string AmdState = "InstantReplayEnabled";

    private RegistryKey _user = null!;
    private RegistryKey _machine = null!;

    [SetUp]
    public void CreateKeys()
    {
        _user = Registry.CurrentUser.CreateSubKey(TestKey + @"\User");
        _machine = Registry.CurrentUser.CreateSubKey(TestKey + @"\Machine");
    }

    [TearDown]
    public void DeleteKeys()
    {
        _user.Dispose();
        _machine.Dispose();
        Registry.CurrentUser.DeleteSubKeyTree(@"Software\NitpickTests");
    }

    [Test]
    public void Find_NothingInstalled_ReturnsNull()
    {
        Assert.That(OtherReplay.Find(_user, _machine, _ => true), Is.Null);
    }

    [TestCase(1, "NVIDIA Overlay", OtherReplay.Nvidia)]
    [TestCase(1, "NVIDIA Share", OtherReplay.Nvidia)]
    [TestCase(1, "AMDRSServ", null)]
    [TestCase(0, "NVIDIA Overlay", null)]
    public void Find_NvidiaState_CountsWhileItsOverlayRuns(byte state, string running, string? expected)
    {
        Write(_user, NvidiaKey, NvidiaState, new byte[] { state, 0, 0, 0 });

        Assert.That(OtherReplay.Find(_user, _machine, name => name == running), Is.EqualTo(expected));
    }

    [Test]
    public void Find_NvidiaOverlayWithoutReplay_ReturnsNull()
    {
        Write(_user, NvidiaKey, "IsShadowPlayEnabled", new byte[] { 1, 0, 0, 0 });

        Assert.That(OtherReplay.Find(_user, _machine, _ => true), Is.Null);
    }

    [TestCase(null, 0, null)]
    [TestCase(null, 1, OtherReplay.Amd)]
    [TestCase(1, 0, OtherReplay.Amd)]
    [TestCase(0, 1, null)]
    public void Find_AmdSetting_PrefersTheUsersValue(int? user, int machine, string? expected)
    {
        if (user is { } value)
            Write(_user, AmdKey, AmdState, value);
        Write(_machine, AmdKey, AmdState, machine);

        Assert.That(OtherReplay.Find(_user, _machine, name => name == "AMDRSServ"), Is.EqualTo(expected));
        Assert.That(OtherReplay.Find(_user, _machine, _ => false), Is.Null);
    }

    private static void Write(RegistryKey root, string path, string name, object value)
    {
        using RegistryKey key = root.CreateSubKey(path);
        key.SetValue(name, value);
    }
}
