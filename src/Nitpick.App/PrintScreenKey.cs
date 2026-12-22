using Microsoft.Win32;

namespace Nitpick.App;

/// <summary>
/// Controls whether Windows 11 sends PrtScn to Snipping Tool. While it does, registering the key as a hotkey
/// succeeds but the hotkey never fires.
/// </summary>
internal static class PrintScreenKey
{
    private const string KeyPath = @"Control Panel\Keyboard";
    private const string ValueName = "PrintScreenKeyForSnippingEnabled";

    /// <summary>Whether Snipping Tool gets the key. A missing value means yes.</summary>
    internal static bool OpensSnippingTool
    {
        get
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(KeyPath);
            return key?.GetValue(ValueName) is not 0;
        }

        set
        {
            using RegistryKey key = Registry.CurrentUser.CreateSubKey(KeyPath);
            key.SetValue(ValueName, value ? 1 : 0, RegistryValueKind.DWord);
        }
    }
}
