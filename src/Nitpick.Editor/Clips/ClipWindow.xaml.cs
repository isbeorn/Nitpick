using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using Nitpick.Editor.Ui;
using Nitpick.Imaging;

namespace Nitpick.Editor.Clips;

/// <summary>
/// The clip editor: a tab for each recording that waits to be exported. Closing a tab deletes its original. Closing the
/// window only hides it, so recordings that were not exported come back with their edits.
/// </summary>
internal sealed partial class ClipWindow : Window
{
    private const double WidestTab = 210;
    private const double NarrowestTab = 130;

    private static readonly DependencyProperty TabWidthProperty =
        DependencyProperty.Register(nameof(TabWidth), typeof(double), typeof(ClipWindow), new PropertyMetadata(WidestTab));

    private readonly Action<Exception> _onError;
    private readonly ObservableCollection<ClipTab> _tabs = [];

    /// <summary>Tabs that are gone for the user but still release their files.</summary>
    private readonly List<Task> _releases = [];
    private ClipTab? _shown;
    private Task<bool> _closing = Task.FromResult(true);

    internal ClipWindow(Action<Exception> onError)
    {
        _onError = onError;
        InitializeComponent();
        Title = "Nitpick";
        Tabs.ItemsSource = _tabs;
        Tabs.SelectionChanged += (_, _) => ShowSelected();
        Tabs.SizeChanged += (_, _) => UpdateTabWidth();
        Tabs.PreviewMouseWheel += (_, e) =>
        {
            var scroller = (ScrollViewer)Tabs.Template.FindName("Scroller", Tabs);
            scroller.ScrollToHorizontalOffset(scroller.HorizontalOffset - e.Delta);
            e.Handled = true;
        };
        Tabs.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((_, e) =>
        {
            if (e.OriginalSource is Button { Tag: ClipTab tab })
                Run(() => CloseTabAsync(tab));
        }));
        Tabs.MouseUp += (_, e) =>
        {
            if (e.ChangedButton == MouseButton.Middle && e.OriginalSource is FrameworkElement { DataContext: ClipTab tab })
                Run(() => CloseTabAsync(tab));
        };
    }

    /// <summary>Tabs share the width of the window until they get too narrow. Then they scroll.</summary>
    public double TabWidth
    {
        get => (double)GetValue(TabWidthProperty);
        private set => SetValue(TabWidthProperty, value);
    }

    /// <summary>Whether the window is about to be gone for good and cannot take new tabs.</summary>
    internal bool IsFinished { get; private set; }

    internal bool HasUnsavedEdits => _tabs.Any(tab => tab.View is { HasUnsavedEdits: true });

    private ClipTab? Selected
    {
        get => (ClipTab?)Tabs.SelectedItem;
        set => Tabs.SelectedItem = value;
    }

    #region Tabs

    /// <summary>Shows the window with a tab for each recording. Keeps the tabs it already has.</summary>
    /// <param name="selected">The recording to show, or null for the current one, or the newest if the window was hidden.</param>
    internal void Open(IReadOnlyList<IClipHost> clips, IClipHost? selected)
    {
        foreach (IClipHost clip in clips)
            Add(clip);
        if (!IsVisible)
        {
            WindowState = WindowState.Normal;
            Place();
            Show();
        }

        Selected = (selected is null ? null : Find(selected)) ?? Selected ?? _tabs.LastOrDefault();
    }

    /// <summary>Adds a tab in the background.</summary>
    internal void Add(IClipHost clip)
    {
        if (Find(clip) is not null)
            return;

        _tabs.Add(new ClipTab(clip));
        UpdateTabWidth();
    }

    /// <summary>Closes a tab without asking, as if the user had deleted the recording.</summary>
    /// <returns>Whether there was such a tab.</returns>
    internal bool Remove(IClipHost clip)
    {
        if (Find(clip) is not { } tab)
            return false;

        Remove(tab);
        return true;
    }

    private ClipTab? Find(IClipHost clip) => _tabs.FirstOrDefault(tab => tab.Host == clip);

    private void UpdateTabWidth()
    {
        const double margins = 12;
        if (_tabs.Count > 0 && Tabs.ActualWidth > 0)
            TabWidth = Math.Clamp(Math.Floor((Tabs.ActualWidth - margins) / _tabs.Count), NarrowestTab, WidestTab);
    }

    private void ShowSelected()
    {
        ClipTab? tab = Selected;
        if (tab == _shown)
            return;

        // Ctrl+click on a tab deselects it.
        if (tab is null && IsVisible && _shown is not null && _tabs.Contains(_shown))
        {
            Selected = _shown;
            return;
        }

        _shown?.View?.SetActive(false);
        _shown = tab;
        UpdateTitle();
        if (tab is null)
            return;

        if (tab.View is null)
        {
            var view = new ClipView(tab.Host, _onError);
            view.StateChanged += UpdateTitle;
            view.Deleted += () => Remove(tab);
            tab.SetView(view);
            Views.Children.Add(view);
        }

        tab.View!.SetActive(true);
        Tabs.ScrollIntoView(tab);
    }

    private void UpdateTitle() => Title = _shown is null ? "Nitpick" : $"{_shown.Title} - Nitpick";

    private void Select(int step)
    {
        if (_tabs.Count > 0)
            Selected = _tabs[(Tabs.SelectedIndex + step + _tabs.Count) % _tabs.Count];
    }

    private async Task CloseTabAsync(ClipTab tab)
    {
        if (tab.IsClosing)
            return;

        tab.IsClosing = true;
        try
        {
            // The question is about what the user sees.
            if (!tab.IsExported || tab.View is { IsExporting: true })
                Selected = tab;
            if (tab.View is null || await tab.View.MayDiscardAsync())
                Remove(tab);
        }
        finally
        {
            tab.IsClosing = false;
        }
    }

    private void Remove(ClipTab tab)
    {
        int index = _tabs.IndexOf(tab);
        if (index < 0)
            return;

        if (tab == Selected && _tabs.Count > 1)
            Selected = _tabs[index + 1 < _tabs.Count ? index + 1 : index - 1];
        _tabs.RemoveAt(index);
        UpdateTabWidth();
        _releases.Add(ReleaseAsync(tab, discard: true));
        if (_tabs.Count == 0)
            Run(FinishAsync);
    }

    /// <summary>Releases what a removed tab uses, and then lets go of its recording.</summary>
    private async Task ReleaseAsync(ClipTab tab, bool discard)
    {
        try
        {
            if (tab.View is { } view)
            {
                await view.ReleaseAsync();
                Views.Children.Remove(view);
            }

            if (discard)
                tab.Host.Discard();
        }
        catch (Exception exception)
        {
            _onError(exception);
        }
    }

    #endregion

    #region Window

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        ModifierKeys modifiers = Keyboard.Modifiers;
        if (modifiers.HasFlag(ModifierKeys.Alt) || Selected is not { View: { } view } tab)
            return;

        e.Handled = true;
        switch (key)
        {
            case Key.Tab when modifiers.HasFlag(ModifierKeys.Control):
                Select(modifiers.HasFlag(ModifierKeys.Shift) ? -1 : 1);
                break;
            case Key.W when modifiers == ModifierKeys.Control:
                Run(() => CloseTabAsync(tab));
                break;
            default:
                e.Handled = view.RunKey(key, modifiers);
                break;
        }
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        _shown?.View?.UpdateMonitor();
    }

    protected override void OnLocationChanged(EventArgs e)
    {
        base.OnLocationChanged(e);
        _shown?.View?.OnWindowMoved();
    }

    /// <summary>Puts the window on the monitor with the cursor.</summary>
    private void Place()
    {
        (PixelRect area, float scale) = EditorWindow.GetCursorMonitor();
        int width = (int)Math.Min(1280 * scale, area.Width * 0.92f);
        int height = (int)Math.Min(946 * scale, area.Height * 0.92f);

        // Physical placement avoids WPF's conversions between monitors with different scaling. The first call
        // moves the window to its monitor, and the second sizes it with that monitor's scaling active.
        nint window = new WindowInteropHelper(this).EnsureHandle();
        for (int i = 0; i < 2; i++)
            SetWindowPos(window, 0, area.X + (area.Width - width) / 2, area.Y + (area.Height - height) / 2, width, height, NoZOrder | NoActivate);
    }

    #endregion

    #region Closing

    /// <summary>
    /// Closes the window for good. Recordings that were not exported stay available, but their edits are lost, so that is
    /// asked about first. Returns false if the user cancelled.
    /// </summary>
    internal async Task<bool> TryFinishAsync()
    {
        if (HasUnsavedEdits)
        {
            // The window may be hidden.
            Open([], null);
            Activate();
            int answer = ChoiceDialog.Ask(
                this, "Some recordings have edits that were not saved", "The recordings stay available, but trimming and cropping are lost.",
                preferred: 1, "Discard edits", "Cancel");
            if (answer != 0)
                return false;
        }

        if (!await TryHideAsync())
            return false;

        foreach (ClipTab tab in _tabs)
            _releases.Add(ReleaseAsync(tab, discard: false));
        _tabs.Clear();
        await FinishAsync();
        return true;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (IsFinished)
            return;

        // Dialogs cannot open while a window closes.
        e.Cancel = true;
        Dispatcher.BeginInvoke(() => Run(TryHideAsync));
    }

    /// <summary>Hides the window and discards what was exported. Returns false if the user cancelled.</summary>
    private Task<bool> TryHideAsync()
    {
        if (_closing.IsCompleted)
            _closing = HideAfterAskingAsync();
        return _closing;
    }

    private async Task<bool> HideAfterAskingAsync()
    {
        List<ClipView> exporting = [.. _tabs.Select(tab => tab.View).OfType<ClipView>().Where(view => view.IsExporting)];
        if (exporting.Count > 0)
        {
            if (ChoiceDialog.Ask(this, "Stop the export and close?", null, preferred: 1, "Stop export", "Cancel") != 0)
                return false;

            foreach (ClipView view in exporting)
                await view.CancelExportAsync();
        }

        Hide();
        Selected = null;
        foreach (ClipTab tab in _tabs.Where(tab => tab.IsExported).ToList())
            Remove(tab);
        return true;
    }

    private async Task FinishAsync()
    {
        if (IsFinished)
            return;

        IsFinished = true;
        Hide();
        await Task.WhenAll(_releases);
        Close();
    }

    /// <summary>Runs an operation nobody else observes.</summary>
    private async void Run(Func<Task> operation)
    {
        try
        {
            await operation();
        }
        catch (Exception exception)
        {
            _onError(exception);
        }
    }

    #endregion

    #region Native declarations

    private const uint NoZOrder = 0x0004;
    private const uint NoActivate = 0x0010;

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    #endregion
}
