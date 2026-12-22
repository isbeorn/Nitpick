using System.Globalization;
using Nitpick.Recording;
using Nitpick.Recording.Clips;

namespace Nitpick.Editor.Clips;

/// <summary>A preset while it is being edited. The size limit is kept as typed, so it can be wrong for a moment.</summary>
internal sealed class PresetDraft
{
    internal const double MinimumMegabytes = 1;
    internal const double MaximumMegabytes = 100_000;

    public string Name { get; set; } = "";

    /// <inheritdoc cref="ExportPreset.Codec"/>
    public VideoCodec? Codec { get; set; }

    public bool HasLimit { get; set; }

    public string Megabytes { get; set; } = "20";

    public ExportQuality Quality { get; set; } = ExportQuality.Good;

    public int? MaxShortSide { get; set; }

    public int MaxFramesPerSecond { get; set; } = 60;

    public bool KeepHdr { get; set; }

    internal static PresetDraft From(ExportPreset preset) => new()
    {
        Name = PresetNames.Show(preset.Name),
        Codec = preset.Codec,
        HasLimit = preset.MaxMegabytes is not null,
        Megabytes = preset.MaxMegabytes?.ToString(CultureInfo.CurrentCulture) ?? "20",
        Quality = preset.Quality,
        MaxShortSide = preset.MaxShortSide,
        MaxFramesPerSecond = preset.MaxFramesPerSecond,
        KeepHdr = preset.KeepHdr,
    };

    internal PresetDraft Copy() => (PresetDraft)MemberwiseClone();

    /// <summary>Reads the typed size limit, with the decimal separator of the user or a point.</summary>
    internal bool TryGetMegabytes(out double megabytes) =>
        (double.TryParse(Megabytes, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.CurrentCulture, out megabytes)
            || double.TryParse(Megabytes, NumberStyles.Float, CultureInfo.InvariantCulture, out megabytes))
        && megabytes is >= MinimumMegabytes and <= MaximumMegabytes;

    /// <summary>Whether the codec can store HDR.</summary>
    internal bool AllowsHdr => Codec != VideoCodec.H264;

    /// <summary>Only call after validation. HDR is dropped if the codec cannot store it.</summary>
    internal ExportPreset ToPreset() => new()
    {
        Name = PresetNames.Store(Name.Trim()),
        Codec = Codec,
        MaxMegabytes = HasLimit && TryGetMegabytes(out double megabytes) ? megabytes : null,
        Quality = Quality,
        MaxShortSide = MaxShortSide,
        MaxFramesPerSecond = MaxFramesPerSecond,
        KeepHdr = KeepHdr && AllowsHdr,
    };
}
