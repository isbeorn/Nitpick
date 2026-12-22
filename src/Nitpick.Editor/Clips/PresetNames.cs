namespace Nitpick.Editor.Clips;

/// <summary>
/// Names of the presets that Nitpick comes with. Settings keep the English ones, so a preset stays the same one in every
/// language. Names the user chose are shown as they are.
/// </summary>
internal static class PresetNames
{
    private static readonly (string Stored, string Shown)[] Names =
    [
        ("High quality", Strings.PresetHighQuality),
        ("Older devices, 20 MB (H.264)", Strings.PresetOlderDevices),
    ];

    internal static string Show(string stored) => Array.Find(Names, name => name.Stored == stored).Shown ?? stored;

    internal static string Store(string shown) => Array.Find(Names, name => name.Shown == shown).Stored ?? shown;
}
