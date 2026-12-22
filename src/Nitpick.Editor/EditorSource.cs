using Nitpick.Imaging;

namespace Nitpick.Editor;

/// <summary>The capture an editor window opens.</summary>
/// <param name="Image">The master image in linear light.</param>
/// <param name="Tone">How the SDR version is tone mapped.</param>
/// <param name="Sdr">
/// The SDR version of an already edited capture, 8-bit sRGB RGBA. It keeps the exact colors of earlier
/// annotations, which tone mapping would change. Null for a fresh capture.
/// </param>
public sealed record EditorSource(LinearImage Image, ToneMapSettings Tone, byte[]? Sdr = null);
