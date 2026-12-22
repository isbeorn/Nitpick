using System.Windows;
using System.Windows.Controls;
using Nitpick.Recording;
using Nitpick.Recording.Clips;

namespace Nitpick.Editor.Clips;

/// <summary>Edits the list of export presets.</summary>
internal sealed partial class PresetDialog : Window
{
    private readonly PresetList _list;
    private readonly List<(string Text, int? ShortSide)> _resolutions =
        [(Strings.Original, null), (Strings.FormatUpToLines(1440), 1440), (Strings.FormatUpToLines(1080), 1080), (Strings.FormatUpToLines(720), 720), (Strings.FormatUpToLines(480), 480)];

    private bool _loading;

    /// <param name="selected">The preset to start with.</param>
    internal PresetDialog(IReadOnlyList<ExportPreset> presets, int selected)
    {
        _list = new PresetList(presets);
        InitializeComponent();

        // A file edited by hand can hold other values, which must survive the dialog.
        foreach (int side in presets.Select(p => p.MaxShortSide).OfType<int>().Distinct())
        {
            if (!_resolutions.Exists(r => r.ShortSide == side))
                _resolutions.Add((Strings.FormatUpToLines(side), side));
        }

        ResolutionBox.ItemsSource = _resolutions.Select(r => r.Text).ToList();

        PresetBox.SelectionChanged += (_, _) => ShowSelected();
        AddButton.Click += (_, _) => Rebuild(_list.Add());
        DuplicateButton.Click += (_, _) => Rebuild(_list.Duplicate(PresetBox.SelectedIndex));
        RemoveButton.Click += (_, _) => Rebuild(_list.Remove(PresetBox.SelectedIndex));
        UpButton.Click += (_, _) => Rebuild(_list.Move(PresetBox.SelectedIndex, -1));
        DownButton.Click += (_, _) => Rebuild(_list.Move(PresetBox.SelectedIndex, 1));
        DefaultsButton.Click += (_, _) =>
        {
            _list.RestoreDefaults();
            Rebuild(0);
        };
        SaveButton.Click += (_, _) => Accept();

        NameBox.TextChanged += (_, _) => Change(draft =>
        {
            draft.Name = NameBox.Text;
            ((ListBoxItem)PresetBox.SelectedItem).Content = NameBox.Text;
        });
        CodecBox.SelectionChanged += (_, _) => Change(draft => draft.Codec = CodecBox.SelectedIndex == 0 ? null : (VideoCodec)(CodecBox.SelectedIndex - 1));
        LimitBox.Checked += (_, _) => Change(draft => draft.HasLimit = true);
        LimitBox.Unchecked += (_, _) => Change(draft => draft.HasLimit = false);
        MegabytesBox.TextChanged += (_, _) => Change(draft => draft.Megabytes = MegabytesBox.Text);
        QualityBox.SelectionChanged += (_, _) => Change(draft => draft.Quality = (ExportQuality)QualityBox.SelectedIndex);
        ResolutionBox.SelectionChanged += (_, _) => Change(draft => draft.MaxShortSide = _resolutions[ResolutionBox.SelectedIndex].ShortSide);
        RateBox.SelectionChanged += (_, _) => Change(draft => draft.MaxFramesPerSecond = RateBox.SelectedIndex == 0 ? 30 : 60);
        HdrBox.Checked += (_, _) => Change(draft => draft.KeepHdr = true);
        HdrBox.Unchecked += (_, _) => Change(draft => draft.KeepHdr = false);

        Rebuild(Math.Clamp(selected, 0, _list.Items.Count - 1));
    }

    /// <summary>The edited presets, after the dialog was saved.</summary>
    internal IReadOnlyList<ExportPreset> Result { get; private set; } = [];

    /// <summary>The position of the preset that was selected when the dialog was saved.</summary>
    internal int ResultSelection { get; private set; }

    private PresetDraft Selected => _list.Items[PresetBox.SelectedIndex];

    private void Rebuild(int select)
    {
        _loading = true;
        PresetBox.Items.Clear();
        foreach (PresetDraft draft in _list.Items)
            PresetBox.Items.Add(new ListBoxItem { Content = draft.Name });
        _loading = false;
        PresetBox.SelectedIndex = select;
        PresetBox.ScrollIntoView(PresetBox.SelectedItem);
    }

    private void ShowSelected()
    {
        if (_loading || PresetBox.SelectedIndex < 0)
            return;

        _loading = true;
        PresetDraft draft = Selected;
        NameBox.Text = draft.Name;
        CodecBox.SelectedIndex = draft.Codec is { } codec ? (int)codec + 1 : 0;
        LimitBox.IsChecked = draft.HasLimit;
        MegabytesBox.Text = draft.Megabytes;
        QualityBox.SelectedIndex = (int)draft.Quality;
        ResolutionBox.SelectedIndex = _resolutions.FindIndex(r => r.ShortSide == draft.MaxShortSide);
        RateBox.SelectedIndex = draft.MaxFramesPerSecond <= 30 ? 0 : 1;
        HdrBox.IsChecked = draft.KeepHdr;
        _loading = false;
        UpdateEnabled();
    }

    private void Change(Action<PresetDraft> change)
    {
        if (_loading || PresetBox.SelectedIndex < 0)
            return;

        change(Selected);
        Problem.Text = "";
        UpdateEnabled();
    }

    private void UpdateEnabled()
    {
        PresetDraft draft = Selected;
        MegabytesBox.IsEnabled = draft.HasLimit;
        QualityBox.IsEnabled = !draft.HasLimit;
        HdrBox.IsEnabled = draft.AllowsHdr;
        RemoveButton.IsEnabled = _list.Items.Count > 1;
        UpButton.IsEnabled = PresetBox.SelectedIndex > 0;
        DownButton.IsEnabled = PresetBox.SelectedIndex < _list.Items.Count - 1;
    }

    private void Accept()
    {
        if (_list.FindProblem() is { } problem)
        {
            PresetBox.SelectedIndex = problem.Index;
            Problem.Text = problem.Reason;
            return;
        }

        Result = _list.Build();
        ResultSelection = Math.Max(PresetBox.SelectedIndex, 0);
        DialogResult = true;
    }
}
