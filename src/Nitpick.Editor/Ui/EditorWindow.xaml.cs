using System.ComponentModel;
using System.Numerics;
using System.Runtime;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Nitpick.Editor.Interaction;
using Nitpick.Editor.Model;
using Nitpick.Editor.Rendering;
using Nitpick.Imaging;

namespace Nitpick.Editor.Ui;

/// <summary>Edits one capture.</summary>
internal sealed partial class EditorWindow : Window
{
    private const string CopyGlyph = "\uE8C8";
    private const string DoneGlyph = "\uE73E";
    private static readonly float[] ZoomPresets = [0.25f, 0.5f, 1, 2, 4, 8];

    private readonly IEditorHost _host;
    private readonly string _preferencesPath;
    private readonly Action<Exception> _onError;
    private readonly EditorPreferences _preferences;
    private readonly EditorDocument _document;
    private readonly EditorController _controller;
    private readonly EditorGraphics _graphics = new();
    private readonly AnnotationRenderer _renderer;
    private readonly EditorCanvas _canvas;
    private readonly LinearImage _image;
    private readonly PixelRect _placement;
    private readonly DispatcherTimer _copyTimer = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private readonly bool _isHdr;

    private BaseImage _sdr;
    private ToneMapSettings _sdrTone;
    private BaseImage? _hdr;
    private Task _toneChange = Task.CompletedTask;
    private Task<bool> _copy = Task.FromResult(true);
    private Task<bool> _copyHdr = Task.FromResult(true);
    private Task<bool> _save = Task.FromResult(true);
    private bool _copyAgain;
    private bool _keepCopy;
    private bool _updating;
    private bool _onHdrMonitor;
    private bool _closeConfirmed;
    private nint _monitor;

    internal EditorWindow(IEditorHost host, string preferencesPath, Action<Exception> onError)
    {
        _host = host;
        _preferencesPath = preferencesPath;
        _onError = onError;
        EditorSource source = host.Source;
        LinearImage image = source.Image;
        _image = image;
        _isHdr = HdrContent.Analyze(image).IsHdr;

        (PixelRect workArea, float scale) = GetCursorMonitor();
        _preferences = EditorPreferences.Load(preferencesPath, scale);
        _document = new EditorDocument(new EditorState([], new PixelRect(0, 0, image.Width, image.Height), source.Tone));
        _controller = new EditorController(_document, _preferences);
        _renderer = new AnnotationRenderer(_graphics);
        _sdrTone = source.Tone;
        byte[] sdr = source.Sdr ?? SdrRenderer.Render(image, source.Tone);
        _sdr = new BaseImage(_graphics, SdrRenderer.Decode(image.Width, image.Height, sdr, image.SdrWhiteNits));

        InitializeComponent();
        _placement = ChoosePlacement(workArea, scale, image);
        _canvas = new EditorCanvas(_graphics, _renderer, _controller, scale) { Image = _sdr };
        CanvasPlace.Child = _canvas;
        ConnectControls();
        ConnectLayout();
        ConnectCanvas();

        _canvas.FrameStarting += UpdateControls;
        _document.Committed += OnCommitted;
        UpdateControls();
    }

    #region Setup

