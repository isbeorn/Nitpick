using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Nitpick.Recording;
using Nitpick.Recording.Clips;

namespace Nitpick.App;

/// <summary>Reads and creates <c>settings.json</c>.</summary>
internal static class SettingsFile
{
    private static readonly JsonStringEnumConverter EnumNames = new(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new SdrFormatConverter(EnumNames), EnumNames },
    };

    /// <summary>Built-in presets that the first version with a clip editor stored in every settings file.</summary>
    private static readonly ExportPreset[] FirstPresets =
    [
        new() { Name = "Discord, 20 MB", Codec = VideoCodec.H264, MaxMegabytes = 20, MaxShortSide = 1080 },
        new() { Name = "Discord, 20 MB, sharper (AV1)", Codec = VideoCodec.Av1, MaxMegabytes = 20, MaxShortSide = 1440 },
        new() { Name = "Discord Nitro Basic, 50 MB", Codec = VideoCodec.H264, MaxMegabytes = 50, MaxShortSide = 1440 },
        new() { Name = "High quality", Codec = VideoCodec.H264, Quality = ExportQuality.Best },
        new() { Name = "HDR", Codec = VideoCodec.Hevc, Quality = ExportQuality.Best, KeepHdr = true },
    ];

    /// <exception cref="JsonException">The file is not valid, for example because of a misspelled setting.</exception>
    internal static AppSettings Parse(string text)
    {
        AppSettings settings = JsonSerializer.Deserialize<AppSettings>(text, Options) ?? throw new JsonException(Strings.FileIsEmpty);

        // Stored presets the user never changed would hide the current built-in ones.
        return settings.Recording.Presets?.SequenceEqual(FirstPresets) == true
            ? settings with { Recording = settings.Recording with { Presets = null } }
            : settings;
    }

    /// <inheritdoc cref="Parse"/>
    internal static AppSettings Load(string path) => Parse(File.ReadAllText(path));

    internal static void Save(string path, AppSettings settings) =>
        File.WriteAllText(path, JsonSerializer.Serialize(settings, Options));
}
