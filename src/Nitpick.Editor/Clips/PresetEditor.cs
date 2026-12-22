using System.Windows;
using Nitpick.Recording.Clips;

namespace Nitpick.Editor.Clips;

/// <summary>Lets other windows edit the export presets with the dialog of the clip window.</summary>
public static class PresetEditor
{
    /// <summary>Shows the dialog.</summary>
    /// <param name="selected">Name of the preset to start with, or null.</param>
    /// <returns>The changed presets and the name of the selected one, or null if the user cancelled.</returns>
    public static (IReadOnlyList<ExportPreset> Presets, string Selected)? Edit(
        Window owner, IReadOnlyList<ExportPreset> presets, string? selected)
    {
        int index = Math.Max(presets.Select(preset => preset.Name).ToList().IndexOf(selected ?? ""), 0);
        var dialog = new PresetDialog(presets, index) { Owner = owner };
        return dialog.ShowDialog() == true ? (dialog.Result, dialog.Result[dialog.ResultSelection].Name) : null;
    }
}
