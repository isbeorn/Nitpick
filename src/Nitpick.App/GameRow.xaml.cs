using System.Windows.Controls;
using System.Windows.Input;
using Nitpick.Imaging;
using UserControl = System.Windows.Controls.UserControl;

namespace Nitpick.App;

/// <summary>Edits the settings of one game in the settings window.</summary>
internal sealed partial class GameRow : UserControl
{
    private readonly string _detectedName;
    private string _shownName = "";
    private bool _showing;

    /// <param name="path">Full path of the executable.</param>
    /// <param name="detectedName">Shown when the user has not chosen a name.</param>
    internal GameRow(string path, string detectedName)
    {
        _detectedName = detectedName;
        Path = path;
        InitializeComponent();
        PathText.Text = path;
        PathText.ToolTip = path;

        NameBox.LostKeyboardFocus += (_, _) => SaveName();
        NameBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
                Keyboard.ClearFocus();
        };
        GameBox.Checked += (_, _) => SaveIsGame(true);
        GameBox.Unchecked += (_, _) => SaveIsGame(false);
        HindsightBox.Checked += (_, _) => SaveHindsight(true);
        HindsightBox.Unchecked += (_, _) => SaveHindsight(false);
        CurveBox.SelectionChanged += (_, _) =>
        {
            if (_showing || CurveBox.SelectedItem is not ComboBoxItem { Tag: string tag })
                return;

            ToneCurve? curve = tag.Length == 0 ? null : Enum.Parse<ToneCurve>(tag);
            Changed?.Invoke(game => game with { Curve = curve });
        };
        RemoveButton.Click += (_, _) => Removed?.Invoke();
    }

    /// <summary>The user changed something. The change can run on another thread.</summary>
    internal event Action<Func<GameOverride, GameOverride>>? Changed;

    internal event Action? Removed;

    internal string Path { get; }

    internal void Show(GameOverride game)
    {
        _showing = true;
        _shownName = game.Name ?? _detectedName;

        // Reactivating the window must not overwrite text that is being typed.
        if (!NameBox.IsKeyboardFocused)
            NameBox.Text = _shownName;
        string tag = game.Curve?.ToString() ?? "";
        CurveBox.SelectedItem = CurveBox.Items.Cast<ComboBoxItem>().First(i => (string)i.Tag == tag);
        GameBox.IsChecked = game.IsGame;
        HindsightBox.IsChecked = game.Hindsight;
        HindsightBox.IsEnabled = game.IsGame;
        NameBox.IsEnabled = game.IsGame;
        CurveBox.IsEnabled = game.IsGame;
        _showing = false;
    }

    private void SaveIsGame(bool isGame)
    {
        if (!_showing)
            Changed?.Invoke(game => game with { IsGame = isGame });
    }

    private void SaveHindsight(bool isOn)
    {
        if (!_showing)
            Changed?.Invoke(game => game with { Hindsight = isOn });
    }

    private void SaveName()
    {
        string name = NameBox.Text.Trim();
        if (name == _shownName)
            return;

        // Null keeps following the detected name.
        string? chosen = name.Length == 0 || name == _detectedName ? null : name;
        Changed?.Invoke(game => game with { Name = chosen });
    }
}
