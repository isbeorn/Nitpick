using System.Diagnostics;
using Microsoft.Win32;

namespace Nitpick.App;

/// <summary>
/// Finds out whether the software of a graphics card keeps the last moments of games itself. Neither vendor documents
/// how to ask, so this reads what their programs store.
/// </summary>
internal static class OtherReplay
{
    internal const string Nvidia = "NVIDIA Instant Replay";
    internal const string Amd = "AMD Instant Replay";

    private const string NvidiaKey = @"Software\NVIDIA Corporation\Global\ShadowPlay\NVSPCAPS";
    private const string AmdKey = @"Software\AMD\DVR";

    /// <summary>
    /// The state of Instant Replay. Values with readable names, such as IsShadowPlayEnabled, are only preferences.
    /// </summary>
    private const string NvidiaState = "{1B1D3DAA-601D-49E5-8508-81736CA28C6D}";

    private const string AmdState = "InstantReplayEnabled";

    /// <summary>The NVIDIA app, its helper, and GeForce Experience. One of them runs while the overlay is on.</summary>
    private static readonly string[] NvidiaProcesses = ["nvsphelper64", "NVIDIA Overlay", "NVIDIA Share"];

    private static readonly string[] AmdProcesses = ["AMDRSServ"];

    /// <summary>Returns the name of the replay function that is on, or null.</summary>
    internal static string? Find() => Find(Registry.CurrentUser, Registry.LocalMachine, IsRunning);

    /// <param name="isRunning">Tells whether a process with this name runs.</param>
    internal static string? Find(RegistryKey user, RegistryKey machine, Func<string, bool> isRunning)
    {
        // The state can outlive the software, for example after it was uninstalled.
        if (IsOn(Read(user, NvidiaKey, NvidiaState)) && NvidiaProcesses.Any(isRunning))
            return Nvidia;

        // The machine only has the defaults for users who never changed the setting.
        return IsOn(Read(user, AmdKey, AmdState) ?? Read(machine, AmdKey, AmdState)) && AmdProcesses.Any(isRunning) ? Amd : null;
    }

    private static object? Read(RegistryKey root, string path, string name)
    {
        using RegistryKey? key = root.OpenSubKey(path);
        return key?.GetValue(name);
    }

    /// <summary>NVIDIA stores numbers as bytes.</summary>
    private static bool IsOn(object? value) => value switch
    {
        int number => number != 0,
        byte[] bytes => bytes.AsSpan().ContainsAnyExcept((byte)0),
        _ => false,
    };

    private static bool IsRunning(string name)
    {
        Process[] processes = Process.GetProcessesByName(name);
        foreach (Process process in processes)
            process.Dispose();
        return processes.Length > 0;
    }
}
