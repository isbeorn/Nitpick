using Microsoft.Win32;

namespace Nitpick.App;

/// <summary>Whether Windows starts Nitpick at sign-in.</summary>
internal static class Autostart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunName = "Nitpick";

    internal static bool IsOn
    {
        get
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(RunName) is not null;
        }

        set
        {
            using RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value)
                key.SetValue(RunName, $"\"{Environment.ProcessPath}\"");
            else
                key.DeleteValue(RunName, throwOnMissingValue: false);
        }
    }
}
