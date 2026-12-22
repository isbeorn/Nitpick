using System.Globalization;
using System.Text.Json;

namespace Nitpick.App;

/// <summary>The language of all texts.</summary>
internal static class UiLanguage
{
    /// <summary>The languages Nitpick has texts for, as they are stored in the settings.</summary>
    internal static IReadOnlyList<string> All { get; } = ["en", "de", "ko"];

    /// <summary>The language chosen in the settings at the start of the app. Empty means that of Windows.</summary>
    internal static string Current { get; private set; } = "";

    /// <summary>Takes the language from the settings. Has to run before anything reads a text.</summary>
    internal static void Apply()
    {
        try
        {
            string language = SettingsFile.Load(AppPaths.Settings).Language;
            if (!All.Contains(language))
                return;

            Current = language;
            CultureInfo.CurrentUICulture = CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.GetCultureInfo(language);
        }
        catch (Exception exception) when (exception is IOException or JsonException or FormatException)
        {
            // The first start has no file yet. SettingsService reports a damaged one.
        }
    }
}
