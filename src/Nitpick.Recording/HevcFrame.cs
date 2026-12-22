namespace Nitpick.Recording;

/// <summary>Looks into an encoded HEVC frame in the format encoders deliver: units that follow a start code.</summary>
internal static class HevcFrame
{
    private const int FirstKeySlice = 16;
    private const int LastKeySlice = 21;
    private const int FirstParameterSet = 32;
    private const int LastParameterSet = 34;

    private static ReadOnlySpan<byte> StartCode => [0, 0, 0, 1];

    /// <summary>Whether decoding can start at this frame.</summary>
    /// <param name="parameterSets">What a decoder must know first, for the header of a file. Empty for other frames.</param>
    internal static bool IsKeyFrame(ReadOnlySpan<byte> frame, out byte[] parameterSets)
    {
        var parameters = new List<byte>();
        ReadOnlySpan<byte> rest = SkipStartCode(frame);
        while (!rest.IsEmpty)
        {
            int type = rest[0] >> 1 & 0x3F;

            // Everything of interest comes before the picture, which is by far the largest part.
            if (type < FirstParameterSet)
            {
                parameterSets = [.. parameters];
                return type is >= FirstKeySlice and <= LastKeySlice;
            }

            int end = rest.IndexOf(StartCode[1..]);
            ReadOnlySpan<byte> unit = end < 0 ? rest : rest[..end];
            if (type is >= FirstParameterSet and <= LastParameterSet)
            {
                parameters.AddRange(StartCode);
                parameters.AddRange(unit.TrimEnd((byte)0));
            }

            rest = SkipStartCode(rest[unit.Length..]);
        }

        parameterSets = [];
        return false;
    }

    /// <summary>Returns what follows the next start code.</summary>
    private static ReadOnlySpan<byte> SkipStartCode(ReadOnlySpan<byte> data)
    {
        int start = data.IndexOf(StartCode[1..]);
        return start < 0 ? [] : data[(start + 3)..];
    }
}
