using System.ComponentModel;

namespace Nitpick.Editor.Clips;

/// <summary>A tab of the clip editor. Its view is created when it is selected for the first time.</summary>
internal sealed class ClipTab(IClipHost host) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>First line of the tab.</summary>
    public string Name => host.Name;

    /// <summary>Second line of the tab.</summary>
    public string Detail => View switch
    {
        { IsExporting: true } => Strings.FormatExporting($"{View.ExportProgress:P0}"),
        _ when IsExported => Strings.FormatTabSaved(host.Detail),
        _ => host.Detail,
    };

    /// <summary>The whole text, for the window title and accessibility tools.</summary>
    public string Title => $"{Name}, {Detail}";

    internal IClipHost Host => host;

    internal ClipView? View { get; private set; }

    internal bool IsExported => View?.IsExported ?? host.IsExported;

    /// <summary>Whether closing the tab is being asked about or done already.</summary>
    internal bool IsClosing { get; set; }

    internal void SetView(ClipView view)
    {
        View = view;
        view.StateChanged += () =>
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Detail)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Title)));
        };
    }
}
