using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Nitpick.Editor.Model;

namespace Nitpick.Editor.Ui;

/// <summary>Color controls. The toolbar and the right-click palette both use this.</summary>
internal sealed partial class ColorPicker : UserControl
{
    private const double SwatchSize = 28;

    private readonly List<Button> _buttons = [];
    private RgbColor?[] _colors = [];
    private RgbColor _color;
    private bool _updating;

    public ColorPicker()
    {
        InitializeComponent();
        Eyedropper.PreviewMouseLeftButtonDown += (_, e) =>
        {
            // Handled here, because a pressed button would keep the mouse and the drag could not reach the image.
            e.Handled = true;
            SampleRequested?.Invoke(true);
        };
        Eyedropper.Checked += (_, _) =>
        {
            if (!_updating)
                SampleRequested?.Invoke(false);
        };
        ValueBox.Connect(Hex, Apply, () => _color.ToString(), () => TypingFinished?.Invoke());
    }

    /// <summary>Raised when a swatch or recent color is clicked.</summary>
    internal event Action<RgbColor>? ColorPicked;

    /// <summary>Raised when a color is typed.</summary>
    internal event Action<RgbColor>? ColorTyped;

    /// <summary>Raised to start the eyedropper. The argument tells whether the mouse button is still down.</summary>
    internal event Action<bool>? SampleRequested;

    /// <summary>Raised when the user is done typing.</summary>
    internal event Action? TypingFinished;

    /// <summary>Raised with the index of a swatch that should take the current color.</summary>
    internal event Action<int>? SwatchReplaced;

    /// <summary>Shows the current values without raising events.</summary>
    internal void Update(RgbColor color, EditorPreferences preferences, bool isSampling)
    {
        _updating = true;
        bool isNew = color != _color;
        _color = color;
        if (ShowColors(preferences) || isNew)
        {
            for (int i = 0; i < _buttons.Count; i++)
                _buttons[i].BorderBrush = _colors[i] == color ? Brushes.White : Brushes.Transparent;
        }

        if (!Hex.IsKeyboardFocused)
            Hex.Text = color.ToString();
        Eyedropper.IsChecked = isSampling;
        _updating = false;
    }

    private void Apply(string text)
    {
        if (RgbColor.TryParse(text, out RgbColor color))
            ColorTyped?.Invoke(color);
    }

    #region Swatches

    /// <returns>Whether the buttons were created again.</returns>
    private bool ShowColors(EditorPreferences preferences)
    {
        var recent = new RgbColor?[EditorPreferences.MaximumRecentColors];
        for (int i = 0; i < Math.Min(recent.Length, preferences.RecentColors.Count); i++)
            recent[i] = preferences.RecentColors[i];
        RgbColor?[] colors = [.. preferences.Swatches, .. recent];
        if (_colors.AsSpan().SequenceEqual(colors))
            return false;

        _colors = colors;
        _buttons.Clear();
        Swatches.Children.Clear();
        Recent.Children.Clear();
        for (int i = 0; i < colors.Length; i++)
        {
            // Unused places are visible, so the toolbar does not shift when the first custom color is picked.
            Button button = i < preferences.Swatches.Count
                ? CreateSwatch(i)
                : CreateButton(colors[i], colors[i] is { } color ? $"{color} (recent)" : "Your last custom colors appear here");
            _buttons.Add(button);
            (i < preferences.Swatches.Count ? Swatches : Recent).Children.Add(button);
        }

        return true;
    }

    private Button CreateSwatch(int index)
    {
        RgbColor color = _colors[index]!.Value;
        Button button = CreateButton(color, $"{color} ({index + 1})\nRight-click to store the current color here");
        button.MouseRightButtonUp += (_, e) =>
        {
            SwatchReplaced?.Invoke(index);
            e.Handled = true;
        };
        return button;
    }

    private Button CreateButton(RgbColor? color, string toolTip)
    {
        var button = new Button
        {
            Width = SwatchSize,
            Height = SwatchSize,
            Focusable = false,
            Background = color is { } fill ? new SolidColorBrush(Color.FromRgb(fill.R, fill.G, fill.B)) : Brushes.Transparent,
            BorderThickness = new Thickness(2),
            Template = SwatchTemplate,
            ToolTip = toolTip,
        };
        if (color is { } picked)
            button.Click += (_, _) => ColorPicked?.Invoke(picked);
        return button;
    }

    /// <summary>A filled circle inside a selection ring.</summary>
    private static ControlTemplate SwatchTemplate { get; } = CreateSwatchTemplate();

    private static ControlTemplate CreateSwatchTemplate()
    {
        var ring = new FrameworkElementFactory(typeof(Ellipse));
        ring.SetValue(Shape.StrokeThicknessProperty, 2.0);
        ring.SetValue(Shape.StrokeProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
        ring.SetValue(Shape.FillProperty, Brushes.Transparent);
        var fill = new FrameworkElementFactory(typeof(Ellipse));
        fill.SetValue(MarginProperty, new Thickness(4));
        fill.SetValue(Shape.FillProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        fill.SetValue(Shape.StrokeProperty, new SolidColorBrush(Color.FromArgb(0x50, 0xFF, 0xFF, 0xFF)));
        var grid = new FrameworkElementFactory(typeof(Grid));
        grid.AppendChild(ring);
        grid.AppendChild(fill);
        return new ControlTemplate(typeof(Button)) { VisualTree = grid };
    }

    #endregion
}
