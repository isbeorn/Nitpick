using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Nitpick.Editor.Ui;
using Nitpick.Imaging;
using Nitpick.Recording.Clips;

namespace Nitpick.Editor.Clips;

/// <summary>Trims, crops, previews, and exports one recording.</summary>
internal sealed partial class ClipWindow : Window
{
    private static readonly float[] ZoomPresets = [0.25f, 0.5f, 1, 2, 4, 8];

    private readonly IClipHost _host;
    private readonly Action<Exception> _onError;
    private readonly PixelRect _placement;
    private readonly float _scale;
    private readonly ExportCache _exports = new();
    private readonly DispatcherTimer _pictureTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };

    private ClipVideo? _video;
    private ClipAnalyzer? _analyzer;
    private ClipCanvas? _canvas;

    // All three exist once the clip is open.
    private ClipInfo? _info;
    private FrameGrid _frames;
    private ClipEditHistory? _history;

    /// <summary>The frame on screen, or the one asked for.</summary>
    private long _frame;

    private bool _playing;
    private int _playback;
    private ClipState _playingState;
    private bool _cropping;
    private PixelRect _cropBeforeShape;
    private ToneCurve _curve;
    private float _peak = 1;
    private (long Start, long End) _peakRange;
    private int _pictureRequest;
    private (int Count, int Height) _pictureLayout;

    private IReadOnlyList<ExportPreset> _presets = [];
    private CancellationTokenSource? _exportCancel;
    private Task<bool> _export = Task.FromResult(true);
    private string? _exportedFile;

    private bool _copyingFrame;
    private bool _updating;
    private bool _onHdrMonitor;
    private nint _monitor;
    private string? _lastFailure;

    private bool _openFailed;
    private Task<bool> _closing = Task.FromResult(false);
    private Task? _release;
    private bool _closeConfirmed;

    internal ClipWindow(IClipHost host, Action<Exception> onError)
    {
        _host = host;
        _onError = onError;
        _curve = host.Curve;
        (PixelRect workArea, _scale) = EditorWindow.GetCursorMonitor();
        _placement = ChoosePlacement(workArea, _scale);

        InitializeComponent();
        Title = $"{host.Title} - Nitpick";
        ConnectControls();
        ConnectLayout();
        SetPresets(host.Presets, host.LastPreset);
        UpdateControls();
    }

    private bool IsExporting => _exportCancel is not null;

    /// <summary>Whether the edit can change now.</summary>
    private bool CanEdit => _history is not null && !IsExporting && _release is null;

    private ExportPreset SelectedPreset => _presets[Math.Max(PresetBox.SelectedIndex, 0)];

    /// <summary>How the preview tone maps, or null to show the video as it is.</summary>
    private ToneMapSettings? Tone =>
        _info is not { IsHdr: true } || (_onHdrMonitor && HdrPreview.IsChecked == true) ? null : new ToneMapSettings(_curve, _peak);

    #region Setup

    private void ConnectControls()
    {
        UndoButton.Click += (_, _) => Undo();
        RedoButton.Click += (_, _) => Redo();
        DeleteButton.Click += async (_, _) => await RunAsync(DeleteAsync);
        SettingsButton.Click += (_, _) => _host.OpenSettings();
        CropButton.Click += (_, _) => ToggleCrop();
        SoundButton.Click += (_, _) => Edit(state => state with { Mute = !state.Mute });
        FrameButton.Click += async (_, _) => await RunAsync(EditFrameAsync);

        // Accessibility tools change the checked state without a click, so clicks alone are not enough.
        foreach (RadioButton button in Aspects.Children.OfType<RadioButton>())
            button.Checked += (_, _) => OnUser(() => SetAspect(Enum.Parse<CropAspect>((string)button.Tag)));
        ResetCropButton.Click += (_, _) => ResetCrop();
        CancelCropButton.Click += (_, _) => CancelCrop();
        ApplyCropButton.Click += (_, _) => ApplyCrop();

        PlayButton.Click += (_, _) => TogglePlay();
        Strip.TrimStarted += () =>
        {
            ApplyCrop();
            Pause();
        };
        Strip.Trimmed += (start, end, shown) =>
        {
            if (!CanEdit)
                return;

            _history!.Preview(_history.Current with { Start = start, End = end });
            ShowFrame(shown);
        };
        Strip.TrimEnded += () => _history?.Commit();
        Strip.Scrubbed += ShowFrame;
        _pictureTimer.Tick += (_, _) =>
        {
            _pictureTimer.Stop();
            LoadPictures();
        };
        Strip.SizeChanged += (_, _) =>
        {
            _pictureTimer.Stop();
            _pictureTimer.Start();
        };

        PresetBox.SelectionChanged += (_, _) => OnUser(UpdateControls);
        PresetsButton.Click += (_, _) => EditPresets();
        SaveButton.Click += (_, _) => Export(copy: false);
        CopyButton.Click += (_, _) => Export(copy: true);
        CancelExportButton.Click += (_, _) => _exportCancel?.Cancel();
        ShowFileButton.Click += (_, _) =>
        {
            if (_exportedFile is { } file)
                _host.ShowInFolder(file);
        };

        ZoomButton.Click += (_, _) => ShowZoomMenu();
        CurveBox.ItemsSource = Enum.GetValues<ToneCurve>();
        CurveBox.SelectedItem = _curve;
        CurveBox.SelectionChanged += (_, _) => OnUser(() =>
        {
            _curve = (ToneCurve)CurveBox.SelectedItem;
            UpdateControls();
        });
        HdrPreview.Checked += (_, _) => OnUser(UpdateControls);
        HdrPreview.Unchecked += (_, _) => OnUser(UpdateControls);
    }

    /// <summary>Keeps the tools in the middle and the crop bar below them.</summary>
    private void ConnectLayout()
    {
        Toolbar.SizeChanged += (_, _) =>
        {
            double free = Toolbar.ActualWidth - Commands.ActualWidth - Tools.ActualWidth;
            Balance.Width = Math.Clamp(free, 0, Commands.ActualWidth);
        };

        const double gap = 8;
        CropBar.CustomPopupPlacementCallback = (bar, canvas, _) =>
            [new CustomPopupPlacement(new Point((canvas.Width - bar.Width) / 2, gap * canvas.Width / Math.Max(CanvasPlace.ActualWidth, 1)), PopupPrimaryAxis.None)];
        CanvasPlace.SizeChanged += (_, _) => MoveCropBar();
        LocationChanged += (_, _) => MoveCropBar();
        CropBar.Opened += (_, _) =>
        {
            // WPF keeps popups above all other apps. This one belongs to its window, like a normal tool window.
            var source = (HwndSource)PresentationSource.FromVisual(CropBar.Child);
            SetWindowPos(source.Handle, NotTopmost, 0, 0, 0, 0, NoSize | NoMove | NoActivate);
        };
    }

    /// <summary>A popup does not follow its window by itself, only changes of its offset.</summary>
    private void MoveCropBar()
    {
        CropBar.HorizontalOffset = 1;
        CropBar.HorizontalOffset = 0;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        // Physical placement avoids WPF's conversions between monitors with different scaling. The first call
        // moves the window to its monitor, and the second sizes it with that monitor's scaling active.
        nint window = new WindowInteropHelper(this).Handle;
        for (int i = 0; i < 2; i++)
            SetWindowPos(window, 0, _placement.X, _placement.Y, _placement.Width, _placement.Height, NoZOrder | NoActivate);
    }

    protected override async void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        Root.Focus();
        await RunAsync(OpenAsync);
    }

    private static PixelRect ChoosePlacement(PixelRect workArea, float scale)
    {
        int width = (int)Math.Min(1280 * scale, workArea.Width * 0.92f);
        int height = (int)Math.Min(900 * scale, workArea.Height * 0.92f);
        return new PixelRect(workArea.X + (workArea.Width - width) / 2, workArea.Y + (workArea.Height - height) / 2, width, height);
    }

    #endregion

    #region Opening

    private async Task OpenAsync()
    {
        if (_release is not null)
            return;

        _video = new ClipVideo(_host.File, _host.SdrWhiteNits, Dispatcher);
        _video.Shown += OnShown;
        _video.Ended += OnEnded;
        _video.Failed += OnBackgroundFailure;

        ClipInfo info;
        try
        {
            info = await _video.Opened;
        }
        catch (Exception exception)
        {
            await OfferToDiscardAsync(exception);
            return;
        }

        // The window may have been closed meanwhile.
        if (_release is not null)
            return;

        _analyzer = new ClipAnalyzer(_host.File, _host.SdrWhiteNits, Dispatcher);
        _analyzer.PeakFound += peak =>
        {
            _peak = peak;
            UpdateControls();
        };
        _analyzer.ThumbnailReady += OnPictureReady;
        _analyzer.Failed += OnBackgroundFailure;

        ShowClip(info);
        _video.Show(0);
        FindPeak();
        LoadPictures();
    }

    /// <summary>Sets the window up for an open clip.</summary>
    internal void ShowClip(ClipInfo info)
    {
        _info = info;
        _frames = new FrameGrid(info.FramesPerSecond, info.Duration);
        _frame = 0;
        _history = new ClipEditHistory(new ClipState(0, _frames.Count, new PixelRect(0, 0, info.Width, info.Height), Mute: false));
        _history.Changed += UpdateControls;
        _history.Committed += OnCommitted;
        Strip.Frames = _frames;
        HdrOptions.Visibility = info.IsHdr ? Visibility.Visible : Visibility.Collapsed;

        _canvas = new ClipCanvas(info.Width, info.Height, _scale);
        _canvas.Created += window =>
        {
            _video?.Attach(window);
            UpdateMonitor();
        };
        _canvas.SceneChanged += scene => _video?.Draw(scene);
        _canvas.ViewChanged += UpdateZoomText;
        _canvas.Clicked += () => Root.Focus();
        _canvas.CropDragged += DragCrop;
        CanvasPlace.Child = _canvas;
        UpdateZoomText();
        UpdateControls();
    }

    private async Task OfferToDiscardAsync(Exception exception)
    {
        if (_release is not null)
            return;

        _openFailed = true;
        _onError(exception);
        Status.Text = "This recording cannot be opened.";
        int answer = ChoiceDialog.Ask(
            this, "This recording cannot be opened", exception.Message, preferred: 1, "Delete recording", "Keep for later");
        await ReleaseAsync(keep: answer != 0);
    }

    #endregion

    #region Controls

    private void UpdateControls()
    {
        _updating = true;
        bool ready = CanEdit;
        bool exporting = IsExporting;
        ClipState state = _history?.Current ?? default;

        UndoButton.IsEnabled = ready && _history!.CanUndo;
        RedoButton.IsEnabled = ready && _history!.CanRedo;
        DeleteButton.IsEnabled = !exporting;
        CropButton.IsEnabled = ready;
        CropButton.IsChecked = _cropping;
        bool hasSound = _info?.HasSound == true;
        SoundButton.IsEnabled = ready && hasSound;
        SoundButton.Content = hasSound && !state.Mute ? "\uE767" : "\uE74F";
        SoundButton.ToolTip = _info is null || hasSound
            ? $"Include sound (now {(state.Mute ? "off" : "on")}), in the preview and the export"
            : "This recording has no sound";
        ToolTipService.SetShowOnDisabled(SoundButton, true);
        FrameButton.IsEnabled = ready && !_copyingFrame;
        Strip.IsEnabled = ready;
        PlayButton.IsEnabled = ready;
        PlayButton.Content = _playing ? "\uE769" : "\uE768";
        PlayButton.ToolTip = _playing ? "Pause (Space)" : "Play (Space)";

        PresetBox.IsEnabled = !exporting;
        PresetsButton.IsEnabled = !exporting;
        SaveButton.IsEnabled = ready;
        CopyButton.IsEnabled = ready;
        CurveBox.IsEnabled = !exporting;
        ExportChoice.Visibility = exporting ? Visibility.Collapsed : Visibility.Visible;
        ExportRunning.Visibility = exporting ? Visibility.Visible : Visibility.Collapsed;
        HdrPreview.IsEnabled = _onHdrMonitor;

        CropBar.IsOpen = IsVisible && _cropping && ready;
        if (_info is { } info && _history is not null)
        {
            _canvas!.Update(state.Crop, _cropping, Tone);
            CropSize.Text = $"{state.Crop.Width} × {state.Crop.Height}";
            UpdatePosition();
            Length.Text = ClipText.Time(_frames.TimeOf(state.End) - _frames.TimeOf(state.Start));
            Outcome.Text = ClipText.Describe(ExportPlan.Create(info, state.ToEdit(_frames, _curve), SelectedPreset, VideoDevice.CanEncodeAv1));
            bool cropped = state.Crop.Width != info.Width || state.Crop.Height != info.Height;
            Status.Text = $"{info.Width} × {info.Height}, {info.FramesPerSecond} fps{(info.IsHdr ? ", HDR" : "")}" +
                (cropped ? $" · cropped to {state.Crop.Width} × {state.Crop.Height}" : "");
        }
        else
        {
            CurrentTime.Text = Length.Text = ClipText.Time(TimeSpan.Zero);
            Outcome.Text = "";
            Status.Text = _openFailed ? Status.Text : "Opening…";
        }

        _updating = false;
    }

    /// <summary>The part of <see cref="UpdateControls"/> that changes with every played frame.</summary>
    private void UpdatePosition()
    {
        ClipState state = _history!.Current;
        Strip.Update(state.Start, state.End, _frame);
        CurrentTime.Text = ClipText.Time(_frames.TimeOf(_frame));
    }

    /// <summary>Ignores changes that <see cref="UpdateControls"/> makes itself.</summary>
    private void OnUser(Action action)
    {
        if (!_updating)
            action();
    }

    private void UpdateZoomText() => ZoomButton.Content = $"{(_canvas!.View.IsFit ? "Fit · " : "")}{_canvas.View.Zoom:P0}";

    private void ShowZoomMenu()
    {
        if (_canvas is not { } canvas)
            return;

        var menu = new ContextMenu { PlacementTarget = ZoomButton, Resources = Resources };
        Add("Fit to window", canvas.Fit);
        foreach (float zoom in ZoomPresets)
            Add($"{zoom:P0}", () => canvas.ZoomTo(zoom));
        menu.IsOpen = true;

        void Add(string text, Action action)
        {
            var item = new MenuItem { Header = text };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
    }

    private void ShowMessage(string message, bool showFile = false)
    {
        Message.Text = message;
        Message.ToolTip = message.Length == 0 ? null : message;
        ShowFileButton.Visibility = showFile ? Visibility.Visible : Visibility.Collapsed;
    }

    private async Task DeleteAsync()
    {
        if (IsExporting || _release is not null)
            return;

        Pause();
        bool exported = !_exports.IsEmpty || _host.IsExported;
        int answer = ChoiceDialog.Ask(
            this,
            "Delete this recording?",
            exported ? "Exported clips stay." : "It has not been exported.",
            preferred: 1,
            "Delete recording",
            "Cancel");
        if (answer == 0)
            await ReleaseAsync(keep: false);
    }

    #endregion

    #region Editing

    /// <summary>Makes one undoable change. A crop that is being chosen is applied first.</summary>
    private void Edit(Func<ClipState, ClipState> change)
    {
        if (!CanEdit)
            return;

        ApplyCrop();
        _history!.Preview(change(_history.Current));
        _history.Commit();
    }

    private void Undo()
    {
        if (CanEdit)
            _history!.Undo();
    }

    private void Redo()
    {
        if (CanEdit)
            _history!.Redo();
    }

    private void OnCommitted()
    {
        ShowMessage("");
        FindPeak();
        if (!_playing)
            return;

        ClipState state = _history!.Current;
        if ((state.Start, state.End, state.Mute) == (_playingState.Start, _playingState.End, _playingState.Mute))
            return;

        // Goes on with the new range and sound, or stops where the range ends now.
        if (_frame >= state.Start && _frame < state.End - 1)
            Play();
        else
            Pause();
    }

    private void ToggleCrop()
    {
        if (_cropping)
        {
            ApplyCrop();
            return;
        }

        if (!CanEdit)
        {
            CropButton.IsChecked = false;
            return;
        }

        _cropping = true;
        _cropBeforeShape = _history!.Current.Crop;
        CropAspect aspect = _canvas!.Aspect;
        _updating = true;
        foreach (RadioButton button in Aspects.Children.OfType<RadioButton>())
            button.IsChecked = (string)button.Tag == aspect.ToString();
        _updating = false;
        UpdateControls();
    }

    private void ApplyCrop()
    {
        if (!_cropping)
            return;

        _cropping = false;
        _history!.Commit();
        UpdateControls();
    }

    private void CancelCrop()
    {
        if (!_cropping)
            return;

        _cropping = false;
        _history!.Revert();
        UpdateControls();
    }

    private void SetCrop(PixelRect crop)
    {
        if (_cropping && CanEdit)
            _history!.Preview(_history.Current with { Crop = crop });
    }

    private void DragCrop(PixelRect crop)
    {
        _cropBeforeShape = crop;
        SetCrop(crop);
    }

    private void ResetCrop()
    {
        if (_info is { } info)
            DragCrop(new PixelRect(0, 0, info.Width, info.Height));
    }

    /// <summary>Shapes follow from the crop the user chose, so trying several does not shrink it step by step.</summary>
    private void SetAspect(CropAspect aspect)
    {
        _canvas!.Aspect = aspect;
        ClipInfo info = _info!;
        SetCrop(CropMath.Reshape(_cropBeforeShape, CropMath.Ratio(aspect, info.Width, info.Height), info.Width, info.Height));
    }

    #endregion

    #region Playback

    private void TogglePlay()
    {
        if (_playing)
            Pause();
        else
            Play();
    }

    private void Play()
    {
        if (!CanEdit || _video is null)
            return;

        ClipState state = _history!.Current;
        _playing = true;
        _playingState = state;
        _frame = PlaybackSchedule.StartFrame(_frame, state);
        _playback = _video.Play(_frame, state.End, !state.Mute);
        UpdateControls();
    }

    private void Pause()
    {
        if (!_playing)
            return;

        _playing = false;
        _video!.Show(_frame);
        UpdateControls();
    }

    /// <summary>Pauses at a frame, which may be outside the trimmed range.</summary>
    private void ShowFrame(long frame)
    {
        if (_history is null || _release is not null)
            return;

        bool wasPlaying = _playing;
        _playing = false;
        _frame = Math.Clamp(frame, 0, _frames.Count - 1);
        _video?.Show(_frame);
        if (wasPlaying)
            UpdateControls();
        else
            UpdatePosition();
    }

    private void Step(long frames)
    {
        if (CanEdit)
            ShowFrame(_frame + frames);
    }

    private void OnShown(int playback, long frame)
    {
        if (!_playing || playback != _playback)
            return;

        _frame = frame;
        UpdatePosition();
    }

    private void OnEnded(int playback)
    {
        if (!_playing || playback != _playback)
            return;

        _playing = false;
        UpdateControls();
    }

    private void OnBackgroundFailure(Exception exception)
    {
        if (_release is not null)
            return;

        ShowMessage(exception.Message);

        // A broken file or device fails on every request; once is enough for the log.
        if (exception.Message != _lastFailure)
            _onError(exception);
        _lastFailure = exception.Message;
    }

    #endregion

    #region Previews

    private void FindPeak()
    {
        if (_analyzer is null || _info is not { IsHdr: true })
            return;

        ClipState state = _history!.Current;
        if ((state.Start, state.End) == _peakRange)
            return;

        _peakRange = (state.Start, state.End);
        _analyzer.FindPeak(_frames.TimeOf(state.Start), _frames.TimeOf(state.End));
    }

    private void LoadPictures()
    {
        TimelineGeometry geometry = Strip.Geometry;
        var height = (int)Math.Ceiling(Strip.PictureHeight * VisualTreeHelper.GetDpi(this).DpiScaleY);
        if (_analyzer is null || _release is not null || Strip.ActualWidth <= 0 || height <= 0)
            return;

        int count = geometry.ThumbnailCount;
        if ((count, height) == _pictureLayout)
            return;

        _pictureLayout = (count, height);
        TimeSpan[] times = [.. Enumerable.Range(0, count).Select(i => _frames.SeekTime(geometry.ThumbnailFrame(i, count, _frames.FramesPerSecond)))];
        Strip.ResetPictures(count);
        _analyzer.LoadThumbnails(++_pictureRequest, times, height);
    }

    private void OnPictureReady(int request, int index, BitmapSource picture)
    {
        if (request == _pictureRequest)
            Strip.SetPicture(index, picture);
    }

    #endregion

    #region Export

    private void SetPresets(IReadOnlyList<ExportPreset> presets, string? selected)
    {
        _updating = true;
        _presets = presets.Count > 0 ? presets : ExportPreset.Defaults;
        PresetBox.ItemsSource = _presets.Select(p => p.Name).ToList();
        PresetBox.SelectedIndex = Math.Max(_presets.Select(p => p.Name).ToList().IndexOf(selected ?? ""), 0);
        _updating = false;
    }

    private void EditPresets()
    {
        if (IsExporting || _release is not null)
            return;

        Pause();
        if (PresetEditor.Edit(this, _presets, SelectedPreset.Name) is not { } changed)
            return;

        SetPresets(changed.Presets, changed.Selected);
        SavePresets(changed.Selected);
        UpdateControls();
    }

    private void SavePresets(string selected)
    {
        try
        {
            _host.SavePresets(_presets, selected);
        }
        catch (Exception exception)
        {
            // Not being able to remember presets must not stop an export.
            _onError(exception);
            ShowMessage($"The presets could not be saved. {exception.Message}");
        }
    }

    private void Export(bool copy)
    {
        if (CanEdit && _export.IsCompleted)
            _export = ExportAsync(copy);
    }

    /// <returns>Whether there is an exported file now, copied if asked for.</returns>
    private async Task<bool> ExportAsync(bool copy)
    {
        ApplyCrop();
        Pause();
        ClipEdit edit = _history!.Current.ToEdit(_frames, _curve);
        ExportPreset preset = SelectedPreset;
        ShowMessage("");

        if (copy && _exports.Find(edit, preset) is { } existing)
            return Copy(existing, new FileInfo(existing).Length);

        string target;
        long bytes;
        using var cancel = new CancellationTokenSource();
        _exportCancel = cancel;
        try
        {
            ShowProgress(0);
            UpdateControls();
            SavePresets(preset.Name);
            target = _host.ChooseExportFile();
            var progress = new Progress<double>(value =>
            {
                if (_exportCancel == cancel)
                    ShowProgress(value);
            });
            bytes = await ClipExporter.ExportAsync(_host.File, target, _host.SdrWhiteNits, edit, preset, progress, cancel.Token);
            _exports.Add(edit, preset, target);
            _exportedFile = target;
            _host.SetExported(target);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            ShowMessage("Export cancelled.");
            return false;
        }
        catch (Exception exception)
        {
            _onError(exception);
            ShowMessage($"Export failed. {exception.Message}");
            return false;
        }
        finally
        {
            _exportCancel = null;
            UpdateControls();
        }

        if (copy)
            return Copy(target, bytes);

        ShowMessage($"Saved {ClipText.FileSize(bytes)}", showFile: true);
        return true;
    }

    private bool Copy(string file, long bytes)
    {
        _exportedFile = file;
        try
        {
            _host.CopyFile(file);
        }
        catch (Exception exception)
        {
            _onError(exception);
            ShowMessage($"The clip is saved, but copying it failed. {exception.Message}", showFile: true);
            return false;
        }

        ShowMessage($"Copied {ClipText.FileSize(bytes)}", showFile: true);
        return true;
    }

    private void ShowProgress(double value)
    {
        Progress.Value = value;
        ProgressText.Text = $"Exporting… {value:P0}";
    }

    private async Task EditFrameAsync()
    {
        if (!CanEdit || _video is null || _copyingFrame)
            return;

        ApplyCrop();
        Pause();
        _copyingFrame = true;
        UpdateControls();
        try
        {
            LinearImage frame = await _video.CopyFrameAsync(_frame, _history!.Current.Crop);
            await _host.EditFrameAsync(frame);
        }
        catch (OperationCanceledException)
        {
            // The window was closed meanwhile.
        }
        catch (Exception exception)
        {
            _onError(exception);
            ShowMessage($"The frame could not be opened. {exception.Message}");
        }
        finally
        {
            _copyingFrame = false;
            UpdateControls();
        }
    }

    #endregion

    #region Keyboard

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        ModifierKeys modifiers = Keyboard.Modifiers;
        if (modifiers.HasFlag(ModifierKeys.Alt))
            return;

        bool shift = modifiers.HasFlag(ModifierKeys.Shift);
        e.Handled = modifiers.HasFlag(ModifierKeys.Control) ? RunShortcut(key, shift) : RunKey(key, shift);
    }

    private bool RunShortcut(Key key, bool shift)
    {
        switch (key)
        {
            case Key.Z when shift:
            case Key.Y:
                Redo();
                break;
            case Key.Z:
                Undo();
                break;
            case Key.S:
                Export(copy: false);
                break;
            case Key.C:
                Export(copy: true);
                break;
            case Key.D0 or Key.NumPad0:
                _canvas?.Fit();
                break;
            case Key.D1 or Key.NumPad1:
                _canvas?.ZoomTo(1);
                break;
            case Key.OemPlus or Key.Add:
                _canvas?.ZoomTo(_canvas.View.Zoom * 1.25f);
                break;
            case Key.OemMinus or Key.Subtract:
                _canvas?.ZoomTo(_canvas.View.Zoom / 1.25f);
                break;
            default:
                return false;
        }

        return true;
    }

    private bool RunKey(Key key, bool shift)
    {
        switch (key)
        {
            case Key.Space:
                TogglePlay();
                break;
            case Key.Left:
                Step(shift ? -_frames.FramesPerSecond : -1);
                break;
            case Key.Right:
                Step(shift ? _frames.FramesPerSecond : 1);
                break;
            case Key.Home:
                if (CanEdit)
                    ShowFrame(_history!.Current.Start);
                break;
            case Key.End:
                if (CanEdit)
                    ShowFrame(_history!.Current.End - 1);
                break;
            case Key.I:
                Edit(state => state.StartingAt(_frame, _frames.Count));
                break;
            case Key.O:
                Edit(state => state.EndingAfter(_frame));
                break;
            case Key.C:
                ToggleCrop();
                break;
            case Key.Enter when _cropping:
                ApplyCrop();
                break;
            case Key.Escape when _cropping:
                CancelCrop();
                break;
            default:
                return false;
        }

        return true;
    }

    #endregion

    #region Monitor

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);

        // The brightness of SDR white can be changed in Windows settings at any time.
        if (IsLoaded)
            UpdateMonitor();
    }

    protected override void OnLocationChanged(EventArgs e)
    {
        base.OnLocationChanged(e);
        if (IsLoaded && MonitorFromWindow(new WindowInteropHelper(this).Handle, NearestMonitor) != _monitor)
            UpdateMonitor();
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        if (_canvas is not null)
            _canvas.Scale = (float)newDpi.DpiScaleX;
        _pictureTimer.Stop();
        _pictureTimer.Start();
    }

    private void UpdateMonitor()
    {
        _monitor = MonitorFromWindow(new WindowInteropHelper(this).Handle, NearestMonitor);
        if (_canvas is null)
            return;

        _onHdrMonitor = _canvas.UpdateMonitor();
        UpdateControls();
    }

    #endregion

    #region Closing

    /// <summary>Closes the window after asking about a clip that was not exported. Returns false if it stays open.</summary>
    internal Task<bool> TryCloseAsync()
    {
        if (_closing.IsCompleted)
            _closing = CloseAfterAskingAsync();
        return _closing;
    }

    private async Task<bool> CloseAfterAskingAsync()
    {
        if (_release is not null)
        {
            await _release;
            return true;
        }

        if (IsExporting)
        {
            if (ChoiceDialog.Ask(this, "Stop the export and close?", null, preferred: 1, "Stop export", "Cancel") != 0)
                return false;

            _exportCancel?.Cancel();
            await _export;
        }

        // A recording that cannot be opened stays, unless the user chose to delete it.
        bool keep = _openFailed;
        if (!_openFailed && _exports.IsEmpty && !_host.IsExported)
        {
            Pause();
            string[] choices = _history is null
                ? ["Delete recording", "Keep for later", "Cancel"]
                : ["Save", "Delete recording", "Keep for later", "Cancel"];
            int answer = ChoiceDialog.Ask(this, "This recording has not been saved", null, preferred: _history is null ? 1 : 0, choices);
            switch (answer < 0 ? "Cancel" : choices[answer])
            {
                case "Save":
                    Export(copy: false);
                    if (!await _export)
                        return false;
                    break;
                case "Delete recording":
                    break;
                case "Keep for later":
                    keep = true;
                    break;
                default:
                    return false;
            }
        }

        await ReleaseAsync(keep);
        return true;
    }

    /// <summary>Releases the file and the GPU, closes the window, and tells the host. Happens once.</summary>
    private Task ReleaseAsync(bool keep) => _release ??= ReleaseAndCloseAsync(keep);

    private async Task ReleaseAndCloseAsync(bool keep)
    {
        // Lets the caller store the task first, so nothing below starts a second release.
        await Dispatcher.Yield();

        // Gone at once for the user; stopping the threads can take a moment.
        CropBar.IsOpen = false;
        Hide();
        _pictureTimer.Stop();
        _exportCancel?.Cancel();
        await _export;
        if (_analyzer is not null)
            await _analyzer.StopAsync();
        if (_video is not null)
            await _video.StopAsync();

        _closeConfirmed = true;
        Close();
        _canvas?.Dispose();
        try
        {
            _host.Closed(keep);
        }
        catch (Exception exception)
        {
            _onError(exception);
        }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_closeConfirmed)
            return;

        // Releasing the file is asynchronous, so the window stays open now and closes itself afterwards.
        e.Cancel = true;
        if (_release is null)
            Dispatcher.BeginInvoke(() => RunAsync(TryCloseAsync));
    }

    /// <summary>Runs an operation nobody else observes and shows its error.</summary>
    private async Task RunAsync(Func<Task> operation)
    {
        try
        {
            await operation();
        }
        catch (Exception exception)
        {
            _onError(exception);
            ShowMessage(exception.Message);
        }
    }

    #endregion

    #region Native declarations

    private const nint NotTopmost = -2;
    private const uint NoSize = 0x0001;
    private const uint NoMove = 0x0002;
    private const uint NoZOrder = 0x0004;
    private const uint NoActivate = 0x0010;
    private const uint NearestMonitor = 2;

    [DllImport("user32.dll")]
    private static extern nint MonitorFromWindow(nint window, uint flags);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    #endregion
}
