namespace Nitpick.App;

/// <summary>Sentences that name how much Hindsight keeps or saved.</summary>
internal static class HindsightText
{
    /// <summary>The menu command that saves a length.</summary>
    internal static string Save(TimeSpan length) =>
        Choose(length, Strings.SaveLastSecond, Strings.FormatSaveLastSeconds, Strings.FormatSaveLastMinutes);

    /// <summary>The message after a length was saved.</summary>
    internal static string Saved(TimeSpan length) =>
        Choose(length, Strings.SavedLastSecond, Strings.FormatSavedLastSeconds, Strings.FormatSavedLastMinutes);

    /// <summary>The message when Hindsight starts.</summary>
    /// <param name="key">Saves the kept length.</param>
    internal static string Started(Hotkey key, TimeSpan length) => Choose(
        length,
        Strings.HindsightIsOn,
        seconds => Strings.FormatHindsightIsOnSeconds(key.DisplayText, seconds),
        minutes => Strings.FormatHindsightIsOnMinutes(key.DisplayText, minutes));

    private static string Choose(TimeSpan length, string oneSecond, Func<object?, string> seconds, Func<object?, string> minutes)
    {
        int total = Math.Max(1, (int)Math.Round(length.TotalSeconds));
        return total switch
        {
            1 => oneSecond,
            > 60 when total % 60 == 0 => minutes(total / 60),
            _ => seconds(total),
        };
    }
}
