using System.Globalization;
using System.Windows.Controls;
using System.Windows.Media;
using Nitpick.Editor.Model;

namespace Nitpick.Editor.Ui;

/// <summary>Size controls. The options bar and the right-click palette both use this.</summary>
internal sealed partial class SizePicker : UserControl
{
    private ToolStyle _style = new(default, ToolStyle.MinimumSize);
    private bool _updating;

    public SizePicker()
    {
        InitializeComponent();
        SizeSlider.ValueChanged += (_, e) =>
        {
            if (!_updating)
                SizePicked?.Invoke(ToSize(e.NewValue));
        };
        ValueBox.Connect(SizeBox, Apply, () => Format(_style.Size), () => TypingFinished?.Invoke());
    }

    internal event Action<float>? SizePicked;

    /// <summary>Raised when the user is done typing.</summary>
    internal event Action? TypingFinished;

    /// <summary>Shows the current values without raising events.</summary>
    internal void Update(ToolStyle style, string label)
    {
        _updating = true;
        Label.Text = label;
        if (style != _style)
        {
            _style = style;
            SizeSlider.Value = ToSlider(style.Size);
            Preview.Width = Preview.Height = Math.Clamp(style.Size, 2, 34);
            Preview.Fill = new SolidColorBrush(Color.FromRgb(style.Color.R, style.Color.G, style.Color.B));
        }

        if (!SizeBox.IsKeyboardFocused)
            SizeBox.Text = Format(style.Size);
        _updating = false;
    }

    /// <summary>The slider is logarithmic, because one pixel matters at small sizes and not at large ones.</summary>
    private static double ToSlider(float size) => Math.Log(size) / Math.Log(ToolStyle.MaximumSize);

    private static float ToSize(double slider) => (float)Math.Round(Math.Pow(ToolStyle.MaximumSize, slider));

    private static string Format(float size) => size.ToString("0", CultureInfo.InvariantCulture);

    private void Apply(string text)
    {
        if (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int size))
            SizePicked?.Invoke(size);
    }
}
