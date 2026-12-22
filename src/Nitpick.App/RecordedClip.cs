using System.Globalization;
using System.Text.Json.Serialization;
using Nitpick.Imaging;

namespace Nitpick.App;

/// <summary>An original recording that waits to be exported.</summary>
internal sealed record RecordedClip
{
    /// <summary>The temporary MP4 file.</summary>
    public string File { get; init; } = "";

    /// <summary>Name of the recorded game, or null.</summary>
    public string? Game { get; init; }

    /// <summary>When the recording started.</summary>
    public DateTime Time { get; init; }

    /// <summary>Null if the app ended before the recording was complete.</summary>
    public TimeSpan? Length { get; init; }

    /// <summary>Brightness of SDR white on the recorded monitor.</summary>
    public float SdrWhiteNits { get; init; }

    /// <summary>How HDR is tone mapped at first.</summary>
    public ToneCurve Curve { get; init; }

    /// <summary>Whether the user has a copy, so the original can go.</summary>
    public bool IsExported { get; init; }

    /// <summary>What was recorded.</summary>
    [JsonIgnore]
    public string Name => Game ?? Strings.Desktop;

    /// <summary>When it was recorded, without the date if that was today, and its length.</summary>
    [JsonIgnore]
    public string Detail => Time.ToString(Time.Date == DateTime.Today ? "T" : "G", CultureInfo.CurrentCulture)
        + (Length is { } length ? $" ({RecordingBar.Format(length)})" : "");
}
