using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using Nitpick.Editor.Clips;
using Nitpick.Recording;
using Brush = System.Windows.Media.Brush;
using Button = System.Windows.Controls.Button;
using CheckBox = System.Windows.Controls.CheckBox;
using ComboBox = System.Windows.Controls.ComboBox;
using ContextMenu = System.Windows.Controls.ContextMenu;
using MenuItem = System.Windows.Controls.MenuItem;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;
using TextBox = System.Windows.Controls.TextBox;

namespace Nitpick.App;

/// <summary>Edits the settings. Every change is saved and applied at once. Belongs to the editor thread.</summary>
internal sealed partial class SettingsWindow : Window
{
    private static SettingsWindow? _open;
    private static int _lastPage;

    private readonly SettingsService _service;
    private readonly GameLibrary _games = new();

    /// <summary>Shows the current settings in every control.</summary>
    private readonly List<Action<AppSettings>> _refresh = [];
    private bool _refreshing;

    private SettingsWindow(SettingsService service, UpdateService updates)
    {
        _service = service;
        InitializeComponent();
        Pages.SelectedIndex = _lastPage;
        Pages.SelectionChanged += (_, _) => _lastPage = Pages.SelectedIndex;

        ConnectFolder(FolderBox, BrowseButton, FolderOpenButton, s => s.Folder, (s, value) => s with { Folder = value });
        ConnectFolder(
            VideoFolderBox, VideoBrowseButton, VideoFolderOpenButton,
            s => s.Recording.Folder, SetRecording<string>((r, value) => r with { Folder = value }));
        ConnectText(PatternBox, s => s.FileNamePattern, (s, value) => s with { FileNamePattern = value });
        PatternBox.TextChanged += (_, _) => ShowPatternExample();
        ConnectCheck(SaveBox, s => s.SaveAutomatically, (s, value) => s with { SaveAutomatically = value });
        ConnectList(FormatBox, s => s.SdrFormat, (s, value) => s with { SdrFormat = value }, Enum.Parse<SdrFormat>);
        ConnectList(PqBox, s => s.PqFiles, (s, value) => s with { PqFiles = value }, Enum.Parse<PqMode>);
        ConnectList(DesktopCurveBox, s => s.DesktopCurve, (s, value) => s with { DesktopCurve = value }, Enum.Parse<Imaging.ToneCurve>);
        ConnectList(GameCurveBox, s => s.GameCurve, (s, value) => s with { GameCurve = value }, Enum.Parse<Imaging.ToneCurve>);
        ConnectList(DelayBox, s => s.DelaySeconds, (s, value) => s with { DelaySeconds = value }, ParseNumber);
        ConnectList(GameKeyBox, s => s.FullScreenInGames, (s, value) => s with { FullScreenInGames = value }, bool.Parse);
        _refresh.Add(settings =>
        {
            CaptureRow.Description = settings.FullScreenInGames ? Strings.InGamesScreen : null;
            AlternateRow.Description = settings.FullScreenInGames ? Strings.InGamesRegion : null;
        });
        ConnectCheck(SubfoldersBox, s => s.GameSubfolders, (s, value) => s with { GameSubfolders = value });
        ConnectCheck(SoundBox, s => s.PlaySound, (s, value) => s with { PlaySound = value });
        ConnectCheck(NotificationBox, s => s.ShowNotification, (s, value) => s with { ShowNotification = value });
        ConnectCheck(CursorBox, s => s.IncludeCursor, (s, value) => s with { IncludeCursor = value });
        ConnectCheck(OpenEditorBox, s => s.OpenEditor, (s, value) => s with { OpenEditor = value });
        ConnectCheck(OpenEditorInGamesBox, s => s.OpenEditorInGames, (s, value) => s with { OpenEditorInGames = value });
        ConnectCheck(AskBeforeDeletingBox, s => s.AskBeforeDeleting, (s, value) => s with { AskBeforeDeleting = value });
        _refresh.Add(settings => OpenEditorInGamesRow.IsEnabled = settings.OpenEditor);
        _refresh.Add(settings => ShowGames(settings.Games));
        AddGameButton.Click += (_, _) => ShowAddGameMenu();
        ConnectHotkey(CaptureKey, CaptureClear, h => h.Capture, (h, value) => h with { Capture = value });
        ConnectHotkey(AlternateKey, AlternateClear, h => h.AlternateCapture, (h, value) => h with { AlternateCapture = value });
        ConnectHotkey(WindowKey, WindowClear, h => h.ActiveWindow, (h, value) => h with { ActiveWindow = value });
        ConnectHotkey(RepeatKey, RepeatClear, h => h.RepeatRegion, (h, value) => h with { RepeatRegion = value });
        ConnectHotkey(EditKey, EditClear, h => h.EditLast, (h, value) => h with { EditLast = value });
        ConnectHotkey(RecordKey, RecordClear, h => h.Record, (h, value) => h with { Record = value });
        ConnectHotkey(HindsightKey, HindsightClear, h => h.SaveHindsight, (h, value) => h with { SaveHindsight = value });
        ConnectList(FrameRateBox, s => s.Recording.FramesPerSecond, SetRecording<int>((r, value) => r with { FramesPerSecond = value }), ParseNumber);
        ConnectList(MaxMinutesBox, s => s.Recording.MaxMinutes, SetRecording<int>((r, value) => r with { MaxMinutes = value }), ParseNumber);
        ConnectList(RecordingSoundBox, s => s.Recording.Sound, SetRecording<SoundSource>((r, value) => r with { Sound = value }), Enum.Parse<SoundSource>);
        ConnectCheck(TimerInGamesBox, s => s.Recording.TimerInGames, SetRecording<bool>((r, value) => r with { TimerInGames = value }));
        ConnectCheck(HindsightBox, s => s.Hindsight.Automatic, SetHindsight<bool>((h, value) => h with { Automatic = value }));
        ConnectList(HindsightLengthBox, s => s.Hindsight.Seconds, SetHindsight<int>((h, value) => h with { Seconds = value }), ParseNumber);
        ConnectCheck(HindsightMessagesBox, s => s.Hindsight.Messages, SetHindsight<bool>((h, value) => h with { Messages = value }));
        _refresh.Add(_ => HindsightRow.Description = OtherReplay.Find() is { } other
            ? Strings.FormatHindsightAutomaticPaused(other)
            : Strings.HindsightAutomaticHint);
        PresetsButton.Click += (_, _) => EditPresets();
        ConnectCheck(MicrophoneBox, s => s.Recording.Microphone, SetRecording<bool>((r, value) => r with { Microphone = value }));
        ConnectCheck(RecordingCursorBox, s => s.Recording.IncludeCursor, SetRecording<bool>((r, value) => r with { IncludeCursor = value }));

        _refresh.Add(_ => PrintScreenBox.IsChecked = !PrintScreenKey.OpensSnippingTool);
        ConnectClick(PrintScreenBox, value => _service.UsePrintScreenAsync(forNitpick: value));
        HelperRow.IsEnabled = HotkeyHelper.IsAvailable;
        HelperRow.Description = HotkeyHelper.IsAvailable
            ? HotkeyHelper.IsOutdated
                ? Strings.HelperOutdatedHint
                : Strings.HelperHint
            : Strings.HelperUnavailableHint;
        _refresh.Add(_ => HelperBox.IsChecked = HotkeyHelper.IsInstalled);
        ConnectClick(HelperBox, HotkeyHelper.InstallAsync);
        _refresh.Add(_ => AutostartBox.IsChecked = Autostart.IsOn);
        ConnectClick(AutostartBox, value =>
        {
            Autostart.IsOn = value;
            return Task.FromResult<string?>(null);
        });

        ConnectList(LanguageBox, s => s.Language, (s, value) => s with { Language = value }, tag => tag);
        _refresh.Add(settings => LanguageRow.Description = settings.Language == UiLanguage.Current ? null : Strings.LanguageRestart);
        ConnectList(UpdateBox, s => s.Updates, (s, value) => s with { Updates = value }, Enum.Parse<UpdateMode>);
        UpdateRow.IsEnabled = updates.IsAvailable;
        UpdateRow.Description = updates.IsAvailable
            ? Strings.FormatCurrentVersion(UpdateService.Version)
            : Strings.FormatCurrentVersionCannotUpdate(UpdateService.Version);
        _refresh.Add(_ => ShowNewVersion(updates));
        UpdateButton.Click += async (_, _) => await UpdateAsync(updates);

        ConnectText(SoundPathBox, s => s.SoundFile, SetSound);
        _refresh.Add(settings => SoundRow.IsEnabled = settings.PlaySound);
        SoundPlayButton.Click += (_, _) => PlaySound();
        SoundBrowseButton.Click += (_, _) => BrowseSound();
        FileButton.Click += (_, _) => Shell.Open(AppPaths.Settings);
        Activated += (_, _) => Refresh();
        Refresh();
        ShowStatus(null);
    }