    private void ConnectControls()
    {
        // Accessibility tools change the checked state without a click, so clicks alone are not enough.
        foreach (RadioButton button in Tools.Children.OfType<RadioButton>())
            button.Checked += (_, _) => OnUser(() => SetTool(Enum.Parse<EditorTool>((string)button.Tag)));
        foreach (RadioButton button in CensorOptions.Children.OfType<RadioButton>())
            button.Checked += (_, _) => OnUser(() => _controller.SetCensorMode(Enum.Parse<CensorMode>((string)button.Tag)));
        foreach (RadioButton button in ShapeKinds.Children.OfType<RadioButton>())
            button.Checked += (_, _) => OnUser(() => _controller.SetShape(Enum.Parse<ShapeKind>((string)button.Tag)));
        OutlineButton.Checked += (_, _) => OnUser(() => _controller.EditsFill = false);
        FillButton.Checked += (_, _) => OnUser(() => _controller.EditsFill = true);
        ClearFillButton.Click += (_, _) => _controller.SetFill(null);
        ResetCropButton.Click += (_, _) => _controller.ResetCrop();
        CancelCropButton.Click += (_, _) => _controller.CancelCrop();
        ApplyCropButton.Click += (_, _) => _controller.ApplyCrop();
        FolderButton.Click += (_, _) => _host.ShowInFolder();
        SettingsButton.Click += (_, _) => _host.OpenSettings();
        UndoButton.Click += (_, _) => _controller.Undo();
        RedoButton.Click += (_, _) => _controller.Redo();
        DeleteButton.Click += async (_, _) => await DeleteAsync();
        SaveButton.Click += async (_, _) => await SaveAsync();

        foreach (ColorPicker picker in new[] { Colors, PaletteColors })
        {
            picker.ColorPicked += _controller.SetColor;
            picker.ColorTyped += _controller.SetCustomColor;
            picker.SampleRequested += StartSampling;
            picker.TypingFinished += () => Root.Focus();
            picker.SwatchReplaced += index =>
            {
                _preferences.Swatches[index] = _controller.ActiveColor;
                UpdateControls();
            };
        }

        foreach (SizePicker picker in new[] { SizeOptions, PaletteSize })
        {
            picker.SizePicked += _controller.SetSize;
            picker.TypingFinished += () => Root.Focus();
        }

        FontBox.ItemsSource = TextLayouts.FontFamilies;
        FontBox.SelectionChanged += (_, _) => OnUser(ChangeFont);
        FontBox.DropDownClosed += (_, _) => Root.Focus();
        BoldButton.Checked += (_, _) => OnUser(ChangeFont);
        BoldButton.Unchecked += (_, _) => OnUser(ChangeFont);
        CopyButton.Click += async (_, _) => await CopyExplicitlyAsync();
        _copyTimer.Tick += (_, _) => CopyWhenIdle();

        ZoomButton.Click += (_, _) => ShowZoomMenu();
        HdrOptions.Visibility = _isHdr ? Visibility.Visible : Visibility.Collapsed;
        CurveBox.ItemsSource = ToneCurveNames.All;
        CurveBox.SelectionChanged += (_, _) => OnUser(ChangeTone);
        ExposureSlider.ValueChanged += (_, _) => OnUser(ChangeTone);
        ExposureSlider.MouseDoubleClick += (_, _) => ExposureSlider.Value = 0;
        HdrPreview.Checked += (_, _) => UpdateCanvasImage();
        HdrPreview.Unchecked += (_, _) => UpdateCanvasImage();
        CopyHdrButton.Click += (_, _) => _copyHdr = RunAsync(() => _host.CopyHdrAsync(Handle, _renderer.Render(_document.Current, Hdr)));
    }

    /// <summary>Keeps the tools in the middle and the options bar below them.</summary>
    private void ConnectLayout()
    {
        double? toolsWidth = null;
        Toolbar.SizeChanged += (_, _) =>
        {
            toolsWidth ??= MeasureWidth(Tools) + MeasureWidth(Colors);
            double free = Toolbar.ActualWidth - Commands.ActualWidth - toolsWidth.Value;
            Balance.Width = Math.Clamp(free, 0, Commands.ActualWidth);
        };

        const double gap = 8;
        OptionsBar.CustomPopupPlacementCallback = (bar, canvas, _) =>
            [new CustomPopupPlacement(new Point((canvas.Width - bar.Width) / 2, gap * canvas.Width / Math.Max(CanvasPlace.ActualWidth, 1)), PopupPrimaryAxis.None)];
        CanvasPlace.SizeChanged += (_, _) => MoveOptionsBar();
        LocationChanged += (_, _) => MoveOptionsBar();
        OptionsBar.Opened += (_, _) =>
        {
            // WPF keeps popups above all other apps. This one belongs to its editor, like a normal tool window.
            var source = (HwndSource)PresentationSource.FromVisual(OptionsBar.Child);
            SetWindowPos(source.Handle, NotTopmost, 0, 0, 0, 0, NoSize | NoMove | NoActivate);
        };

        // The desired size from normal layout is cut to the space there is, which would hide that space is missing.
        static double MeasureWidth(UIElement element)
        {
            element.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double width = element.DesiredSize.Width;
            element.InvalidateMeasure();
            return width;
        }
    }

