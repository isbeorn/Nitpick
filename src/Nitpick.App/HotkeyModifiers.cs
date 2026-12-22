namespace Nitpick.App;

/// <summary>Modifier flags with the values <c>RegisterHotKey</c> expects.</summary>
[Flags]
internal enum HotkeyModifiers
{
    None = 0,
    Alt = 1,
    Control = 2,
    Shift = 4,
    Windows = 8,
}
