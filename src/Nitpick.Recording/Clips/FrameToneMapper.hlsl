// The tone curves of SdrRenderer, keeping the result linear. Changes there have to be made here too.

Texture2D<float4> Source : register(t0);

cbuffer Constants : register(b0)
{
    uint IsSoft;
    uint IsBalanced;
    float Peak;
    float Exposure;
    float SdrWhiteNits;
    // PQ values of the balanced curve that do not depend on the pixel.
    float SourcePeak;
    float TargetPeak;
    float Knee;
};

static const float HighlightDesaturation = 0.5;
static const float SoftKnee = 0.5;

float EncodePq(float nits)
{
    float y = pow(saturate(nits / 10000.0), 2610.0 / 16384.0);
    return pow((3424.0 / 4096.0 + 2413.0 / 128.0 * y) / (1.0 + 2392.0 / 128.0 * y), 2523.0 / 32.0);
}

float DecodePq(float encoded)
{
    float e = pow(saturate(encoded), 32.0 / 2523.0);
    return 10000.0 * pow(max(e - 3424.0 / 4096.0, 0) / (2413.0 / 128.0 - 2392.0 / 128.0 * e), 16384.0 / 2610.0);
}

float Soft(float value)
{
    if (Peak <= 1.0 || value <= SoftKnee) return min(value, 1.0);

    float range = 1.0 - SoftKnee;
    float t = (value - SoftKnee) / range;
    float tPeak = (Peak - SoftKnee) / range;
    return min(SoftKnee + range * (t * (1.0 + t / (tPeak * tPeak)) / (1.0 + t)), 1.0);
}

float Balanced(float value)
{
    if (Peak <= 1.0) return min(value, 1.0);

    float e = min(EncodePq(value * SdrWhiteNits) / SourcePeak, 1.0);
    if (e <= Knee) return value;

    float t = (e - Knee) / (1.0 - Knee);
    float t2 = t * t;
    float t3 = t2 * t;
    float p = (2.0 * t3 - 3.0 * t2 + 1.0) * Knee
        + (t3 - 2.0 * t2 + t) * (1.0 - Knee)
        + (-2.0 * t3 + 3.0 * t2) * TargetPeak;
    return min(DecodePq(p * SourcePeak) / SdrWhiteNits, 1.0);
}

float Compress(float value)
{
    if (IsSoft) return Soft(value);
    if (IsBalanced) return Balanced(value);
    return min(value, 1.0);
}

float4 PixelMain(float4 position : SV_Position) : SV_Target
{
    float4 source = Source.Load(int3(position.xy, 0));
    float3 color = source.rgb * Exposure;
    float brightest = max(color.r, max(color.g, color.b));
    if (brightest > 0.0)
    {
        float mapped = Compress(brightest);
        if (mapped != brightest)
        {
            // Whitening follows luminance, not the brightest channel, so a saturated red stays red.
            float luminance = dot(max(color, 0.0), float3(0.2126, 0.7152, 0.0722));
            float strength = IsSoft || IsBalanced ? HighlightDesaturation : 1.0;
            float towardWhite = (1.0 - Compress(luminance) / luminance) * strength;

            // Scaling all channels by the same factor keeps the hue; per-channel curves would shift it.
            color *= mapped / brightest;
            color += (mapped - color) * towardWhite;
        }
    }

    return float4(saturate(color), source.a > 0.0 ? 1.0 : 0.0);
}