    /// <summary>Shows the window, or brings it to the front.</summary>
    internal static void Open(SettingsService service, UpdateService updates)
    {
        if (_open is null)
        {
            _open = new SettingsWindow(service, updates);
            _open.Closed += (_, _) => _open = null;
            _open.Show();
        }

        if (_open.WindowState == WindowState.Minimized)
            _open.WindowState = WindowState.Normal;
        _open.Activate();
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        base.OnClosing(e);

        // Text is saved when its box loses focus, which closing alone does not cause.
        Keyboard.ClearFocus();
    }

    #region Updates

    /// <summary>Looks for a new version, or installs it if one is known.</summary>
    private async Task UpdateAsync(UpdateService updates)
    {
        bool install = updates.NewVersion is not null;
        UpdateButton.IsEnabled = false;
        UpdateRow.Description = install ? Strings.Updating : Strings.Checking;
        string? problem = await (install ? updates.InstallNowAsync() : updates.CheckNowAsync());
        UpdateButton.IsEnabled = true;

        UpdateRow.Description = Strings.FormatCheckFoundNothing(UpdateService.Version);
        ShowNewVersion(updates);
        if (problem is not null)
            UpdateRow.Description = problem;
    }

    /// <summary>Offers a version that was found here or in the background.</summary>
    private void ShowNewVersion(UpdateService updates)
    {
        // While the button is disabled, the row shows what is going on.
        if (!UpdateButton.IsEnabled || updates.NewVersion is not { } version)
            return;

        UpdateButton.Content = Strings.FormatUpdateTo(version);
        UpdateRow.Description = Strings.FormatCheckFoundVersion(version);
    }

