// One direction of an area-average resize: every target pixel is the mean of the source area it covers, weighted by
// how much of each source pixel that area contains.

Texture2D<float4> Source : register(t0);

cbuffer Constants : register(b0)
{
    int2 Origin;
    // Source pixels along the resized axis, and how many of them one target pixel covers.
    int Length;
    float Step;
    uint IsHorizontal;
    uint3 Unused;
};

float4 PixelMain(float4 position : SV_Position) : SV_Target
{
    int2 pixel = int2(position.xy);
    int along = IsHorizontal ? pixel.x : pixel.y;
    float begin = along * Step;
    float end = begin + Step;
    float3 sum = 0;
    float total = 0;
    [loop]
    for (int i = (int)begin; i < Length && i < end; i++)
    {
        float weight = min(end, i + 1.0) - max(begin, (float)i);
        int2 from = Origin + (IsHorizontal ? int2(i, pixel.y) : int2(pixel.x, i));
        sum += Source.Load(int3(from, 0)).rgb * weight;
        total += weight;
    }

    return float4(sum / total, 1);
}
