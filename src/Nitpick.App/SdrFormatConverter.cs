using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nitpick.App;

/// <summary>Reads settings files that still name the format before <see cref="SdrFormat.NearLosslessPng"/>.</summary>
/// <param name="names">Reads and writes the current names.</param>
internal sealed class SdrFormatConverter(JsonStringEnumConverter names) : JsonConverter<SdrFormat>
{
    /// <summary>A PNG with 256 colors, the default up to version 0.10.</summary>
    private const string OldDefault = "compressedPng";

    public override SdrFormat Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String && OldDefault.Equals(reader.GetString(), StringComparison.OrdinalIgnoreCase))
            return SdrFormat.NearLosslessPng;
        return Current(options).Read(ref reader, typeToConvert, options);
    }

    public override void Write(Utf8JsonWriter writer, SdrFormat value, JsonSerializerOptions options) =>
        Current(options).Write(writer, value, options);

    private JsonConverter<SdrFormat> Current(JsonSerializerOptions options) =>
        (JsonConverter<SdrFormat>)names.CreateConverter(typeof(SdrFormat), options);
}
