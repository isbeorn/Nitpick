// Converts a limited-range 4:2:0 frame back to linear BT.709 with SDR white at 1.0, the inverse of FrameConverter.hlsl.

Texture2D<float> Luma : register(t0);
Texture2D<float2> Chroma : register(t1);
SamplerState Linear : register(s0);

cbuffer Constants : register(b0)
{
    float2 ChromaSize;
    uint IsHdr;
    float SdrWhiteNits;
    int2 LastPixel;
    int Reduction;
};

static const float3x3 Bt2020ToBt709 =
{
    1.660491, -0.587641, -0.072850,
    -0.124550, 1.132900, -0.008349,
    -0.018151, -0.100579, 1.118730,
};

float3 DecodePq(float3 encoded)
{
    float3 e = pow(saturate(encoded), 32.0 / 2523.0);
    return 10000.0 * pow(max(e - 3424.0 / 4096.0, 0) / (2413.0 / 128.0 - 2392.0 / 128.0 * e), 16384.0 / 2610.0);
}

float3 DecodeSrgb(float3 value)
{
    value = saturate(value);
    return value <= 0.04045 ? value / 12.92 : pow((value + 0.055) / 1.055, 2.4);
}

float3 Decode(int2 pixel)
{
    float luma = Luma.Load(int3(pixel, 0));

    // Chroma samples sit on the left column of each 2x2 block, halfway between its rows.
    float2 chroma = Chroma.SampleLevel(Linear, (pixel * 0.5 + float2(0.5, 0.25)) / ChromaSize, 0);

    // 10-bit codes sit in the upper bits of 16-bit samples.
    float y = IsHdr ? (luma * (65535.0 / 64.0) - 64.0) / 876.0 : (luma * 255.0 - 16.0) / 219.0;
    float2 c = IsHdr ? (chroma * (65535.0 / 64.0) - 512.0) / 896.0 : (chroma * 255.0 - 128.0) / 224.0;

    float kr = IsHdr ? 0.2627 : 0.2126;
    float kb = IsHdr ? 0.0593 : 0.0722;
    float r = y + 2.0 * (1.0 - kr) * c.y;
    float b = y + 2.0 * (1.0 - kb) * c.x;
    float g = (y - kr * r - kb * b) / (1.0 - kr - kb);
    float3 encoded = float3(r, g, b);

    return IsHdr ? mul(Bt2020ToBt709, DecodePq(encoded)) / SdrWhiteNits : DecodeSrgb(encoded);
}

float4 PixelMain(float4 position : SV_Position) : SV_Target
{
    // Averaging linear light keeps the brightness of fine detail.
    int2 first = int2(position.xy) * Reduction;
    float3 sum = 0;
    [loop] for (int y = 0; y < Reduction; y++)
    {
        [loop] for (int x = 0; x < Reduction; x++)
            sum += Decode(min(first + int2(x, y), LastPixel));
    }

    return float4(sum / (Reduction * Reduction), 1);
}
