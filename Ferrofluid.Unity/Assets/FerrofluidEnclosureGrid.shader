Shader "ChromaGLS/FerrofluidEnclosureGrid"
{
    Properties
    {
        _Color ("Grid Color", Color) = (1.5, 0.05, 0.05, 1.0)
        _GridSpacing ("Grid Spacing (Horizontal, Vertical)", Vector) = (0.075, 0.075, 0, 0)
        _GridHalfWidth ("Grid Line Half Width", Float) = 0.00175
        _FadeRadius ("Fade Radius", Float) = 1.4
        _FalloffPower ("Falloff Power", Float) = 3.0
        _Toy0 ("Toy 0", Vector) = (0, 0, 0, -1)
        _Toy1 ("Toy 1", Vector) = (0, 0, 0, -1)
        _Toy2 ("Toy 2", Vector) = (0, 0, 0, -1)
        _Toy3 ("Toy 3", Vector) = (0, 0, 0, -1)
    }
    SubShader
    {
        Tags { "Queue" = "Transparent-1" "IgnoreProjector" = "True" "RenderType" = "Transparent" }
        Cull Back
        ZWrite Off
        ZTest LEqual
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask RGBA

        Pass
        {
            CGPROGRAM
            #pragma target 4.5
            #pragma vertex EnclosureGridVertex
            #pragma fragment EnclosureGridFragment
            #pragma multi_compile __ FERROFLUID_ENVIRONMENT_CAPTURE
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            float4 _Color;
            float4 _GridSpacing;
            float _GridHalfWidth;
            float _FadeRadius;
            float _FalloffPower;
            float4 _Toy0;
            float4 _Toy1;
            float4 _Toy2;
            float4 _Toy3;

            struct EnclosureGridInput
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct EnclosureGridVaryings
            {
                float4 vertex : SV_POSITION;
                float3 worldPosition : TEXCOORD0;
                float3 localPosition : TEXCOORD1;
                float perimeterS : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            EnclosureGridVaryings EnclosureGridVertex(EnclosureGridInput input)
            {
                EnclosureGridVaryings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_OUTPUT(EnclosureGridVaryings, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.vertex = UnityObjectToClipPos(input.vertex);
                output.worldPosition = mul(unity_ObjectToWorld, input.vertex).xyz;
                output.localPosition = float3(input.vertex.x, output.worldPosition.y - unity_ObjectToWorld._m13, input.vertex.z);
                output.perimeterS = input.uv.x;
                return output;
            }

            // Port of ChroMapper's area-normalized GridCoverage kernel (GridCoverage.hlsl) with
            // frac(abs(pos) / spacing) standing in for the modulo so portable CG compiles it.
            void GridLineKernel(float halfWidth, float filterWidth, out float plateau, out float ramp)
            {
                float fw = max(filterWidth, 1e-7);
                ramp = clamp(halfWidth + fw * 0.5, fw, fw * 1.5);
                float resolved = saturate(2.0 * halfWidth / fw - 1.0);
                plateau = max(halfWidth - ramp * 0.5, fw * 0.75 * resolved);
            }

            float GridLineCoverageAtDistance(float dist, float halfWidth, float filterWidth)
            {
                float plateau, ramp;
                GridLineKernel(halfWidth, filterWidth, plateau, ramp);
                float height = min(1.0, (2.0 * halfWidth) / (2.0 * plateau + ramp));
                return height * (1.0 - smoothstep(0.0, ramp, max(dist - plateau, 0.0)));
            }

            float EnclosureGridLineCoverage(float pos, float spacing, float halfWidth, float filterWidth)
            {
                float m = frac(abs(pos) / spacing) * spacing;
                float dist = min(m, spacing - m);
                float lineCov = GridLineCoverageAtDistance(dist, halfWidth, filterWidth);
                float plateau, ramp;
                GridLineKernel(halfWidth, filterWidth, plateau, ramp);
                float dense = saturate((plateau + ramp) / spacing);
                return lerp(lineCov, saturate(2.0 * halfWidth / spacing), dense);
            }

            float EnclosureGridToyT(float4 toy, float3 worldPosition)
            {
                if (toy.w < 0.0)
                    return 1.0;

                float distance = length(worldPosition - toy.xyz);
                return saturate((distance - toy.w) / max(_FadeRadius - toy.w, 1e-4));
            }

            float4 EnclosureGridFragment(EnclosureGridVaryings input) : SV_Target
            {
            #if defined(FERROFLUID_ENVIRONMENT_CAPTURE)
                clip(-1.0);
            #endif
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                // Both filter widths resolve before any clip so the derivatives stay uniform.
                float sFilter = max(length(ddx(input.localPosition.xz)) + length(ddy(input.localPosition.xz)), 1e-7);
                float yFilter = max(fwidth(input.localPosition.y), 1e-7);

                float minT = EnclosureGridToyT(_Toy0, input.worldPosition);
                minT = min(minT, EnclosureGridToyT(_Toy1, input.worldPosition));
                minT = min(minT, EnclosureGridToyT(_Toy2, input.worldPosition));
                minT = min(minT, EnclosureGridToyT(_Toy3, input.worldPosition));
                float proximity = pow(1.0 - minT, _FalloffPower);
                clip(proximity - 0.002);

                float verticalCoverage = EnclosureGridLineCoverage(input.perimeterS, _GridSpacing.x, _GridHalfWidth, sFilter);
                float horizontalCoverage = EnclosureGridLineCoverage(input.localPosition.y, _GridSpacing.y, _GridHalfWidth, yFilter);
                float coverage = max(verticalCoverage, horizontalCoverage);
                float alpha = saturate(coverage * proximity * _Color.a);
                clip(alpha - 0.002);
                return float4(_Color.rgb, alpha);
            }
            ENDCG
        }
    }
}
