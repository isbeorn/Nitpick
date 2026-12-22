namespace Nitpick.Editor.Clips;

/// <summary>The edit of a clip with undo history. A drag previews many states but commits one step.</summary>
internal sealed class ClipEditHistory(ClipState initial)
{
    private readonly Stack<ClipState> _undo = new();
    private readonly Stack<ClipState> _redo = new();
    private ClipState _committed = initial;

    /// <summary>Raised whenever <see cref="Current"/> or the history changes, including previews.</summary>
    internal event Action? Changed;

    /// <summary>Raised after each completed edit, undo, and redo.</summary>
    internal event Action? Committed;

    /// <summary>What the window shows, including an unfinished edit.</summary>
    internal ClipState Current { get; private set; } = initial;

    /// <summary>Whether <see cref="Current"/> is an unfinished edit.</summary>
    internal bool HasPreview => Current != _committed;

    internal bool CanUndo => _undo.Count > 0 || HasPreview;

    internal bool CanRedo => _redo.Count > 0 && !HasPreview;

    /// <summary>Shows an unfinished edit.</summary>
    internal void Preview(ClipState state)
    {
        if (state == Current)
            return;

        Current = state;
        Changed?.Invoke();
    }

    /// <summary>Discards the unfinished edit.</summary>
    internal void Revert() => Preview(_committed);

    /// <summary>Turns the preview into one undo step.</summary>
    internal void Commit()
    {
        if (!HasPreview)
            return;

        _undo.Push(_committed);
        _redo.Clear();
        _committed = Current;
        Changed?.Invoke();
        Committed?.Invoke();
    }

    /// <summary>Undoes the last step. An unfinished edit counts as one.</summary>
    internal void Undo()
    {
        if (HasPreview)
            Revert();
        else
            Step(_undo, _redo);
    }

    internal void Redo()
    {
        Revert();
        Step(_redo, _undo);
    }

    private void Step(Stack<ClipState> from, Stack<ClipState> to)
    {
        if (!from.TryPop(out ClipState state))
            return;

        to.Push(_committed);
        _committed = state;
        Current = state;
        Changed?.Invoke();
        Committed?.Invoke();
    }
}
