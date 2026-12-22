using System.Text.Json.Serialization;

namespace Nitpick.App;

/// <summary>Keeping the last moments of fullscreen games in memory, so they can be saved afterwards.</summary>
internal sealed record HindsightSettings
{
    /// <summary>Turns Hindsight on whenever a fullscreen game runs. Otherwise the tray menu does, for one game.</summary>
    /// <remarks>Stored under its first name, so existing settings files stay valid.</remarks>
    [JsonPropertyName("isOn")]
    public bool Automatic { get; init; }

    /// <summary>How much is kept. 60 seconds need about 600 MB of memory at 4K.</summary>
    public int Seconds { get; init; } = 60;

    /// <summary>Tells in a corner of the game that Hindsight started or saved something.</summary>
    public bool Messages { get; init; } = true;

    [JsonIgnore]
    public TimeSpan Length => TimeSpan.FromSeconds(Seconds);

    /// <summary>Names a length, for example "60 seconds" or "2 minutes".</summary>
    internal static string Describe(TimeSpan length)
    {
        int seconds = Math.Max(1, (int)Math.Round(length.TotalSeconds));
        return seconds switch
        {
            1 => "second",
            > 60 when seconds % 60 == 0 => $"{seconds / 60} minutes",
            _ => $"{seconds} seconds",
        };
    }
}
