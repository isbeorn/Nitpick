namespace Nitpick.Editor.Clips;

/// <summary>
/// The resolution of the picture in the clip editor. Smaller ones need less graphics memory. The values are the pixels
/// in each direction that become one.
/// </summary>
public enum PreviewSize
{
    Full = 1,
    Half = 2,
    Third = 3,
    Quarter = 4,
}
