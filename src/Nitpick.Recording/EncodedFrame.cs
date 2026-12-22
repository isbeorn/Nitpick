namespace Nitpick.Recording;

/// <summary>Looks into an encoded frame in the format encoders deliver.</summary>
internal static class EncodedFrame
{
    private static ReadOnlySpan<byte> StartCode => [0, 0, 0, 1];

    /// <summary>Whether decoding can start at this frame.</summary>
    /// <param name="parameterSets">What a decoder must know first, for the header of a file. Empty for other frames.</param>
    internal static bool IsKeyFrame(VideoCodec codec, ReadOnlySpan<byte> frame, out byte[] parameterSets) => codec switch
    {
        VideoCodec.H264 => IsKeyFrame(frame, unit => (unit & 0x1F) switch
        {
            7 or 8 => UnitKind.ParameterSet,
            5 => UnitKind.KeyPicture,
            >= 1 and < 5 => UnitKind.Picture,
            _ => UnitKind.Other,
        }, out parameterSets),
        VideoCodec.Hevc => IsKeyFrame(frame, unit => (unit >> 1 & 0x3F) switch
        {
            >= 32 and <= 34 => UnitKind.ParameterSet,
            >= 16 and <= 21 => UnitKind.KeyPicture,
            < 32 => UnitKind.Picture,
            _ => UnitKind.Other,
        }, out parameterSets),
        VideoCodec.Av1 => IsAv1KeyFrame(frame, out parameterSets),
        _ => throw new ArgumentOutOfRangeException(nameof(codec), codec, null),
    };

    /// <summary>Reads H.264 and HEVC, where each unit follows a start code.</summary>
    /// <param name="classify">Tells the kind of a unit from its first byte.</param>
    private static bool IsKeyFrame(ReadOnlySpan<byte> frame, Func<byte, UnitKind> classify, out byte[] parameterSets)
    {
        var parameters = new List<byte>();
        ReadOnlySpan<byte> rest = SkipStartCode(frame);
        while (!rest.IsEmpty)
        {
            UnitKind kind = classify(rest[0]);

            // Everything of interest comes before the picture, which is by far the largest part.
            if (kind is UnitKind.Picture or UnitKind.KeyPicture)
            {
                parameterSets = [.. parameters];
                return kind == UnitKind.KeyPicture;
            }

            int end = rest.IndexOf(StartCode[1..]);
            ReadOnlySpan<byte> unit = end < 0 ? rest : rest[..end];
            if (kind == UnitKind.ParameterSet)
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

    /// <summary>Reads AV1, where each unit states its length. Encoders put a sequence header before every key frame.</summary>
    private static bool IsAv1KeyFrame(ReadOnlySpan<byte> frame, out byte[] parameterSets)
    {
        const int sequenceHeader = 1;
        const int temporalDelimiter = 2;

        ReadOnlySpan<byte> rest = frame;
        while (rest.Length >= 2)
        {
            int type = rest[0] >> 3 & 0xF;
            bool hasExtension = (rest[0] & 4) != 0;
            bool hasLength = (rest[0] & 2) != 0;
            if (!hasLength || type is not (sequenceHeader or temporalDelimiter))
                break;

            int position = hasExtension ? 2 : 1;
            int length = 0;
            for (int shift = 0; position < rest.Length && shift < 28; shift += 7)
            {
                byte part = rest[position++];
                length |= (part & 0x7F) << shift;
                if (part < 0x80)
                    break;
            }

            int end = Math.Min(position + length, rest.Length);
            if (type == sequenceHeader)
            {
                parameterSets = rest[..end].ToArray();
                return true;
            }

            rest = rest[end..];
        }

        parameterSets = [];
        return false;
    }

    private enum UnitKind
    {
        Other,
        ParameterSet,
        Picture,
        KeyPicture,
    }
}
