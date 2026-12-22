// Histogram of the brightest channel, with the buckets of HdrContent.

Texture2D<float4> Source : register(t0);
RWStructuredBuffer<uint> Histogram : register(u0);

[numthreads(8, 8, 1)]
void ComputeMain(uint3 id : SV_DispatchThreadID)
{
    uint width, height;
    Source.GetDimensions(width, height);
    if (id.x >= width || id.y >= height) return;

    float3 color = Source[id.xy].rgb;
    float brightest = max(color.r, max(color.g, color.b));
    InterlockedAdd(Histogram[(uint)clamp(brightest * 64.0, 0.0, 7999.0)], 1);
}
