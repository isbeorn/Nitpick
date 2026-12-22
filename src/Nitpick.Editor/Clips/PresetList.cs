using Nitpick.Recording.Clips;

namespace Nitpick.Editor.Clips;

/// <summary>The list of the preset dialog: adding, removing, ordering, and checking presets.</summary>
internal sealed class PresetList(IEnumerable<ExportPreset> presets)
{
    private readonly List<PresetDraft> _items = [.. presets.Select(PresetDraft.From)];

    internal IReadOnlyList<PresetDraft> Items => _items;

    /// <returns>The position of the new preset.</returns>
    internal int Add()
    {
        _items.Add(new PresetDraft { Name = FreeName("New preset"), HasLimit = true });
        return _items.Count - 1;
    }

    /// <returns>The position of the copy, which follows the original.</returns>
    internal int Duplicate(int index)
    {
        PresetDraft copy = _items[index].Copy();
        copy.Name = FreeName($"{copy.Name.Trim()} copy");
        _items.Insert(index + 1, copy);
        return index + 1;
    }

    /// <summary>Removes a preset. The last one stays, because exporting needs one.</summary>
    /// <returns>The position to select afterwards.</returns>
    internal int Remove(int index)
    {
        if (_items.Count > 1)
            _items.RemoveAt(index);
        return Math.Min(index, _items.Count - 1);
    }

    /// <summary>Moves a preset up (-1) or down (1).</summary>
    /// <returns>Its new position.</returns>
    internal int Move(int index, int step)
    {
        int target = Math.Clamp(index + step, 0, _items.Count - 1);
        PresetDraft item = _items[index];
        _items.RemoveAt(index);
        _items.Insert(target, item);
        return target;
    }

    internal void RestoreDefaults()
    {
        _items.Clear();
        _items.AddRange(ExportPreset.Defaults.Select(PresetDraft.From));
    }

    /// <summary>Returns the first preset that cannot be saved and why, or null if all can.</summary>
    internal (int Index, string Reason)? FindProblem()
    {
        var names = new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);
        for (int i = 0; i < _items.Count; i++)
        {
            PresetDraft item = _items[i];
            string name = item.Name.Trim();
            if (name.Length == 0)
                return (i, "Every preset needs a name.");
            if (!names.Add(name))
                return (i, $"Two presets are called \"{name}\". Names must be different.");
            if (item.HasLimit && !item.TryGetMegabytes(out _))
            {
                return (i, $"The size limit of \"{name}\" must be a number from {PresetDraft.MinimumMegabytes} to " +
                    $"{PresetDraft.MaximumMegabytes} MB.");
            }
        }

        return null;
    }

    internal IReadOnlyList<ExportPreset> Build() => [.. _items.Select(item => item.ToPreset())];

    private string FreeName(string name)
    {
        string candidate = name;
        for (int number = 2; _items.Exists(item => string.Equals(item.Name.Trim(), candidate, StringComparison.CurrentCultureIgnoreCase)); number++)
            candidate = $"{name} {number}";
        return candidate;
    }
}
