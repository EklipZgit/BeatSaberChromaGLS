Shader "Hidden/ChromaGLS/ParabolicFloorReflection"
{
    Properties
    {
        _Color ("Radiance", Color) = (1, 1, 1, 1)
        _BakeBounds ("World XZ Bounds", Vector) = (0, 0, 1, 1)
        _BloomMultiplier ("Native Bloom Payload", Float) = 0
        _BakeSample ("Subpixel Offset And Weight", Vector) = (0, 0, 1, 0)
        [HideInInspector] _CorePatternTex ("Core Pattern", 2D) = "white" {}
        [HideInInspector] _CorePatternEnabled ("Core Pattern Enabled", Float) = 0
        // Graphics.Blit only binds its source when the material exposes _MainTex.
        [HideInInspector] _MainTex ("Source", 2D) = "black" {}
        [HideInInspector] _ReflectionBloom ("Native Bloom", 2D) = "black" {}
        [HideInInspector] _ReflectionBloomStrength ("Native Bloom Strength", Float) = 0
    }
    SubShader
    {
        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend One One
            ColorMask RGBA
            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "UnityCG.cginc"

            float4 _Color;
            float4 _BakeBounds;
            float _BloomMultiplier;
            // The Save bake offsets each of four coverage passes by a texel fraction in .xy and
            // weights every channel by .z so quarter-strength alpha keeps the native bloom payload.
            float4 _BakeSample;
            sampler2D _CorePatternTex;
            float _CorePatternEnabled;

            struct Input
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(Input input)
            {
                Varyings output;
                float2 uv = (input.vertex.xz - _BakeBounds.xy) * _BakeBounds.zw;
                uv += _BakeSample.xy;
                output.position = float4(uv * 2.0 - 1.0, 0.0, 1.0);
            #if UNITY_UV_STARTS_AT_TOP
                output.position.y = -output.position.y;
            #endif
                output.color = input.color * _Color;
                output.uv = input.uv;
                return output;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                // The native MAIN_TEXTURE variant masks emission with the texture alpha.
                float mask = lerp(1.0, tex2D(_CorePatternTex, input.uv).a, _CorePatternEnabled);
                float alpha = input.color.a * mask;
                return float4(input.color.rgb * alpha, alpha * _BloomMultiplier) * _BakeSample.z;
            }
            ENDCG
        }
        Pass
        {
            Name "REFLECTION_BLOOM_COMPOSITE"
            Cull Off
            ZWrite Off
            ZTest Always
            Blend Off
            ColorMask RGBA
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment FerrofluidReflectionBloomFragment
            #include "UnityCG.cginc"
            #include "MenuLightReflectionBloom.hlsl"
            ENDCG
        }
    }
}
