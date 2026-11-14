#ifndef FERROFLUID_MENU_LIGHT_REFLECTION_BLOOM_INCLUDED
#define FERROFLUID_MENU_LIGHT_REFLECTION_BLOOM_INCLUDED

Texture2D<float4> _MainTex;
SamplerState sampler_MainTex;
Texture2D<float4> _ReflectionBloom;
SamplerState sampler_ReflectionBloom;
float _ReflectionBloomStrength;

// Composite the unclamped source with the native bloom chain output in linear HDR; the
// display compositor's saturate/dither/tonemap stays out of the reflection bake.
float4 FerrofluidReflectionBloomFragment(v2f_img input) : SV_Target
{
    float2 uv = input.uv;
    return float4(_MainTex.Sample(sampler_MainTex, uv).rgb + _ReflectionBloom.Sample(sampler_ReflectionBloom, uv).rgb * _ReflectionBloomStrength, 0);
}

#endif