    #endregion

    #region Controls

    private static Func<AppSettings, T, AppSettings> SetRecording<T>(Func<RecordingSettings, T, RecordingSettings> set) =>
        (settings, value) => settings with { Recording = set(settings.Recording, value) };

    private static Func<AppSettings, T, AppSettings> SetHindsight<T>(Func<HindsightSettings, T, HindsightSettings> set) =>
        (settings, value) => settings with { Hindsight = set(settings.Hindsight, value) };

    private static int ParseNumber(string text) => int.Parse(text, CultureInfo.InvariantCulture);

    private void ConnectText(TextBox box, Func<AppSettings, string> get, Func<AppSettings, string, AppSettings> set)
    {
        // Reactivating the window must not overwrite text that is being typed.
        _refresh.Add(settings =>
        {
            if (!box.IsKeyboardFocused)
                box.Text = get(settings);
        });
        box.LostKeyboardFocus += (_, _) =>
        {
            string value = box.Text.Trim();
            if (value != get(_service.Current))
                Change(settings => set(settings, value));
        };
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
                Keyboard.ClearFocus();
        };
    }

    private void ConnectFolder(
        TextBox box, Button browse, Button open, Func<AppSettings, string> get, Func<AppSettings, string, AppSettings> set)
    {
        ConnectText(box, get, set);
        browse.Click += (_, _) =>
        {
            string folder = Environment.ExpandEnvironmentVariables(get(_service.Current));
            var dialog = new OpenFolderDialog { Title = Strings.ChooseFolder };
            if (Directory.Exists(folder))
                dialog.InitialDirectory = folder;
            if (dialog.ShowDialog(this) != true)
                return;

            string chosen = dialog.FolderName;
            Change(settings => set(settings, chosen));
        };
        open.Click += (_, _) =>
        {
            try
            {
                // Uses the text box, because a folder typed just before the click is not in the settings yet.
                Shell.OpenFolder(box.Text);
                ShowStatus(null);
            }
            catch (Exception exception)
            {
                ShowStatus(exception.Message);
            }
        };
    }

    private void ConnectCheck(CheckBox box, Func<AppSettings, bool> get, Func<AppSettings, bool, AppSettings> set)
    {
        _refresh.Add(settings => box.IsChecked = get(settings));
        ConnectClick(box, value => _service.ChangeAsync(settings => set(settings, value)));
    }

    private void ConnectClick(CheckBox box, Func<bool, Task<string?>> change)
    {
        box.Checked += (_, _) => Run(() => change(true));
        box.Unchecked += (_, _) => Run(() => change(false));
    }

    private void ConnectList<T>(ComboBox box, Func<AppSettings, T> get, Func<AppSettings, T, AppSettings> set, Func<string, T> parse)
        where T : notnull
    {
        _refresh.Add(settings =>
        {
            string tag = Convert.ToString(get(settings), CultureInfo.InvariantCulture)!;
            ComboBoxItem? item = box.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == tag);
            if (item is null)
            {
                // The settings file allows values the list does not offer.
                item = new ComboBoxItem { Tag = tag, Content = tag };
                box.Items.Add(item);
            }

            box.SelectedItem = item;
        });
        box.SelectionChanged += (_, _) =>
        {
            if (_refreshing || box.SelectedItem is not ComboBoxItem item)
                return;

            // Read here, because the change runs on another thread, which must not touch controls.
            T value = parse((string)item.Tag);
            Change(settings => set(settings, value));
        };
    }

    private void ConnectHotkey(
        HotkeyBox box, Button clear, Func<HotkeySettings, string> get, Func<HotkeySettings, string, HotkeySettings> set)
    {
        _refresh.Add(settings =>
        {
            box.Hotkey = get(settings.Hotkeys);
            clear.Visibility = box.Hotkey.Length == 0 ? Visibility.Hidden : Visibility.Visible;
        });
        box.RecordingChanged += recording => Run(() => _service.PauseHotkeysAsync(recording));
        box.Rejected += ShowStatus;
        box.Recorded += Save;
        clear.Click += (_, _) => Save("");

        void Save(string value) => Change(settings => settings with { Hotkeys = set(settings.Hotkeys, value) });
    }

    private void EditPresets()
    {
        RecordingSettings recording = _service.Current.Recording;
        if (PresetEditor.Edit(this, recording.OfferedPresets, recording.LastPreset) is { } changed)
            Change(settings => settings with { Recording = settings.Recording.WithPresets(changed.Presets, changed.Selected) });
    }

    private static AppSettings SetSound(AppSettings settings, string file)
    {
        if (file.Length == 0)
            file = new AppSettings().SoundFile;
        return File.Exists(AppPaths.Resolve(file))
            ? settings with { SoundFile = file }
            : throw new FormatException(Strings.FormatFileDoesNotExist(file));
    }

    private void BrowseSound()
    {
        var dialog = new OpenFileDialog
        {
            Title = Strings.ChooseSound,
            Filter = $"{Strings.WavFiles}|*.wav",
            InitialDirectory = Path.GetDirectoryName(AppPaths.Resolve(_service.Current.SoundFile)),
        };
        if (dialog.ShowDialog(this) != true)
            return;

        string chosen = dialog.FileName;
        Change(settings => SetSound(settings, chosen));
    }

    private void PlaySound()
    {
        try
        {
            CaptureSound.Play(_service.Current.SoundFile);
            ShowStatus(null);
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException)
        {
            ShowStatus(exception.Message);
        }
    }

    private void ShowPatternExample()
    {
        try
        {
            string extension = _service.Current.SdrFormat == SdrFormat.Jpg ? ".jpg" : ".png";
            PatternExample.Text = CaptureFileNames.CreateName(PatternBox.Text.Trim(), DateTime.Now) + extension;
        }
        catch (FormatException)
        {
            PatternExample.Text = Strings.InvalidPattern;
        }
    }

    #endregion

    #region Games

    private void ShowGames(IReadOnlyList<GameOverride> games)
    {
        // Existing rows are kept, because replacing them would close a list the user has just opened.
        if (!GameRows.Children.Cast<GameRow>().Select(r => r.Path).SequenceEqual(games.Select(g => g.Path)))
        {
            GameRows.Children.Clear();
            foreach (GameOverride game in games)
                GameRows.Children.Add(CreateRow(game.Path));
        }

        foreach ((GameRow row, GameOverride game) in GameRows.Children.Cast<GameRow>().Zip(games))
            row.Show(game);
    }

    private GameRow CreateRow(string path)
    {
        var row = new GameRow(path, DetectName(path));
        row.Changed += change => Change(settings => settings.ChangeGame(path, change));
        row.Removed += () => Change(settings => settings.RemoveGame(path));
        return row;
    }

    /// <summary>A broken launcher file must not keep the window from opening.</summary>
    private string DetectName(string path)
    {
        try
        {
            return _games.DetectName(path);
        }
        catch (Exception exception)
        {
            Log.Write($"Game detection failed for {path}: {exception}");
            return Path.GetFileNameWithoutExtension(path);
        }
    }

    private void ShowAddGameMenu()
    {
        var menu = new ContextMenu { PlacementTarget = AddGameButton, Resources = Resources };
        foreach (RunningApp app in RunningApp.List().Where(a => !_service.Current.Games.Any(g => g.Matches(a.Executable))))
            Add(app.Title, Path.GetFileName(app.Executable), () => Change(settings => settings.AddGame(app.Executable)));
        if (menu.Items.Count > 0)
            menu.Items.Add(new Separator());
        Add(Strings.BrowseMore, "", BrowseGame);
        menu.IsOpen = true;

        void Add(string text, string detail, Action action)
        {
            // A text block, because a plain header would treat underscores as keyboard shortcuts.
            var header = new TextBlock { Text = text, MaxWidth = 320, TextTrimming = TextTrimming.CharacterEllipsis };
            var item = new MenuItem { Header = header, InputGestureText = detail };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
    }

    private void BrowseGame()
    {
        var dialog = new OpenFileDialog { Title = Strings.ChooseGame, Filter = $"{Strings.Programs}|*.exe" };
        if (dialog.ShowDialog(this) != true)
            return;

        string chosen = dialog.FileName;
        Change(settings => settings.AddGame(chosen));
    }

    #endregion

    #region Changes

    private void Change(Func<AppSettings, AppSettings> change) => Run(() => _service.ChangeAsync(change));

    /// <summary>Runs a change made by the user and shows how it went.</summary>
    private async void Run(Func<Task<string?>> change)
    {
        if (_refreshing)
            return;

        try
        {
            ShowStatus(await change());
        }
        catch (Exception exception)
        {
            Log.Write($"Changing settings failed: {exception}");
            ShowStatus(exception.Message);
        }

        // Shows what is in effect, which differs from the input if the change was refused.
        Refresh();
    }

    private void Refresh()
    {
        _refreshing = true;
        foreach (Action<AppSettings> refresh in _refresh)
            refresh(_service.Current);
        ShowPatternExample();
        _refreshing = false;
    }

    private void ShowStatus(string? problem)
    {
        Status.Text = problem ?? Strings.ChangesAreSaved;
        Status.Foreground = problem is null ? (Brush)FindResource("MutedBrush") : System.Windows.Media.Brushes.Orange;
    }

    #endregion
}
