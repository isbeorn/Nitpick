namespace Nitpick.Editor.Model;

/// <summary>The edited state with undo history. A drag previews many states but commits one step.</summary>
internal sealed class EditorDocument(EditorState initial)
{
    private readonly Stack<EditorState> _undo = new();
    private readonly Stack<EditorState> _redo = new();
    private EditorState _committed = initial;
    private EditorState _saved = initial;
    private string? _lastMergeKey;

    /// <summary>Raised whenever <see cref="Current"/> changes, including previews.</summary>
    internal event Action? Changed;

    /// <summary>Raised after each completed edit, undo, and redo.</summary>
    internal event Action? Committed;

    /// <summary>What the canvas shows, including an unfinished edit.</summary>
    internal EditorState Current { get; private set; } = initial;

    /// <summary>Whether <see cref="Current"/> is an unfinished edit.</summary>
    internal bool HasPreview => !ReferenceEquals(Current, _committed);

    internal bool CanUndo => _undo.Count > 0;

    internal bool CanRedo => _redo.Count > 0;

    /// <summary>Whether completed edits differ from the last save.</summary>
    internal bool IsDirty => !ReferenceEquals(_committed, _saved);

    /// <summary>Shows an unfinished edit.</summary>
    internal void Preview(EditorState state)
    {
        Current = state;
        Changed?.Invoke();
    }

    /// <summary>Discards the unfinished edit.</summary>
    internal void Revert() => Preview(_committed);

    /// <summary>Turns the preview into one undo step.</summary>
    /// <param name="mergeKey">Consecutive commits with the same key become one step, for example while a slider moves.</param>
    internal void Commit(string? mergeKey = null)
    {
        if (!HasPreview)
            return;

        if (mergeKey is null || mergeKey != _lastMergeKey)
            _undo.Push(_committed);
        _lastMergeKey = mergeKey;
        _redo.Clear();
        _committed = Current;
        Changed?.Invoke();
        Committed?.Invoke();
    }

    internal void Undo() => Step(_undo, _redo);

    internal void Redo() => Step(_redo, _undo);

    /// <summary>Records that a state was written to disk. Edits made while saving stay unsaved.</summary>
    internal void MarkSaved(EditorState state)
    {
        _saved = state;
        _lastMergeKey = null;
        Changed?.Invoke();
    }

    private void Step(Stack<EditorState> from, Stack<EditorState> to)
    {
        if (!from.TryPop(out EditorState? state))
            return;

        to.Push(_committed);
        _committed = state;
        _lastMergeKey = null;
        Current = state;
        Changed?.Invoke();
        Committed?.Invoke();
    }
}
