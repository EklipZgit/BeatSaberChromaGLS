// Fade-capable replacement for Beat Saber's Custom/Glowing Pointer on the non-primary hand.
// The game shader ignores _Color.a (its alpha is ramp*ramp from the vertex color alone), so
// proximity fading needs this dedicated pass with an explicit _Opacity uniform scaling both
// the visible beam and the bloom alpha payload.
Shader "ChromaGLS/FerrofluidSecondaryPointer"
{
    Properties
    {
        _Color ("Color", Color) = (0.1254902, 0.7529412, 1.0, 0.5019608)
        _FadeStartNormalizedDistance ("Fade Start Normalized Distance", Range(0, 1)) = 1.0
        _Opacity ("Opacity", Range(0, 1)) = 1.0
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderType" = "Transparent" }
        Cull Back
        ZWrite Off
        ZTest LEqual
        Blend SrcAlpha One
        ColorMask RGBA

        Pass
        {
            CGPROGRAM
            #pragma target 4.5
            #pragma vertex SecondaryPointerVertex
            #pragma fragment SecondaryPointerFragment
            #pragma multi_compile __ FERROFLUID_ENVIRONMENT_CAPTURE
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            float4 _Color;
            float _FadeStartNormalizedDistance;
            float _Opacity;

            struct SecondaryPointerInput
            {
                float4 vertex : POSITION;
                fixed4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct SecondaryPointerVaryings
            {
                float4 vertex : SV_POSITION;
                float alongBeam : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            SecondaryPointerVaryings SecondaryPointerVertex(SecondaryPointerInput input)
            {
                SecondaryPointerVaryings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_OUTPUT(SecondaryPointerVaryings, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.vertex = UnityObjectToClipPos(input.vertex);
                output.alongBeam = input.color.r;
                return output;
            }

            float4 SecondaryPointerFragment(SecondaryPointerVaryings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
#ifdef FERROFLUID_ENVIRONMENT_CAPTURE
                discard;
#endif
                float opacity = saturate(_Opacity);
                if (opacity <= 0.0001)
                    discard;

                float fadeDistance = max(_FadeStartNormalizedDistance, 0.0001);
                float fadeStart = 1.0 - fadeDistance;
                float beforeFade = step(input.alongBeam, fadeStart);
                float ramp = saturate(((1.0 - input.alongBeam) / fadeDistance) + beforeFade);
                float alpha = ramp * ramp * opacity;
                return float4(_Color.rgb, alpha);
            }
            ENDCG
        }
    }
}
