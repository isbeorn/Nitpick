using Nitpick.Recording.Clips;

namespace Nitpick.Editor.Clips;

/// <summary>The files a window has exported, so copying the same thing again does not encode it again.</summary>
internal sealed class ExportCache
{
    private readonly Dictionary<(ClipEdit Edit, ExportPreset Preset), string> _files = [];

    /// <summary>Whether this window has exported anything.</summary>
    internal bool IsEmpty => _files.Count == 0;

    internal void Add(ClipEdit edit, ExportPreset preset, string file) => _files[(edit, preset)] = file;

    /// <summary>Returns the earlier export of the same edit and preset, if the user has not removed it.</summary>
    internal string? Find(ClipEdit edit, ExportPreset preset) =>
        _files.TryGetValue((edit, preset), out string? file) && File.Exists(file) ? file : null;
}
