namespace Nitpick.Prototype;

/// <summary>A test color in nits per linear BT.709 channel. Negative channels are outside sRGB.</summary>
internal sealed record HdrPatch(string Name, float R, float G, float B);
