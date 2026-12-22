namespace Nitpick.Recording;

/// <summary>Media Foundation identifiers the bindings do not contain.</summary>
internal static class EncoderKeys
{
    /// <summary><c>eAVEncCommonRateControlMode_PeakConstrainedVBR</c>.</summary>
    internal const uint PeakConstrainedVbr = 1;

    /// <summary><c>eAVEncCommonRateControlMode_UnconstrainedVBR</c>.</summary>
    internal const uint UnconstrainedVbr = 2;

    /// <summary><c>eAVEncH264VProfile_High</c>.</summary>
    internal const uint H264HighProfile = 100;

    /// <summary><c>eAVEncAV1VProfile_Main_420_8</c>.</summary>
    internal const uint Av1Main8Bit = 1;

    /// <summary><c>eAVEncAV1VProfile_Main_420_10</c>. Without it, encoders negotiate 10-bit input but then refuse the frames.</summary>
    internal const uint Av1Main10Bit = 2;

    internal static readonly Guid RateControlMode = new("1c0608e9-370c-4710-8a58-cb6181c42423");
    internal static readonly Guid MeanBitRate = new("f7222374-2144-4815-b550-a37f8e12ee52");
    internal static readonly Guid MaxBitRate = new("9651eae4-39b9-4ebf-85ef-d7f444ec7465");
    internal static readonly Guid QualityVsSpeed = new("98332df8-03cd-476b-89fa-3f9e442dec9f");
    internal static readonly Guid BPictureCount = new("8d390aac-dc5c-4200-b57f-814d04babab2");
    internal static readonly Guid GopSize = new("95f31b26-95a4-41aa-9303-246a7fc6eef1");
    internal static readonly Guid TextureBindFlags = new("eacf97ad-065c-4408-bee3-fdcbfd128be2");
    internal static readonly Guid VideoEncoderCategory = new("f79eac7d-e545-4387-bdee-d647d7bde42a");
    internal static readonly Guid VideoDecoderCategory = new("d6c02d4b-6833-45b4-971a-05a4b04bab91");
    internal static readonly Guid FriendlyName = new("314ffbae-5b41-4c95-9c19-4e7d586face3");
    internal static readonly Guid SequenceHeader = new("3c036de7-3ad0-4c9e-9216-ee6d6ac21cb3");
    internal static readonly Guid CleanPoint = new("9cdf01d8-a0f0-43ba-b077-eaa06cbd728a");
    internal static readonly Guid EnumAdapterLuid = new("1d39518c-e220-4da8-a07f-ba172552d6b1");

    /// <summary><c>MFVideoFormat_AV1</c>.</summary>
    internal static readonly Guid Av1 = new("31305641-0000-0010-8000-00aa00389b71");
}
