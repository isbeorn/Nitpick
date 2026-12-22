using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nitpick.Editor.Model;

/// <summary>Tool choices that are remembered between editor windows and restarts.</summary>
internal sealed class EditorPreferences
{
    internal const int MaximumRecentColors = 3;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(), new ColorConverter() },
    };

    public EditorTool Tool { get; set; } = EditorTool.Pencil;

    public CensorMode CensorMode { get; set; } = CensorMode.Solid;

    /// <summary>What the rectangle tool draws.</summary>
    public ShapeKind Shape { get; set; } = ShapeKind.Rectangle;

    /// <summary>Color of the inside of new rectangles and ellipses, or null to leave them open.</summary>
    public RgbColor? RectangleFill { get; set; }

    public Dictionary<EditorTool, ToolStyle> Styles { get; init; } = [];

    public TextFont Font { get; set; } = TextFont.Default;

    public List<RgbColor> Swatches { get; init; } = [];

    /// <summary>The last picked or typed colors that are not swatches, newest first.</summary>
    public List<RgbColor> RecentColors { get; init; } = [];

    /// <summary>Creates the defaults for a monitor.</summary>
    /// <param name="scale">Display scaling, so lines look equally thick on every monitor.</param>
    internal static EditorPreferences CreateDefault(float scale)
    {
        var red = new RgbColor(0xFF, 0x3B, 0x30);
        return new EditorPreferences
        {
            Styles =
            {
                [EditorTool.Pencil] = new ToolStyle(red, MathF.Round(5 * scale)),
                [EditorTool.Marker] = new ToolStyle(new RgbColor(0xFF, 0xE6, 0x00), MathF.Round(24 * scale)),
                [EditorTool.Arrow] = new ToolStyle(red, MathF.Round(5 * scale)),
                [EditorTool.Rectangle] = new ToolStyle(red, MathF.Round(4 * scale)),
                [EditorTool.Text] = new ToolStyle(red, MathF.Round(28 * scale)),
                [EditorTool.Number] = new ToolStyle(red, MathF.Round(22 * scale)),
                [EditorTool.Censor] = new ToolStyle(new RgbColor(0, 0, 0), MathF.Round(16 * scale)),
            },
            Swatches =
            {
                red,
                new RgbColor(0xFF, 0x95, 0x00),
                new RgbColor(0xFF, 0xE6, 0x00),
                new RgbColor(0x34, 0xC7, 0x59),
                new RgbColor(0x0A, 0x84, 0xFF),
                new RgbColor(0xBF, 0x5A, 0xF2),
                new RgbColor(0xFF, 0xFF, 0xFF),
                new RgbColor(0x00, 0x00, 0x00),
            },
        };
    }

    /// <summary>Loads the file. A missing or damaged file gives the defaults, because nothing in it is precious.</summary>
    internal static EditorPreferences Load(string path, float scale)
    {
        EditorPreferences defaults = CreateDefault(scale);
        try
        {
            EditorPreferences? loaded = JsonSerializer.Deserialize<EditorPreferences>(File.ReadAllText(path), Options);
            bool complete = loaded is not null
                && loaded.Swatches.Count == defaults.Swatches.Count
                && defaults.Styles.Keys.All(loaded.Styles.ContainsKey);
            return complete ? loaded! : defaults;
        }
        catch (Exception exception) when (exception is IOException or JsonException)
        {
            return defaults;
        }
    }

    internal void Save(string path) => File.WriteAllText(path, JsonSerializer.Serialize(this, Options));

    /// <summary>Stores colors as <c>#RRGGBB</c>.</summary>
    private sealed class ColorConverter : JsonConverter<RgbColor>
    {
        public override RgbColor Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            RgbColor.TryParse(reader.GetString(), out RgbColor color) ? color : throw new JsonException("Expected a color such as #FF3B30.");

        public override void Write(Utf8JsonWriter writer, RgbColor value, JsonSerializerOptions options) =>
            writer.WriteStringValue(value.ToString());
    }
}
