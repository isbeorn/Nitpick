using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nitpick.App;

/// <summary>Reads and creates <c>settings.json</c>.</summary>
internal static class SettingsFile
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    /// <exception cref="JsonException">The file is not valid, for example because of a misspelled setting.</exception>
    internal static AppSettings Parse(string text) =>
        JsonSerializer.Deserialize<AppSettings>(text, Options) ?? throw new JsonException("The file is empty.");

    /// <inheritdoc cref="Parse"/>
    internal static AppSettings Load(string path) => Parse(File.ReadAllText(path));

    internal static void Save(string path, AppSettings settings) =>
        File.WriteAllText(path, JsonSerializer.Serialize(settings, Options));
}
