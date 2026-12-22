namespace Nitpick.Recording;

/// <summary>Media Foundation identifiers the bindings do not contain.</summary>
internal static class EncoderKeys
{
    /// <summary><c>eAVEncCommonRateControlMode_UnconstrainedVBR</c>.</summary>
    internal const uint UnconstrainedVbr = 2;

    internal static readonly Guid RateControlMode = new("1c0608e9-370c-4710-8a58-cb6181c42423");
    internal static readonly Guid MeanBitRate = new("f7222374-2144-4815-b550-a37f8e12ee52");
    internal static readonly Guid GopSize = new("95f31b26-95a4-41aa-9303-246a7fc6eef1");
    internal static readonly Guid TextureBindFlags = new("eacf97ad-065c-4408-bee3-fdcbfd128be2");
    internal static readonly Guid VideoEncoderCategory = new("f79eac7d-e545-4387-bdee-d647d7bde42a");
    internal static readonly Guid FriendlyName = new("314ffbae-5b41-4c95-9c19-4e7d586face3");

    /// <summary><c>MFVideoFormat_AV1</c>.</summary>
    internal static readonly Guid Av1 = new("31305641-0000-0010-8000-00aa00389b71");
}