    /// <summary>A popup does not follow its window by itself, only changes of its offset.</summary>
    private void MoveOptionsBar()
    {
        OptionsBar.HorizontalOffset = 1;
        OptionsBar.HorizontalOffset = 0;
    }

    private void ConnectCanvas()
    {
        _canvas.ViewChanged += UpdateZoomText;

        // The palette does not close itself, because that would swallow the click that starts the next stroke.
        _canvas.Clicked += () =>
        {
            Palette.IsOpen = false;
            Root.Focus();
        };
        _canvas.PaletteRequested += () =>
        {
            // Closing first moves an open palette to the cursor.
            Palette.IsOpen = false;
            Palette.IsOpen = true;
            UpdateControls();
        };
        Deactivated += (_, _) =>
        {
            Palette.IsOpen = false;

            // The user may be about to paste.
            if (_copyTimer.IsEnabled)
                CopyToClipboard(keepInHistory: false);
        };
        Root.PreviewMouseDown += (_, _) =>
        {
            if (!Palette.IsMouseOver)
                Palette.IsOpen = false;
        };
        _canvas.Sampler = Sample;
        _canvas.ColorSampled += _controller.SetCustomColor;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        // Physical placement avoids WPF's conversions between monitors with different scaling. The first call
        // moves the window to its monitor, and the second sizes it with that monitor's scaling active.
        for (int i = 0; i < 2; i++)
            SetWindowPos(Handle, 0, _placement.X, _placement.Y, _placement.Width, _placement.Height, NoZOrder | NoActivate);
    }

    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        Root.Focus();
        UpdateMonitor();
    }

    /// <summary>Sizes the window so the image fits at 100% if the monitor has room for it.</summary>
    private static PixelRect ChoosePlacement(PixelRect workArea, float scale, LinearImage image)
    {
        const float chromeWidth = 60;
        const float chromeHeight = 222;
        const float comfortableWidth = 1470;
        const float comfortableHeight = 640;
        int width = (int)Math.Min(MathF.Max(image.Width + chromeWidth * scale, comfortableWidth * scale), workArea.Width * 0.92f);
        int height = (int)Math.Min(MathF.Max(image.Height + chromeHeight * scale, comfortableHeight * scale), workArea.Height * 0.92f);
        return new PixelRect(workArea.X + (workArea.Width - width) / 2, workArea.Y + (workArea.Height - height) / 2, width, height);
    }

    #endregion

    #region Controls

    private void SetTool(EditorTool tool)
    {
        _canvas.StopSampling();
        _controller.SetTool(tool);
    }

    private void UpdateControls()
    {
        _updating = true;
        foreach (RadioButton button in Tools.Children.OfType<RadioButton>())
            button.IsChecked = (string)button.Tag == _controller.Tool.ToString();

        CensorMode censorMode = (_controller.Selected as CensorAnnotation)?.Mode ?? _preferences.CensorMode;
        foreach (RadioButton button in CensorOptions.Children.OfType<RadioButton>())
            button.IsChecked = (string)button.Tag == censorMode.ToString();

        foreach (RadioButton button in ShapeKinds.Children.OfType<RadioButton>())
            button.IsChecked = (string)button.Tag == _controller.Shape.ToString();
        Show(RectangleIcon, _preferences.Shape == ShapeKind.Rectangle);
        Show(EllipseIcon, _preferences.Shape == ShapeKind.Ellipse);

        EditorTool options = _controller.OptionsTool;
        OptionsBar.IsOpen = IsVisible && options != EditorTool.Select;
        Show(CensorOptions, options == EditorTool.Censor);
        Show(ShapeKinds, options == EditorTool.Rectangle);
        Show(ShapeColors, options == EditorTool.Rectangle);
        Show(TextOptions, options == EditorTool.Text);
        Show(CropOptions, options == EditorTool.Crop);
        Show(SizeOptions, options != EditorTool.Crop && (options != EditorTool.Censor || censorMode != CensorMode.Solid));

        string sizeLabel = options switch
        {
            EditorTool.Text => Strings.FontSize,
            EditorTool.Censor => Strings.BlockSize,
            _ => Strings.Size,
        };
        Colors.Update(_controller.ActiveColor, _preferences, _canvas.IsSampling);
        SizeOptions.Update(_controller.Style, sizeLabel);
        if (Palette.IsOpen)
        {
            PaletteColors.Update(_controller.ActiveColor, _preferences, _canvas.IsSampling);
            PaletteSize.Update(_controller.Style, sizeLabel);
        }

        TextFont font = (_controller.Selected as TextAnnotation)?.Font ?? _preferences.Font;
        FontBox.SelectedItem = font.Family;
        BoldButton.IsChecked = font.IsBold;

        OutlineButton.IsChecked = !_controller.EditsFill;
        FillButton.IsChecked = _controller.EditsFill;
        Paint(OutlineColor, Shape.StrokeProperty, _controller.Style.Color);
        Paint(FillColor, Shape.FillProperty, _controller.Fill);
        FillText.Text = _controller.Fill is null ? Strings.NoFill : Strings.Fill;
        ClearFillButton.IsEnabled = _controller.Fill is not null;

        EditorState state = _document.Current;
        CropSize.Text = $"{state.Crop.Width} × {state.Crop.Height}";
        UndoButton.IsEnabled = _document.CanUndo || _controller.HasPendingCrop;
        RedoButton.IsEnabled = _document.CanRedo;
        SaveButton.IsEnabled = !_host.IsSaved || _document.IsDirty || _controller.HasPendingCrop;
        SaveButton.ToolTip = _host.IsSaved ? Strings.SaveImageHint : Strings.SaveNewImageHint;
        DeleteButton.IsEnabled = _host.IsSaved;
        FolderButton.IsEnabled = _host.IsSaved;
        CurveBox.SelectedIndex = (int)state.Tone.Curve;
        ExposureSlider.Value = Math.Log2(state.Tone.Exposure);
        Status.Text = _canvas.IsSampling
            ? Strings.SamplingHint
            : $"{state.Crop.Width} × {state.Crop.Height}";
        Title = $"{(_document.IsDirty ? "● " : "")}{_host.Title} - Nitpick";
        _updating = false;

        static void Show(UIElement element, bool visible) => element.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;

        // This runs before every frame, and a new brush would make WPF draw the bar again.
        static void Paint(Shape shape, DependencyProperty property, RgbColor? color)
        {
            Color? wanted = color is { } c ? Color.FromRgb(c.R, c.G, c.B) : null;
            if ((shape.GetValue(property) as SolidColorBrush)?.Color != wanted)
                shape.SetValue(property, wanted is { } value ? new SolidColorBrush(value) : null);
        }
    }

    /// <summary>Ignores changes that <see cref="UpdateControls"/> makes itself.</summary>
    private void OnUser(Action action)
    {
        if (!_updating)
            action();
    }

    private void UpdateZoomText() => ZoomButton.Content =
        _canvas.View.IsFit ? Strings.FormatZoomFits($"{_canvas.View.Zoom:P0}") : $"{_canvas.View.Zoom:P0}";

    private void ShowZoomMenu()
    {
        var menu = new ContextMenu { PlacementTarget = ZoomButton, Resources = Resources };
        Add(Strings.FitToWindow, _canvas.Fit);
        foreach (float zoom in ZoomPresets)
            Add($"{zoom:P0}", () => _canvas.ZoomTo(zoom));
        menu.IsOpen = true;

        void Add(string text, Action action)
        {
            var item = new MenuItem { Header = text };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
    }

    /// <param name="isPressed">Whether the mouse button is down, so the eyedropper can be dragged onto the image.</param>
    private void StartSampling(bool isPressed)
    {
        Palette.IsOpen = false;
        _canvas.StartSampling(isPressed);
    }

    private void ChangeFont()
    {
        if (FontBox.SelectedItem is string family)
            _controller.SetFont(new TextFont(family, BoldButton.IsChecked == true));
    }

    /// <summary>Whether keys belong to a toolbar control instead of the canvas.</summary>
    private static bool IsTypingInControl => Keyboard.FocusedElement is TextBox or ComboBox or ComboBoxItem;

    private RgbColor? Sample(Vector2 point)
    {
        (int x, int y) = ((int)MathF.Floor(point.X), (int)MathF.Floor(point.Y));
        LinearImage image = _sdr.Image;
        if (x < 0 || y < 0 || x >= image.Width || y >= image.Height)
            return null;

        ReadOnlySpan<Half> pixel = image.Row(y).Slice(x * LinearImage.Channels, LinearImage.Channels);
        return new RgbColor(Encode(pixel[0]), Encode(pixel[1]), Encode(pixel[2]));

        static byte Encode(Half value) => (byte)(ColorMath.EncodeSrgb(Math.Clamp((float)value, 0, 1)) * 255 + 0.5f);
    }

    #endregion

    #region Keyboard

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key == Key.Escape && Palette.IsOpen)
        {
            Palette.IsOpen = false;
            e.Handled = true;
            return;
        }

        if (IsTypingInControl)
            return;

        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        bool control = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        bool shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        e.Handled = control ? RunShortcut(key, shift) : _controller.TextEntry is not null ? RunTextKey(key) : RunKey(key, shift, e.IsRepeat);
    }

    /// <summary>Receives finished characters, including those from input methods for other languages.</summary>
    protected override void OnPreviewTextInput(TextCompositionEventArgs e)
    {
        base.OnPreviewTextInput(e);
        if (IsTypingInControl || _controller.TextEntry is null || e.Text.Length == 0)
            return;

        _controller.InsertText(e.Text);
        e.Handled = true;
    }

    private bool RunShortcut(Key key, bool shift)
    {
        switch (key)
        {
            case Key.Z when shift:
            case Key.Y:
                _controller.Redo();
                break;
            case Key.Z:
                _controller.Undo();
                break;
            case Key.S:
                _ = SaveAsync();
                break;
            case Key.C:
                _ = CopyExplicitlyAsync();
                break;
            case Key.V when _controller.TextEntry is not null:
                if (Clipboard.ContainsText())
                    _controller.InsertText(Clipboard.GetText());
                break;
            case Key.D:
                _controller.DuplicateSelected();
                break;
            case Key.D0 or Key.NumPad0:
                _canvas.Fit();
                break;
            case Key.D1 or Key.NumPad1:
                _canvas.ZoomTo(1);
                break;
            case Key.OemPlus or Key.Add:
                _canvas.ZoomTo(_canvas.View.Zoom * 1.25f);
                break;
            case Key.OemMinus or Key.Subtract:
                _canvas.ZoomTo(_canvas.View.Zoom / 1.25f);
                break;
            default:
                return false;
        }

        return true;
    }

    private bool RunTextKey(Key key)
    {
        switch (key)
        {
            case Key.Escape:
                _controller.Escape();
                break;
            case Key.Enter:
                _controller.EnterKey();
                break;
            case Key.Back:
                _controller.DeleteText(-1);
                break;
            case Key.Delete:
                _controller.DeleteText(1);
                break;
            case Key.Left:
                _controller.MoveCaret(-1);
                break;
            case Key.Right:
                _controller.MoveCaret(1);
                break;
            case Key.Home or Key.End:
                _controller.MoveCaretToEdge(key == Key.End);
                break;
            default:
                return false;
        }

        return true;
    }

    private bool RunKey(Key key, bool shift, bool isRepeat)
    {
        float distance = shift ? 10 : 1;
        switch (key)
        {
            case >= Key.D1 and <= Key.D8:
                _controller.SetColor(_preferences.Swatches[key - Key.D1]);
                break;
            case Key.V:
                SetTool(EditorTool.Select);
                break;
            case Key.P:
                SetTool(EditorTool.Pencil);
                break;
            case Key.M:
                SetTool(EditorTool.Marker);
                break;
            case Key.A:
                SetTool(EditorTool.Arrow);
                break;
            case Key.R:
                SetTool(EditorTool.Rectangle);
                break;
            case Key.T:
                SetTool(EditorTool.Text);
                break;
            case Key.N:
                SetTool(EditorTool.Number);
                break;
            case Key.X:
                SetTool(EditorTool.Censor);
                break;
            case Key.C:
                SetTool(EditorTool.Crop);
                break;
            case Key.I:
                StartSampling(isPressed: false);
                break;
            case Key.Delete or Key.Back:
                _controller.DeleteSelected();
                break;
            case Key.Enter when _controller.Tool == EditorTool.Crop:
                _controller.ApplyCrop();
                break;
            case Key.Escape when _canvas.IsSampling:
                _canvas.StopSampling();
                break;
            case Key.Escape:
                // A key that is held down must not close the window right after it ended something else.
                if (!_controller.Escape() && !isRepeat)
                    Dispatcher.BeginInvoke(TryCloseAsync);
                break;
            case Key.Left:
                _controller.MoveSelected(new Vector2(-distance, 0));
                break;
            case Key.Right:
                _controller.MoveSelected(new Vector2(distance, 0));
                break;
            case Key.Up:
                _controller.MoveSelected(new Vector2(0, -distance));
                break;
            case Key.Down:
                _controller.MoveSelected(new Vector2(0, distance));
                break;
            case Key.PageUp:
                _controller.ReorderSelected(1);
                break;
            case Key.PageDown:
                _controller.ReorderSelected(-1);
                break;
            case Key.OemOpenBrackets or Key.OemMinus or Key.Subtract:
                _controller.StepSize(-1);
                break;
            case Key.OemCloseBrackets or Key.OemPlus or Key.Add:
                _controller.StepSize(1);
                break;
            default:
                return false;
        }

        return true;
    }

    #endregion

    #region Tone and monitor

    private BaseImage Hdr => _hdr ??= new BaseImage(_graphics, _image);

    private void ChangeTone() => _controller.SetTone(_document.Current.Tone with
    {
        Curve = (ToneCurve)CurveBox.SelectedIndex,
        Exposure = (float)Math.Pow(2, ExposureSlider.Value),
    });

    /// <summary>Recomputes the SDR version until it matches the document. Skips settings that changed meanwhile.</summary>
    private async Task UpdateToneAsync()
    {
        while (_document.Current.Tone != _sdrTone)
        {
            ToneMapSettings tone = _document.Current.Tone;
            LinearImage mapped = await Task.Run(() =>
                SdrRenderer.Decode(_image.Width, _image.Height, SdrRenderer.Render(_image, tone), _image.SdrWhiteNits));
            BaseImage old = _sdr;
            _sdr = new BaseImage(_graphics, mapped);
            _sdrTone = tone;
            UpdateCanvasImage();
            old.Dispose();
        }
    }

    private void UpdateCanvasImage()
    {
        bool showHdr = _isHdr && _onHdrMonitor && HdrPreview.IsChecked == true;
        _canvas.Image = showHdr ? Hdr : _sdr;
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);

        if (!IsLoaded)
            return;

        // The brightness of SDR white can be changed in Windows settings at any time.
        UpdateMonitor();

        // The notification can delete the capture, too.
        UpdateControls();
    }

    protected override void OnLocationChanged(EventArgs e)
    {
        base.OnLocationChanged(e);
        if (IsLoaded && MonitorFromWindow(Handle, NearestMonitor) != _monitor)
            UpdateMonitor();
    }

    private void UpdateMonitor()
    {
        _monitor = MonitorFromWindow(Handle, NearestMonitor);
        _onHdrMonitor = _canvas.UpdateMonitor();
        HdrPreview.IsEnabled = _onHdrMonitor;
        UpdateCanvasImage();
    }

    #endregion

    #region Output

    private nint Handle => new WindowInteropHelper(this).EnsureHandle();

    /// <summary>Saving and copying, which need the window because it owns the clipboard.</summary>
    private Task RunningOutput => Task.WhenAll(_save, _copy, _copyHdr);

    private void OnCommitted()
    {
        if (_toneChange.IsCompleted)
            _toneChange = RunAsync(UpdateToneAsync);

        // Copying briefly blocks the canvas, so it waits for a pause between strokes.
        _copyTimer.Stop();
        _copyTimer.Start();
    }

    private void CopyWhenIdle()
    {
        if (!_controller.IsDragging)
            CopyToClipboard(keepInHistory: false);
    }

    private async Task CopyExplicitlyAsync()
    {
        _controller.Finish();
        CopyToClipboard(keepInHistory: true);
        if (!await _copy)
            return;

        CopyButton.Content = DoneGlyph;
        await Task.Delay(1500);
        CopyButton.Content = CopyGlyph;
    }

    /// <summary>Copies the current result. Edits made while a copy runs are covered by one more copy.</summary>
    private void CopyToClipboard(bool keepInHistory)
    {
        _copyTimer.Stop();
        _copyAgain = true;
        _keepCopy |= keepInHistory;
        if (_copy.IsCompleted)
            _copy = RunAsync(CopyAsync);
    }

    private async Task CopyAsync()
    {
        while (_copyAgain)
        {
            _copyAgain = false;
            await _toneChange;
            (LinearImage image, byte[] sdr) = await RenderSdrAsync(_document.Current);
            if (_copyAgain)
                continue;

            bool keepInHistory = _keepCopy;
            _keepCopy = false;
            await _host.CopyAsync(Handle, image.Width, image.Height, sdr, keepInHistory);
        }
    }

    /// <summary>Writes the current result, unless the files already have it.</summary>
    /// <returns>Whether saving worked.</returns>
    private Task<bool> SaveAsync() => _save = SaveAsync(_save);

    /// <param name="previous">The save before this one. Two at once would write the same files.</param>
    private async Task<bool> SaveAsync(Task previous)
    {
        _controller.Finish();
        await previous;
        if (_host.IsSaved && !_document.IsDirty)
            return true;

        // Saving copies the result as well.
        _copyTimer.Stop();
        return await RunAsync(async () =>
        {
            await _toneChange;
            EditorState state = _document.Current;
            (LinearImage image, byte[] sdr) = await RenderSdrAsync(state);
            LinearImage linear = _isHdr ? _renderer.Render(state, Hdr) : image;
            await _copy;
            await _host.SaveAsync(new EditorSource(linear, state.Tone, sdr));
            await _host.CopyAsync(Handle, image.Width, image.Height, sdr, keepInHistory: true);
            _document.MarkSaved(state);
        });
    }

    private async Task DeleteAsync()
    {
        _controller.Finish();
        if (_host.AsksBeforeDeleting)
        {
            int answer = ChoiceDialog.Ask(
                this,
                Strings.DeleteCaptureQuestion,
                _document.IsDirty ? Strings.DeleteEditedCaptureDetail : Strings.DeleteCaptureDetail,
                Strings.DoNotAskAgain,
                out bool stopAsking,
                preferred: ChoiceDialog.Cancelled,
                Strings.Delete);
            if (answer == ChoiceDialog.Cancelled)
                return;
            if (stopAsking)
                await RunAsync(_host.StopAskingBeforeDeletingAsync);
        }

        // It would bring the files back.
        await _save;
        bool deleted = await RunAsync(() =>
        {
            _host.Delete();
            return Task.CompletedTask;
        });
        if (deleted)
            await CloseNowAsync();
    }

    private async Task<(LinearImage Image, byte[] Sdr)> RenderSdrAsync(EditorState state)
    {
        LinearImage image = _renderer.Render(state, _sdr);
        return (image, await Task.Run(() => SdrRenderer.Encode(image)));
    }

    /// <summary>Runs an operation nobody else observes and shows its error.</summary>
    private async Task<bool> RunAsync(Func<Task> operation)
    {
        try
        {
            await operation();
            return true;
        }
        catch (Exception exception)
        {
            _onError(exception);
            Status.Text = exception.Message;
            return false;
        }
    }

    #endregion

    #region Closing

    /// <summary>Closes the window after asking about unsaved edits. Returns false if it stays open.</summary>
    internal async Task<bool> TryCloseAsync()
    {
        _controller.Finish();
        await _save;
        if (_document.IsDirty && !_closeConfirmed)
        {
            string question = _host.IsSaved ? Strings.SaveChangesQuestion : Strings.SaveCaptureQuestion;
            int answer = ChoiceDialog.Ask(this, question, null, preferred: 0, Strings.Save, Strings.DoNotSave);
            if (answer == ChoiceDialog.Cancelled)
                return false;
            if (answer == 0 && !await SaveAsync())
                return false;
        }

        await CloseNowAsync();
        return true;
    }

    /// <summary>Hides the window at once, and closes it when nothing needs it anymore.</summary>
    private async Task CloseNowAsync()
    {
        _closeConfirmed = true;
        Hide();
        await RunningOutput;
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        _controller.Finish();
        if (_closeConfirmed || (!_document.IsDirty && RunningOutput.IsCompleted))
            return;

        // Saving and copying are asynchronous, so the window stays open now and closes itself afterwards.
        e.Cancel = true;
        Dispatcher.BeginInvoke(TryCloseAsync);
    }

    protected override async void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        _copyTimer.Stop();
        await RunAsync(() =>
        {
            _preferences.Save(_preferencesPath);
            return Task.CompletedTask;
        });

        // A running copy still uses the GPU device.
        await _toneChange;
        await _copy;
        _canvas.Dispose();
        _hdr?.Dispose();
        _sdr.Dispose();
        _renderer.Dispose();
        _graphics.Dispose();

        // The app idles for hours, so nothing would trigger freeing hundreds of megabytes of image buffers.
        // Delayed until nothing refers to this window anymore. It would stall a running recording.
        _ = Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, static () =>
        {
            if (GCSettings.LatencyMode != GCLatencyMode.SustainedLowLatency)
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        });
    }

    #endregion

    #region Native declarations

    private const nint NotTopmost = -2;
    private const uint NoSize = 0x0001;
    private const uint NoMove = 0x0002;
    private const uint NoZOrder = 0x0004;
    private const uint NoActivate = 0x0010;
    private const uint NearestMonitor = 2;

    /// <summary>Returns the work area and display scaling of the monitor with the cursor, where new windows open.</summary>
    internal static (PixelRect WorkArea, float Scale) GetCursorMonitor()
    {
        GetCursorPos(out NativePoint cursor);
        nint monitor = MonitorFromPoint(cursor, NearestMonitor);
        var info = new NativeMonitorInfo { Size = Marshal.SizeOf<NativeMonitorInfo>() };
        GetMonitorInfo(monitor, ref info);
        _ = GetDpiForMonitor(monitor, 0, out uint dpi, out _);
        NativeRect work = info.WorkArea;
        return (new PixelRect(work.Left, work.Top, work.Right - work.Left, work.Bottom - work.Top), dpi / 96f);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeMonitorInfo
    {
        public int Size;
        public NativeRect Bounds;
        public NativeRect WorkArea;
        public uint Flags;
    }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out NativePoint point);

    [DllImport("user32.dll")]
    private static extern nint MonitorFromPoint(NativePoint point, uint flags);

    [DllImport("user32.dll")]
    private static extern nint MonitorFromWindow(nint window, uint flags);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    private static extern bool GetMonitorInfo(nint monitor, ref NativeMonitorInfo info);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(nint monitor, int type, out uint dpiX, out uint dpiY);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    #endregion
}
