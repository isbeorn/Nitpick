namespace Nitpick.Editor.Interaction;

/// <summary>The object whose text is being typed.</summary>
/// <param name="Caret">Position in the text where typing inserts.</param>
/// <param name="IsNew">Whether the object only exists because of this entry, so leaving it empty discards it.</param>
internal sealed record TextEntry(int Id, int Caret, bool IsNew);
