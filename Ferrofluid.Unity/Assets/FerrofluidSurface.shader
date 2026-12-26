Shader "ChromaGLS/FerrofluidSurface"
{
    Properties
    {
        [HideInInspector] _HeightMapTex ("Height Map", 2D) = "black" {}
        [HideInInspector] _SpringStateTex ("Spike Spring State", 2D) = "black" {}
        [HideInInspector] _EnvironmentTex ("Environment", 2D) = "black" {}
        [HideInInspector] _ThinFilmTex ("Thin Film", 2D) = "black" {}
        [HideInInspector] _EmissionStrength ("Emission Strength", Float) = 0
        [HideInInspector] _Exposure ("Beat Saber Exposure", Float) = 1
        [HideInInspector] _FadeAlpha ("Fade Alpha", Range(0, 1)) = 1
        [HideInInspector] _ThinFilmScale ("Thin Film LUT Scale", Float) = 1
        [HideInInspector] _ThinFilmOffset ("Thin Film LUT Offset", Float) = 0
        [HideInInspector] _Reflectivity ("Surface Reflectivity", Range(0, 1)) = 0.75
        [HideInInspector] _FerrofluidBaseColor ("Base Color Linear", Vector) = (0.0007739938, 0.0007739938, 0.0007739938, 1)
        [HideInInspector] _FerrofluidReflectionStrengths ("Reflection Strengths", Vector) = (1, 1, 1, 1)
        [HideInInspector] _TorusReflectionShadow ("Torus Reflection Shadow", Vector) = (0, 0, 0, 0)
        [HideInInspector] _FerrofluidThinFilmStrength ("Thin Film Strength", Float) = 1
        [HideInInspector] _ThinFilmAngleRate ("Thin Film LUT Angle Rate", Float) = 1
        [HideInInspector] _BackHeightFalloffExponent ("Back Height Falloff Exponent", Float) = 0.8
        [HideInInspector] _MagnetHeightStrengthCap ("Magnet Height Strength Cap", Float) = 0.8
        [HideInInspector] _MagnetHeightDeadZoneRadius ("Magnet Height Dead Zone Radius", Float) = 0.15
        [HideInInspector] _SpikesEnabled ("Spikes Enabled", Float) = 1
        [HideInInspector] _FerroMaskSlope ("Mask Light Slope", Vector) = (0, 0, 0, 0)
        [HideInInspector] _FerroMaskFloorY ("Mask Floor Y", Float) = 0
        [HideInInspector] _FerroMaskCenter ("Mask Center", Vector) = (0, 0, 0, 0)
        [HideInInspector] _FerroMaskInvExtent ("Mask Inverse Extent", Vector) = (1, 1, 0, 0)
        [HideInInspector] _SpikeSpringStrength ("Spike Spring Strength", Float) = 120
        [HideInInspector] _SpikeSpringDamping ("Spike Spring Damping", Float) = 14
        [HideInInspector] _SpikeImpulseResponse ("Spike Impulse Response", Vector) = (0.7, 0.7, 0.5, 1.0)
        [HideInInspector] _SurfaceShapeMode ("Surface Shape Mode", Float) = 0
        [HideInInspector] _PrimitiveFieldAtlas ("Primitive Field Atlas", Float) = 0
        [HideInInspector] _SurfaceRoundness ("Surface Roundness", Float) = 0.15
        [HideInInspector] _SpikeMoundCurvature ("Spike Mound Curvature", Float) = 2
        [HideInInspector] _PrimitiveSpikeHeightRadius ("Primitive Spike Height Radius", Float) = 0.31
        [HideInInspector] _PrimitiveSpikeTiltRadius ("Primitive Spike Tilt Radius", Float) = 0.73
        [HideInInspector] _MagnetHeightAmplification ("Magnet Height Amplification", Float) = 1
        [HideInInspector] _BulgeAmplification ("Bulge Amplification", Float) = 1
        [HideInInspector] _BulgeFieldStrength ("Bulge Field Strength", Float) = 0
        [HideInInspector] _BulgeSecondaryFieldStrength ("Bulge Secondary Field Strength", Float) = 0
        [HideInInspector] _FluidSpinDeformation ("Fluid Spin Deformation", Vector) = (0, 1, 0, 0)
        [HideInInspector] _FluidRippleA ("Fluid Ripple A", Vector) = (0, 0, 0, 0)
        [HideInInspector] _FluidRippleB ("Fluid Ripple B", Vector) = (0, 0, 0, 0)
        [HideInInspector] _FluidRippleFronts ("Fluid Ripple Fronts", Vector) = (0, 0, 0, 0)
        [HideInInspector] _FluidRippleWidths ("Fluid Ripple Widths", Vector) = (1, 1, 0, 0)
        [HideInInspector] _FluidRippleHistoryCount ("Fluid Ripple History Count", Float) = 0
        [HideInInspector] _FluidSpinWake ("Fluid Spin Wake", Vector) = (0, 0, 0, 0)
        [HideInInspector] _RestPositionTex ("Rest Position", 2D) = "white" {}
        [HideInInspector] _DensityPressureTex ("Density Pressure", 2D) = "white" {}
        [HideInInspector] _SurfaceNormalTex ("Surface Normal Cache", 2D) = "black" {}
        [HideInInspector] _SurfacePositionTex ("Surface Position Cache", 2D) = "black" {}
        [HideInInspector] _FerrofluidReflectionShadowMask ("Reflection Shadow Mask", 2D) = "black" {}
        [HideInInspector] _FerrofluidReflectionShadowBounds ("Reflection Shadow Bounds", Vector) = (0, 0, 0, 0)
        [HideInInspector] _FerrofluidReflectionShadowParameters ("Reflection Shadow Parameters", Vector) = (0, 0, 0, 0)
        [HideInInspector] _ValidationOutput ("Validation Output", Float) = 0
        [HideInInspector] _ValidationCameraPosition ("Validation Camera Position", Vector) = (0, 0, 0, 0)
        [HideInInspector] _ValidationWorldPosition ("Validation World Position", Vector) = (0, 0, 0, 0)
        [HideInInspector] _ValidationWorldOffset ("Validation World Offset", Vector) = (0, 0, 0, 0)
        [HideInInspector] _SurfaceSmoothingWidth ("Surface Smoothing Width", Float) = 4
        [HideInInspector] _ShadowSmoothingWidth ("Shadow Smoothing Width", Float) = 0
        [HideInInspector] _MeshPositionTex ("Mesh Positions", 2D) = "black" {}
        [HideInInspector] _MeshNormalTex ("Mesh Normals", 2D) = "black" {}
        [HideInInspector] _MeshPositionResolution ("Mesh Position Resolution", Float) = 0
    }

    SubShader
    {
        Tags { "Queue"="Geometry+10" "RenderType"="Opaque" }

        CGINCLUDE
        #pragma target 5.0
        #include "UnityCG.cginc"
        #include "FerrofluidCommon.cginc"
        #include "FerrofluidSurfaceCorrespondence.cginc"

        sampler2D _HeightMapTex;
        Texture2D<float4> _ResolvedOffsetTex;
        Texture2D<float> _ResolvedFilmTex;
        sampler2D _SurfaceNormalTex;
        sampler2D _SurfacePositionTex;
        float4 _SurfaceNormalTex_TexelSize;
        float _SurfaceNormalLogicalSize;
        float _SurfaceSmoothingWidth;
        float _ShadowSmoothingWidth;
        float _PrimitivePhysicsImpulse;
        float _PrimitiveManualHold;
        float _PrimitiveInverseMaxSpinSquared;
        float _PrimitiveTipStateValid;
        float4 _PrimitiveTipHomeSpring;
        float _PrimitiveTipHomeLimit;
        float4x4 _PrimitiveTipFrameRotation;
        float3 _PrimitiveLinearVelocityDelta;
        float3 _PrimitiveAngularVelocityDelta;
        float4 _SurfaceFrustumPlanes[12];
        float4 _SurfaceFrustumCounts;
        float4 _SurfaceVisibilityLeftEye;
        float4 _SurfaceVisibilityRightEye;
        float4 _SurfaceVisibilityBody;
        StructuredBuffer<float2> _SurfaceDisplacementBounds;
        Texture2D<float4> _MeshPositionTex;
        Texture2D<float4> _MeshNormalTex;
        float _MeshPositionResolution;
        StructuredBuffer<float> _MeshPositionCoordinates;
        int _MeshPositionCoordinateOffset;
        float4 _HeightMapTex_TexelSize;
        sampler2D _SpringStateTex;
        sampler2D _RestPositionTex;
        sampler2D _DensityPressureTex;
        sampler2D _StateTex;
        sampler2D _SiteSurfaceTex;
        sampler2D _SiteVelocityTex;
        sampler2D _TipVelocityTex;
        sampler2D _SiteDeformationTex;
        sampler2D _SiteBulgeTex;
        int _ParticleCount;
        sampler2D _EnvironmentTex;
        samplerCUBE _FerrofluidRoomEnvironment;
        float4 _FerrofluidRoomCapturePosition;
        float _FerrofluidRoomFloorY;
        float4 _FerrofluidRoomLogoPlane;
        sampler2D _FerrofluidFloorReflection;
        float4 _FerrofluidFloorReflectionBounds;
        float _FerrofluidFloorReflectionY;
        sampler2D _FerrofluidParabolaReflection;
        float4 _FerrofluidParabolaReflectionBounds;
        float _FerrofluidParabolaReflectionY;
        float _FerrofluidParabolaReflectionEnabled;
        UNITY_DECLARE_TEX2DARRAY(_FerrofluidMenuLightReflections);
#if defined(FERROFLUID_SPLIT_MENU_LIGHT_REFLECTIONS)
        // Extra banks share the first array's sampler so the collection stays under the
        // sampler limit while every resource remains below the guaranteed bound.
        UNITY_DECLARE_TEX2DARRAY_NOSAMPLER(_FerrofluidMenuLightReflections1);
        UNITY_DECLARE_TEX2DARRAY_NOSAMPLER(_FerrofluidMenuLightReflections2);
        UNITY_DECLARE_TEX2DARRAY_NOSAMPLER(_FerrofluidMenuLightReflections3);
        UNITY_DECLARE_TEX2DARRAY_NOSAMPLER(_FerrofluidMenuLightReflections4);
        UNITY_DECLARE_TEX2DARRAY_NOSAMPLER(_FerrofluidMenuLightReflections5);
        UNITY_DECLARE_TEX2DARRAY_NOSAMPLER(_FerrofluidMenuLightReflections6);
        UNITY_DECLARE_TEX2DARRAY_NOSAMPLER(_FerrofluidMenuLightReflections7);
#endif
        // Per-instance deformed-mesh shadow mask reuses the menu-light sampler so the extra
        // coverage sample costs no additional sampler state.
        UNITY_DECLARE_TEX2D_NOSAMPLER(_FerrofluidReflectionShadowMask);
        float4 _FerrofluidReflectionShadowBounds;
        float4 _FerrofluidReflectionShadowParameters;
        float4 _TorusReflectionShadow;
        int _FerrofluidMenuLightCount;
        float4x4 _FerrofluidMenuLightWorldToLocal[8];
        float4 _FerrofluidMenuLightBounds[8];
        float4 _FerrofluidMenuLightFlags[8];
        sampler2D _ThinFilmTex;
        float4 _ThinFilmTex_TexelSize;
        float2 _RectCenter;
        float2 _RectSize;
        float _RectMinY;
        float _PivotY;
        float _Skew;
        float2 _HalfExtents;
        float _CornerRadius;
        float _RadialRadius;
        float _DepthRadius;
        float _ViewerLocalZSign;
        float _RadialCenter;
        float _SourceLocalScale;
        float4x4 _LocalToCurvedCanvas;
        float4x4 _CurvedCanvasToLocal;
        float _CurvedCanvasRadius;
        float _HasCurvedCanvas;
        float3 _MagneticFieldPosition;
        float _MagneticFieldStrength;
        float3 _SecondaryMagneticFieldPosition;
        float _SecondaryMagneticFieldStrength;
        float3 _MagnetOpeningPosition;
        float3 _MagnetOpeningNormal;
        float3 _MagnetOpeningDirection;
        float _MagnetOpeningStrength;
        float _BulgeRadius;
        float _BulgeHeight;
        float _SpikeMoundCurvature;
        float _HeightFalloffExponent;
        float _PeakWidth;
        float _HeightGain;
        float _BackHeightLoss;
        float _BackHeightFalloffExponent;
        float _MagnetHeightStrengthCap;
        float _MagnetHeightDeadZoneRadius;
        float _MaximumHeight;
        float _MaximumTiltRadians;
        float _TiltPeakRadiusMultiplier;
        float _TiltReturnRadiusMultiplier;
        float _TiltRiseExponent;
        float _TiltReturnExponent;
        float _InnerCornerFan;
        float _HeightFactor;
        float _FluidHeightScale;
        float _EmissionStrength;
        float _Exposure;
        float _FadeAlpha;
        float _ValidationOutput;
        float3 _ValidationCameraPosition;
        float3 _ValidationWorldPosition;
        float3 _ValidationWorldOffset;
        float2 _FerroMaskSlope;
        float _FerroMaskFloorY;
        float2 _FerroMaskCenter;
        float2 _FerroMaskInvExtent;

        float _ThinFilmScale;
        float _ThinFilmOffset;
        float _Reflectivity;
        float4 _FerrofluidBaseColor;
        float4 _FerrofluidReflectionStrengths;
        float _FerrofluidThinFilmStrength;
        float _ThinFilmAngleRate;
        float _SpikesEnabled;
        float _SpikeSpringStrength;
        float _SpikeSpringDamping;
        float4 _SpikeImpulseResponse;
        float _DeltaTimeMilliseconds;

#if defined(FERROFLUID_SPLIT_MENU_LIGHT_REFLECTIONS)
        // SM5 cannot index texture resources dynamically, so pick the owning bank with
        // explicit uniform branches using the cache's packed bank/slice slot.
        float3 FerrofluidSampleMenuLightBank(int lightIndex, float2 lightUV, float2 lightUVx, float2 lightUVy)
        {
            int slot = (int)(_FerrofluidMenuLightFlags[lightIndex].w + 0.5);
            int bank = slot >> 3;
            float3 uvw = float3(lightUV, slot & 7);
            if (bank == 0)
                return _FerrofluidMenuLightReflections.SampleGrad(sampler_FerrofluidMenuLightReflections, uvw, lightUVx, lightUVy).rgb;
            if (bank == 1)
                return _FerrofluidMenuLightReflections1.SampleGrad(sampler_FerrofluidMenuLightReflections, uvw, lightUVx, lightUVy).rgb;
            if (bank == 2)
                return _FerrofluidMenuLightReflections2.SampleGrad(sampler_FerrofluidMenuLightReflections, uvw, lightUVx, lightUVy).rgb;
            if (bank == 3)
                return _FerrofluidMenuLightReflections3.SampleGrad(sampler_FerrofluidMenuLightReflections, uvw, lightUVx, lightUVy).rgb;
            if (bank == 4)
                return _FerrofluidMenuLightReflections4.SampleGrad(sampler_FerrofluidMenuLightReflections, uvw, lightUVx, lightUVy).rgb;
            if (bank == 5)
                return _FerrofluidMenuLightReflections5.SampleGrad(sampler_FerrofluidMenuLightReflections, uvw, lightUVx, lightUVy).rgb;
            if (bank == 6)
                return _FerrofluidMenuLightReflections6.SampleGrad(sampler_FerrofluidMenuLightReflections, uvw, lightUVx, lightUVy).rgb;
            if (bank == 7)
                return _FerrofluidMenuLightReflections7.SampleGrad(sampler_FerrofluidMenuLightReflections, uvw, lightUVx, lightUVy).rgb;
            return float3(0.0, 0.0, 0.0);
        }
#endif

        float3 FerrofluidRoomColor(float3 color)
        {
        #if defined(UNITY_COLORSPACE_GAMMA)
            return color;
        #else
            return LinearToGammaSpace(color);
        #endif
        }

        // Differentiate the reflected direction so wrapping U does not select an unrelated coarse mip.
        float3 FerrofluidSampleEnvironment(float3 direction)
        {
            float phi = atan2(direction.z, direction.x);
            float theta = acos(clamp(direction.y, -1.0, 1.0));
            float2 uv = float2(frac((-phi / 6.28318530718) + 1.0), theta / 3.14159265359);
            float3 dx = ddx(direction);
            float3 dy = ddy(direction);
            float h2 = max(dot(direction.xz, direction.xz), 0.00000001);
            float invPolar = rsqrt(max(1.0 - (direction.y * direction.y), 0.00000001));
            float2 gradX = float2(
                -(direction.x * dx.z - direction.z * dx.x) / (6.28318530718 * h2),
                -dx.y * invPolar / 3.14159265359);
            float2 gradY = float2(
                -(direction.x * dy.z - direction.z * dy.x) / (6.28318530718 * h2),
                -dy.y * invPolar / 3.14159265359);
            return tex2Dgrad(_EnvironmentTex, uv, gradX, gradY).rgb;
        }

        // Graphics.Blit supplies a quad transform, so the spring pass needs the surface's world matrix explicitly.
        float4x4 _FerrofluidObjectToWorld;
        float _SurfaceShapeMode;
        float _SurfaceRoundness;
        float _PrimitiveFlattenRadius;
        float _PrimitiveFlattenExponent;
        float _PrimitiveGlobalSpikeFlatten;
        float _SphereBulgeScale;
        float _PrimitiveSpikeHeightRadius;
        float _PrimitiveSpikeTiltRadius;
        float _MagnetHeightAmplification;
        // Spring-integrated amplification for the magnet support bulge; lags _MagnetHeightAmplification
        // by the same integration used for spike height.
        float _BulgeAmplification;
        // Spring-integrated magnet strengths for the support bulge; lag the instantaneous
        // field uniforms so the bulge rises and recedes with the spike spring.
        float _BulgeFieldStrength;
        float _BulgeSecondaryFieldStrength;
        // Plain fluid analytic spin: xyz = object-local unit axis, w = world-space amplitude.
        float4 _FluidSpinDeformation;
        float4 _FluidRippleA;
        float4 _FluidRippleB;
        float4 _FluidRippleFronts;
        float4 _FluidRippleWidths;
        float _FluidRippleHistoryCount;
        float4 _FluidRippleHistory[32];
        float4 _FluidSpinWake;
        // Rotate primitive UV folds away from the player-facing sides.
        float2 _PrimitiveYawCosSin;
        // Body motion in the primitive local frame, uploaded per simulation microstep.
        float3 _PrimitiveAngularVelocity;
        float3 _PrimitiveLinearAcceleration;
        float3 _PrimitiveAngularAcceleration;

        // Mesh positions are unused. The vertex shader builds the surface from UVs.
        struct FerrofluidSurfaceInput
        {
            float4 vertex : POSITION;
            float2 uv : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct FerrofluidSurfaceVaryings
        {
            float4 vertex : SV_POSITION;
            float3 worldPosition : TEXCOORD0;
            float3 worldNormal : TEXCOORD1;
            float spikeHeight : TEXCOORD2;
            float2 surfaceUv : TEXCOORD3;
            UNITY_VERTEX_OUTPUT_STEREO
        };

        struct FerrofluidSpringInput
        {
            float4 vertex : POSITION;
            float2 uv : TEXCOORD0;
        };

        struct FerrofluidSpringVaryings
        {
            float4 vertex : SV_POSITION;
            float2 uv : TEXCOORD0;
        };

        FerrofluidSpringVaryings FerrofluidSpringVertex(FerrofluidSpringInput input)
        {
            FerrofluidSpringVaryings output;
            output.vertex = UnityObjectToClipPos(input.vertex);
            output.uv = input.uv;
            return output;
        }

        // Every tube row must follow the same perimeter to keep the straight edges aligned.
        float2 RoundedRectangleCenterline(float phase)
        {
            float2 innerExtents = _HalfExtents - _CornerRadius;
            float horizontalLength = innerExtents.x * 2.0;
            float verticalLength = innerExtents.y * 2.0;
            float cornerLength = _CornerRadius * 1.57079632679;
            float distanceAlongPerimeter = frac(phase) * ((horizontalLength + verticalLength + (cornerLength * 2.0)) * 2.0);
            if (distanceAlongPerimeter < horizontalLength)
            {
                return _RectCenter + float2(-innerExtents.x + distanceAlongPerimeter, _HalfExtents.y);
            }
            distanceAlongPerimeter -= horizontalLength;

            if (distanceAlongPerimeter < cornerLength)
            {
                float angle = 1.57079632679 - (distanceAlongPerimeter / _CornerRadius);
                return _RectCenter + innerExtents + (float2(cos(angle), sin(angle)) * _CornerRadius);
            }
            distanceAlongPerimeter -= cornerLength;

            if (distanceAlongPerimeter < verticalLength)
            {
                return _RectCenter + float2(_HalfExtents.x, innerExtents.y - distanceAlongPerimeter);
            }
            distanceAlongPerimeter -= verticalLength;

            if (distanceAlongPerimeter < cornerLength)
            {
                float angle = -(distanceAlongPerimeter / _CornerRadius);
                return _RectCenter + float2(innerExtents.x, -innerExtents.y) + (float2(cos(angle), sin(angle)) * _CornerRadius);
            }
            distanceAlongPerimeter -= cornerLength;

            if (distanceAlongPerimeter < horizontalLength)
            {
                return _RectCenter + float2(innerExtents.x - distanceAlongPerimeter, -_HalfExtents.y);
            }
            distanceAlongPerimeter -= horizontalLength;

            if (distanceAlongPerimeter < cornerLength)
            {
                float angle = -1.57079632679 - (distanceAlongPerimeter / _CornerRadius);
                return _RectCenter + float2(-innerExtents.x, -innerExtents.y) + (float2(cos(angle), sin(angle)) * _CornerRadius);
            }
            distanceAlongPerimeter -= cornerLength;

            if (distanceAlongPerimeter < verticalLength)
            {
                return _RectCenter + float2(-_HalfExtents.x, -innerExtents.y + distanceAlongPerimeter);
            }
            distanceAlongPerimeter -= verticalLength;

            float finalAngle = 3.14159265359 - (distanceAlongPerimeter / _CornerRadius);
            return _RectCenter + float2(-innerExtents.x, innerExtents.y) + (float2(cos(finalAngle), sin(finalAngle)) * _CornerRadius);
        }

        // Match the C# ray mapping so controller hits and magnetic deformation line up.
        float2 RoundedRectangleOutward(float2 position)
        {
            float2 innerExtents = _HalfExtents - _CornerRadius;
            float2 relativePosition = position - _RectCenter;
            float2 cornerOffset = max(abs(relativePosition) - innerExtents, 0.0) * sign(relativePosition);
            return normalize(cornerOffset);
        }

        void TorusSurface(float2 uv, out float3 basePosition, out float3 ellipseNormal)
        {
            float2 wrappedUv = frac(uv);
            float crossSectionAngle = wrappedUv.y * 6.28318530718;
            float radialWeight = cos(crossSectionAngle);
            float depthWeight = sin(crossSectionAngle);
            float2 centerCurve = RoundedRectangleCenterline(wrappedUv.x);
            float2 outward = RoundedRectangleOutward(centerCurve);
            basePosition = float3(
                centerCurve + (outward * (_RadialCenter + (_RadialRadius * radialWeight))),
                _ViewerLocalZSign * _DepthRadius * depthWeight);
            ellipseNormal = normalize(float3(
                outward * (radialWeight / _RadialRadius),
                _ViewerLocalZSign * depthWeight / _DepthRadius));
        }

        float3 SphereDirection(float2 uv)
        {
            return FerrofluidPrimitiveSphereDirection(uv, _PrimitiveYawCosSin);
        }

        float RoundedCubeExponent(float roundness)
        {
            return lerp(8.0, 2.0, saturate(roundness));
        }

        float3 RoundedCubePosition(float2 uv, float roundness)
        {
            return FerrofluidPrimitiveBasePosition(uv, _SurfaceShapeMode, roundness, _PrimitiveYawCosSin);
        }

        // Analytic normals stay smooth across UV folds, where finite differences can sample the wrong side.
        void PrimitiveSurface(float2 uv, out float3 basePosition, out float3 surfaceNormal)
        {
            float3 direction = FerrofluidPrimitiveSphereDirection(uv, _PrimitiveYawCosSin);
            if (_SurfaceShapeMode > 1.5)
            {
                surfaceNormal = direction;
                basePosition = direction * 0.5;
                return;
            }

            float exponent = RoundedCubeExponent(_SurfaceRoundness);
            surfaceNormal = normalize(sign(direction) * pow(abs(direction), exponent - 1.0));
            basePosition = FerrofluidProjectPrimitive(direction, _SurfaceShapeMode, _SurfaceRoundness);
        }

        float2 SurfaceHeightUv(float2 uv);

        float2 FerrofluidPrimitiveRenderUv(float2 uv)
        {
        #if defined(FERROFLUID_PRIMITIVE_ATLAS)
            return uv;
        #else
            float2 edgeDistance = min(uv, 1.0 - uv);
            float2 band = min(3.0 * _HeightMapTex_TexelSize.xy, 3.0 / 64.0);
            [branch]
            if (_SurfaceSmoothingWidth < 1.5 || all(edgeDistance >= band))
                return uv;

            // The spline sees a continuous chart across a mirrored edge. Remove the base
            // chart's tangential shear there so that the same displacement has the same slope
            // on both sides. Blend back to the simulation chart within three height texels.
            float2 chart = 2.0 * uv - 1.0;
            float2 atEdge = 1.0 - smoothstep(0.0, band, edgeDistance);
            float2 offAxis = smoothstep(0.0, band, abs(uv - 0.5));
            return uv + (edgeDistance * atEdge).yx * offAxis * (sign(chart) - chart);
        #endif
        }

        void BaseSurface(float2 uv, out float3 basePosition, out float3 surfaceNormal)
        {
            if (_SurfaceShapeMode < 0.5)
            {
                TorusSurface(uv, basePosition, surfaceNormal);
            }
            else
            {
                PrimitiveSurface(FerrofluidPrimitiveRenderUv(SurfaceHeightUv(uv)), basePosition, surfaceNormal);
            }
        }

        // Primitive UV edges meet at mirrored coordinates, not opposite edges as on the torus.
        // Fold normal samples across them rather than clamping to the edge.
        float2 SurfaceHeightUv(float2 uv)
        {
            if (_SurfaceShapeMode > 0.5)
            {
                if (uv.x < 0.0)
                {
                    uv = float2(-uv.x, 1.0 - uv.y);
                }
                else if (uv.x > 1.0)
                {
                    uv = float2(2.0 - uv.x, 1.0 - uv.y);
                }

                if (uv.y < 0.0)
                {
                    uv = float2(1.0 - uv.x, -uv.y);
                }
                else if (uv.y > 1.0)
                {
                    uv = float2(1.0 - uv.x, 2.0 - uv.y);
                }

                return uv;
            }

            return frac(uv);
        }

        // This mesh bypasses HMUI rendering, so apply the canvas skew and curvature here.
        float3 ApplyRenderedPoint(float3 localPosition)
        {
            if (_SurfaceShapeMode > 0.5)
            {
                return localPosition;
            }

            float normalizedY = (localPosition.y - _RectMinY) / _RectSize.y;
            localPosition.x += _Skew * _RectSize.y * (normalizedY - _PivotY);
            if (_HasCurvedCanvas > 0.5)
            {
                float3 canvasPosition = mul(_LocalToCurvedCanvas, float4(localPosition, 1.0)).xyz;
                float angle = canvasPosition.x / _CurvedCanvasRadius;
                float depthRadius = _CurvedCanvasRadius + canvasPosition.z;
                canvasPosition = float3(
                    sin(angle) * depthRadius,
                    canvasPosition.y,
                    (cos(angle) * depthRadius) - _CurvedCanvasRadius);
                localPosition = mul(_CurvedCanvasToLocal, float4(canvasPosition, 1.0)).xyz;
            }

            return localPosition;
        }

        // Transform a short normal offset to account for canvas skew and curvature.
        float3 RenderedWorldDirection(float3 localPosition, float3 localDirection, float4x4 objectToWorld)
        {
            float derivativeStep = 0.01;
            float3 renderedOrigin = ApplyRenderedPoint(localPosition);
            float3 renderedOffset = ApplyRenderedPoint(localPosition + (localDirection * derivativeStep));
            return normalize(mul((float3x3)objectToWorld, renderedOffset - renderedOrigin));
        }

        float3 RenderedWorldPosition(float3 localPosition, float4x4 objectToWorld)
        {
            return mul(objectToWorld, float4(ApplyRenderedPoint(localPosition), 1.0)).xyz;
        }

        // The fourth-power falloff keeps the center flat and concentrates the drop near the rim.
        float FerrofluidBulgeEnvelope(float normalizedDistance, float exponent)
        {
            float distanceSquared = normalizedDistance * normalizedDistance;
            return pow(max(0.0, 1.0 - (distanceSquared * distanceSquared)), exponent);
        }

        struct FerrofluidSiteField
        {
            float3 localPosition;
            float3 localNormal;
            float3 basePosition;
            float3 surfaceNormal;
            float3 ringOutward;
            float3 fieldDirection;
            float fieldDistance;
            float tangentFieldDistance;
            float fieldFacing;
            float coherentFieldFalloff;
            float openingProximity;
            float radialWeight;
            float innerWeight;
            float strength;
            float openingStrength;
        };

        void FerrofluidApplyMagnet(inout FerrofluidSiteField field, float3 position, float strength, float openingStrength, float radiusScale)
        {
            field.strength = strength;
            field.openingStrength = openingStrength;
            float3 siteFieldVector = position - field.basePosition;
            field.fieldDistance = length(siteFieldVector);
            field.fieldDirection = siteFieldVector / max(field.fieldDistance, 0.000001);
            field.fieldDistance /= radiusScale;
            float normalizedSiteFieldDistance = field.fieldDistance / (_SurfaceShapeMode > 0.5 ? _PrimitiveSpikeTiltRadius : _BulgeRadius);
            field.fieldFacing = dot(field.surfaceNormal, field.fieldDirection);
            float3 siteTangentField = siteFieldVector
                - (field.surfaceNormal * dot(siteFieldVector, field.surfaceNormal));
            field.tangentFieldDistance = length(siteTangentField) / radiusScale;
            float compactFieldEnvelope = FerrofluidBulgeEnvelope(normalizedSiteFieldDistance, _HeightFalloffExponent);
            float exponentialPeak = exp(-pow(field.fieldDistance / _PeakWidth, _HeightFalloffExponent));
            field.coherentFieldFalloff = strength * compactFieldEnvelope * exponentialPeak;

            float3 openingPlanarDelta = _MagnetOpeningPosition - field.basePosition;
            openingPlanarDelta -= _MagnetOpeningNormal * dot(openingPlanarDelta, _MagnetOpeningNormal);
            float openingDistance = length(openingPlanarDelta);
            float openingDirectionLength = length(_MagnetOpeningDirection);
            float openingDirectionDot = dot(
                field.ringOutward,
                _MagnetOpeningDirection / max(openingDirectionLength, 0.000001));
            float openingDirectionWeight = lerp(
                1.0,
                lerp(0.15, 1.0, smoothstep(-0.6, 1.0, openingDirectionDot)),
                saturate(openingDirectionLength * 4.0));
            field.openingProximity = exp(-pow(
                openingDistance / max(_BulgeRadius * 0.75, 0.000001),
                _HeightFalloffExponent)) * openingDirectionWeight;
        }

        // Look up by particle UV so each spike keeps its own position and field response as it moves.
        void FerrofluidSiteFrame(float2 siteParticleUv, float4x4 objectToWorld, out FerrofluidSiteField field)
        {
            float3 siteBasePosition;
            float3 siteSurfaceNormal;
            float3 localRingDirection;

            if (_SurfaceShapeMode < 0.5)
            {
                float2 siteUv = (tex2Dlod(_StateTex, float4(siteParticleUv, 0.0, 0.0)).xy * 0.5) + 0.5;
                float3 siteEllipseNormal;
                TorusSurface(siteUv, siteBasePosition, siteEllipseNormal);
                field.radialWeight = cos(frac(siteUv.y) * 6.28318530718);
                field.innerWeight = smoothstep(0.15, 0.95, -field.radialWeight);
                float2 siteOutward = RoundedRectangleOutward(siteBasePosition.xy);
                float2 innerExtents = _HalfExtents - _CornerRadius;
                float2 cornerOffset = max(abs(siteBasePosition.xy - _RectCenter) - innerExtents, 0.0);
                float cornerWeight = smoothstep(0.002 * _SourceLocalScale, 0.012 * _SourceLocalScale, min(cornerOffset.x, cornerOffset.y));
                float horizontalDominance = smoothstep(-0.08, 0.08, abs(siteOutward.y) - abs(siteOutward.x));
                float2 verticalSideInward = float2(-sign(siteOutward.x), 0.0);
                float2 horizontalSideInward = float2(0.0, -sign(siteOutward.y));
                float2 separatedCornerAxis = normalize(lerp(verticalSideInward, horizontalSideInward, horizontalDominance));
                float cornerFanWeight = field.innerWeight * cornerWeight * _InnerCornerFan;
                float siteNormalXyLength = length(siteEllipseNormal.xy);
                siteSurfaceNormal = normalize(float3(
                    lerp(siteEllipseNormal.xy, separatedCornerAxis * siteNormalXyLength, cornerFanWeight),
                    siteEllipseNormal.z));
                localRingDirection = float3(siteOutward, 0.0);
            }
            else
            {
                // The primitive buffer stores surface positions, whose normalized direction also gives the sphere normal.
                float4 siteSurface = tex2Dlod(_SiteSurfaceTex, float4(siteParticleUv, 0.0, 0.0));
                siteBasePosition = siteSurface.xyz;
                float3 siteDirection = normalize(siteBasePosition);
                siteSurfaceNormal = _SurfaceShapeMode > 1.5
                    ? siteDirection
                    : normalize(sign(siteDirection) * pow(abs(siteDirection), RoundedCubeExponent(_SurfaceRoundness) - 1.0));
                field.radialWeight = 0.0;
                field.innerWeight = 0.0;
                localRingDirection = siteSurfaceNormal;
            }

            field.localPosition = siteBasePosition;
            field.localNormal = siteSurfaceNormal;
            field.basePosition = RenderedWorldPosition(siteBasePosition, objectToWorld);
            field.surfaceNormal = RenderedWorldDirection(siteBasePosition, siteSurfaceNormal, objectToWorld);
            field.ringOutward = RenderedWorldDirection(siteBasePosition, localRingDirection, objectToWorld);
            // Trigger pressure expands the whole spike response, including its dead zone, peak and tilt distances.
            float radiusScale = _SurfaceShapeMode > 0.5 ? 1.0 + saturate((_MagnetHeightAmplification - 1.0) / 0.6) : 1.0;
            FerrofluidApplyMagnet(field, _MagneticFieldPosition, _MagneticFieldStrength, _MagnetOpeningStrength, radiusScale);
        }

        float FerrofluidSingleMagneticHeightTarget(FerrofluidSiteField field, float heightAmplification, out float frontFieldResponse)
        {
            // Height uses the dead zone and strength cap, but tilt still needs the unmodified field.
            float heightFieldDistance = max(field.fieldDistance - _MagnetHeightDeadZoneRadius, 0.0);
            float heightRadius = _SurfaceShapeMode > 0.5 ? _PrimitiveSpikeHeightRadius : _BulgeRadius;
            float normalizedHeightFieldDistance = heightFieldDistance / heightRadius;
            float heightFieldStrength = min(field.strength, _MagnetHeightStrengthCap);
            float heightCompactEnvelope = FerrofluidBulgeEnvelope(normalizedHeightFieldDistance, _HeightFalloffExponent);
            float heightExponentialPeak = exp(-pow(heightFieldDistance / _PeakWidth, _HeightFalloffExponent));
            float frontUnitResponse = max(field.fieldFacing, 0.0) * heightCompactEnvelope * heightExponentialPeak;
            frontFieldResponse = heightFieldStrength * frontUnitResponse;
            float frontHeightGain = _HeightGain * heightAmplification * (_SurfaceShapeMode > 0.5
                ? heightFieldStrength * (1.0 - pow(1.0 - saturate(frontUnitResponse), _SpikeMoundCurvature))
                : frontFieldResponse);

            float primitiveBaseHeightScale = _SurfaceShapeMode > 0.5 ? 0.44 : 0.18;
            float primitiveBackHeightRadius = heightRadius * (_SurfaceShapeMode > 0.5 ? _PrimitiveFlattenRadius : 1.0);
            float primitiveMaximumHeight = primitiveBaseHeightScale
                + (heightAmplification * ((_SurfaceShapeMode > 0.5 ? min(_MaximumHeight, 1.37) : _MaximumHeight) - primitiveBaseHeightScale));
            float normalizedBackHeightDistance = heightFieldDistance / max(primitiveBackHeightRadius, 0.000001);
            // Normalize against the shared default so primitive tuning is unchanged at that value.
            float backFieldResponse = heightFieldStrength
                * pow(max(0.0, 1.0 - normalizedBackHeightDistance),
                    _SurfaceShapeMode > 0.5
                        ? _PrimitiveFlattenExponent * (_BackHeightFalloffExponent / 2.65)
                        : _BackHeightFalloffExponent);
            float backHeightLoss = _BackHeightLoss * heightAmplification * max(-field.fieldFacing, 0.0) * backFieldResponse;
            float magneticHeightScale = clamp(
                primitiveBaseHeightScale + frontHeightGain - backHeightLoss,
                0.03,
                primitiveMaximumHeight);

            // A magnet in the opening raises the outer ring slightly and flattens the inner tube.
            float outerOpeningWeight = smoothstep(0.05, 0.85, field.radialWeight);
            float innerOpeningWeight = field.innerWeight;
            float openingHeightStrength = min(field.openingStrength, _MagnetHeightStrengthCap);
            float openingOuterResponse = openingHeightStrength
                * field.openingProximity
                * outerOpeningWeight
                * 0.25;
            float openingInnerResponse = openingHeightStrength * innerOpeningWeight;
            return clamp(
                magneticHeightScale
                + (_HeightGain * heightAmplification * openingOuterResponse)
                - (_BackHeightLoss * heightAmplification * openingInnerResponse),
                0.03,
                primitiveMaximumHeight);
        }

        // Sum each magnet's departure from the resting height, keeping both fields continuous when their influence overlaps.
        float FerrofluidMagneticHeightTarget(FerrofluidSiteField field, out float frontFieldResponse)
        {
            float height = FerrofluidSingleMagneticHeightTarget(field, _MagnetHeightAmplification, frontFieldResponse);
            if (_SecondaryMagneticFieldStrength > 0.0)
            {
                FerrofluidSiteField second = field;
                FerrofluidApplyMagnet(second, _SecondaryMagneticFieldPosition, _SecondaryMagneticFieldStrength, 0.0, 1.0);
                float secondFrontResponse;
                height += FerrofluidSingleMagneticHeightTarget(second, 1.0, secondFrontResponse) - (_SurfaceShapeMode > 0.5 ? 0.44 : 0.18);
                frontFieldResponse += secondFrontResponse;
                float combinedMax = (_SurfaceShapeMode > 0.5 ? 0.44 : 0.18)
                    + (_MagnetHeightAmplification * ((_SurfaceShapeMode > 0.5 ? min(_MaximumHeight, 1.37) : _MaximumHeight) - (_SurfaceShapeMode > 0.5 ? 0.44 : 0.18)));
                height = clamp(height, 0.03, combinedMax);
            }

            return height;
        }

        // Tilt contribution of a single magnet as an additive splay vector: direction is the
        // tangent pointing away from the field, magnitude is the tilt angle in radians scaled by
        // engagement. Engagement ramps linearly with strength so weak distant magnets lean the
        // spikes gently instead of snapping to full tilt past a tiny threshold.
        float3 FerrofluidSingleSpikeSplay(FerrofluidSiteField field)
        {
            float siteSplayFacing = dot(field.surfaceNormal, field.fieldDirection);
            float3 tangentTowardField = field.fieldDirection - (field.surfaceNormal * siteSplayFacing);
            float tangentLength = length(tangentTowardField);
            float3 tangentAwayFromField = tangentLength > 0.000001
                ? -tangentTowardField / tangentLength
                : 0.0;
            float tiltRadius = _SurfaceShapeMode > 0.5 ? _PrimitiveSpikeTiltRadius : _BulgeRadius;
            float tiltPeakDistance = max(tiltRadius * _TiltPeakRadiusMultiplier, 0.000001);
            float tiltReturnDistance = max(tiltRadius * _TiltReturnRadiusMultiplier, tiltPeakDistance + 0.000001);
            float normalizedTiltRise = saturate(field.tangentFieldDistance / tiltPeakDistance);
            float tiltAngle = _MaximumTiltRadians * pow(normalizedTiltRise, _TiltRiseExponent);
            float tiltReturnBase = 1.0 - smoothstep(tiltPeakDistance, tiltReturnDistance, field.tangentFieldDistance);
            float tiltReturn = pow(tiltReturnBase, _TiltReturnExponent);
            float magnetEngagement = saturate(field.strength);
            float fieldAxisWeight = tiltReturn
                * magnetEngagement
                * smoothstep(-0.2, 0.45, siteSplayFacing);
            return tangentAwayFromField * (tiltAngle * fieldAxisWeight);
        }

        float FerrofluidDomeEase(float unit)
        {
            return unit * unit * unit * ((unit * ((6.0 * unit) - 15.0)) + 10.0);
        }

        float FerrofluidMagnetBulge(float3 worldBasePosition, float3 worldSurfaceNormal, float3 position, float strength, float heightAmplification)
        {
            float3 delta = position - worldBasePosition;
            float distanceSquared = dot(delta, delta);
            float distance = sqrt(distanceSquared);
            float facing = dot(worldSurfaceNormal, delta / max(distance, 0.000001));
            if (_SurfaceShapeMode <= 0.5)
            {
                float heightDistance = max(distance - _MagnetHeightDeadZoneRadius, 0.0);
                return _BulgeHeight
                    * max(facing, 0.0)
                    * FerrofluidBulgeEnvelope(heightDistance / _BulgeRadius, _HeightFalloffExponent)
                    * min(strength, _MagnetHeightStrengthCap)
                    * heightAmplification;
            }

            // A single radial bell avoids a narrow facing-driven crest on a wider mound.
            float radialDome = exp(
                -0.5 * max(_HeightFalloffExponent, 0.25)
                * distanceSquared / (_BulgeRadius * _BulgeRadius));
            float outerRadius = 1.35 * ((_BulgeRadius * 1.5) + _MagnetHeightDeadZoneRadius);
            float outerBlend = FerrofluidDomeEase(
                saturate((outerRadius - distance) / (outerRadius * 0.55)));
            // Facing gates only the back-side skirt; it is constant across the front-facing dome.
            float backBlend = FerrofluidDomeEase(saturate(1.0 + facing));
            return _BulgeHeight
                * radialDome * outerBlend * backBlend
                * min(strength, _MagnetHeightStrengthCap)
                * heightAmplification
                * (_SurfaceShapeMode > 1.5 ? _SphereBulgeScale : 1.0);
        }

        float3 FerrofluidMagneticSpikeAxis(FerrofluidSiteField field, out float influence)
        {
            float3 totalSplay = FerrofluidSingleSpikeSplay(field);
            influence = field.coherentFieldFalloff;
            if (_SecondaryMagneticFieldStrength > 0.0)
            {
                FerrofluidSiteField second = field;
                FerrofluidApplyMagnet(second, _SecondaryMagneticFieldPosition, _SecondaryMagneticFieldStrength, 0.0, 1.0);
                totalSplay += FerrofluidSingleSpikeSplay(second);
                influence += second.coherentFieldFalloff;
            }

            float splayMagnitude = length(totalSplay);
            float clampedAngle = min(splayMagnitude, _MaximumTiltRadians);
            float3 splayAxis = splayMagnitude > 0.000001
                ? totalSplay / splayMagnitude
                : 0.0;
            float3 spikeDirection = normalize(
                (field.surfaceNormal * cos(clampedAngle))
                + (splayAxis * sin(clampedAngle)));

            float openingAxisWeight = saturate(
                field.openingStrength * field.openingProximity * smoothstep(0.05, 0.85, field.radialWeight));
            spikeDirection = normalize(lerp(spikeDirection, field.ringOutward, openingAxisWeight));
            return spikeDirection;
        }

        void CalculateSpikeDeformation(float2 siteParticleUv, float4x4 objectToWorld, out float3 spikeDirection, out float magneticHeightScale, out float apexSharpening)
        {
            FerrofluidSiteField field;
            FerrofluidSiteFrame(siteParticleUv, objectToWorld, field);
            float frontFieldResponse;
            magneticHeightScale = FerrofluidMagneticHeightTarget(field, frontFieldResponse);
            apexSharpening = smoothstep(0.25, 0.6, frontFieldResponse);
            float magnetInfluence;
            spikeDirection = FerrofluidMagneticSpikeAxis(field, magnetInfluence);
        }

        void SpikeDeformation(float2 siteParticleUv, out float3 spikeDirection, out float magneticHeightScale, out float apexSharpening)
        {
        #if defined(FERROFLUID_CACHED_DEFORMATION)
            float4 deformation = tex2Dlod(_SiteDeformationTex, float4(siteParticleUv, 0.0, 0.0));
            spikeDirection = deformation.xyz;
            apexSharpening = deformation.w;
            // Vertex height comes from the spring texture, so the instantaneous target is not cached.
            magneticHeightScale = 0.0;
        #else
            CalculateSpikeDeformation(siteParticleUv, unity_ObjectToWorld, spikeDirection, magneticHeightScale, apexSharpening);
        #endif
        }

        // Each site has one magnet response shared by all vertices and normal samples that refer to it.
        float4 FerrofluidSiteDeformationFragment(FerrofluidSpringVaryings input) : SV_Target
        {
            if (_PrimitiveTipStateValid > 0.5)
            {
                float4 uv = float4(input.uv, 0.0, 0.0);
                float3 offset = tex2Dlod(_SpringStateTex, uv).yzw;
                float3 shaft = mul((float3x3)_FerrofluidObjectToWorld, offset);
                return float4(normalize(shaft), tex2Dlod(_TipVelocityTex, uv).w);
            }

            float3 direction;
            float height;
            float sharpening;
            CalculateSpikeDeformation(input.uv, _FerrofluidObjectToWorld, direction, height, sharpening);
            return float4(direction, sharpening);
        }

        float4 FerrofluidSiteBulgeFragment(FerrofluidSpringVaryings input) : SV_Target
        {
            float densityHeight = 0.0;
            if (_SurfaceShapeMode > 0.5)
            {
                int particleId = FerrofluidParticleId(input.uv);
                if (particleId >= _ParticleCount)
                {
                    return 0.0;
                }

                float localSpacing = LoadFerrofluidTexel(_SiteSurfaceTex, particleId).w;
                float rho = LoadFerrofluidTexel(_DensityPressureTex, particleId).r;
                float rho0 = LoadFerrofluidTexel(_RestPositionTex, particleId).z;
                float scale = length(mul((float3x3)_FerrofluidObjectToWorld, float3(1.0, 0.0, 0.0)));
                densityHeight = 0.12 * localSpacing * scale * clamp((rho / rho0) - 1.0, -0.75, 0.75);
            }

            return float4(0.0, 0.0, 0.0, densityHeight);
        }

        float FerrofluidPrimitiveSteadyHeight(float target, float3 position, float3 normal, float load, float springUnits,
            out float3 centrifugal, out float radialFacing, out float speedFractionSquared, out float spinHeightWeight)
        {
            // The rotating film stretches even when sliding partly cancels the outward load.
            float omegaSquared = dot(_PrimitiveAngularVelocity, _PrimitiveAngularVelocity);
            speedFractionSquared = omegaSquared * _PrimitiveInverseMaxSpinSquared;
            centrifugal = (omegaSquared * position) - (_PrimitiveAngularVelocity * dot(_PrimitiveAngularVelocity, position));
            float spinLoad = dot(centrifugal, normal);
            bool cube = _SurfaceShapeMode < 1.5;
            float radialShare = saturate(spinLoad / max(omegaSquared * dot(position, normal), 0.000001));
            radialFacing = saturate(2.0 * radialShare);
            float spinWeight = smoothstep(0.25, 1.0, speedFractionSquared);
            // At high spin the sphere's steady height follows its distance from the spin axis.
            // Retain the flow-dependent load during the transition into sustained spin.
            load = lerp(load, cube ? max(load, spinLoad) : spinLoad, spinWeight);
            spinHeightWeight = spinWeight * (cube ? radialFacing : radialShare);
            load = 0.5 * load * springUnits / _SpikeSpringStrength;
            float offset = FerrofluidSolveProgressiveSpring(load, load < 0.0 ? 2.0 : 20.0, cube ? 200.0 : 400.0, cube);
            return target + offset + ((cube ? 0.8 : 1.1) * spinHeightWeight * (0.44 + max(offset, 0.0)));
        }

        float FerrofluidRenderTipLength(float lengthScale, float knee, float compression)
        {
            // Match the ordinary height response through the knee, then grow without a ceiling.
            float excess = max(lengthScale - knee, 0.0);
            return min(lengthScale, knee) + (2.0 * excess / (1.0 + sqrt(1.0 + 4.0 * max(compression, 0.0) * excess)));
        }

        struct FerrofluidTipState
        {
            float4 spring : SV_Target0;
            float4 velocity : SV_Target1;
        };

        FerrofluidTipState FerrofluidTipMomentumFragment(FerrofluidSpringVaryings input)
        {
            FerrofluidTipState next = (FerrofluidTipState)0;
            if (FerrofluidParticleId(input.uv) >= _ParticleCount)
                return next;

            float4 uv = float4(input.uv, 0.0, 0.0);
            FerrofluidSiteField field;
            FerrofluidSiteFrame(input.uv, _FerrofluidObjectToWorld, field);
            float3 n = field.localNormal;
            float objectScale = length(mul((float3x3)_FerrofluidObjectToWorld, float3(1.0, 0.0, 0.0)));
            float heightUnit = max(_FluidHeightScale * _HeightFactor, 0.000001) / objectScale;
            float inverseHeightUnit = rcp(heightUnit);
            float frontFieldResponse;
            float height = FerrofluidMagneticHeightTarget(field, frontFieldResponse);
            float heightKnee = max(1.37, height);
            float3 relativeBaseVelocity = tex2Dlod(_SiteVelocityTex, uv).xyz;
            float normalLoad = FerrofluidPrimitiveNormalInertialAcceleration(field.localPosition, n, relativeBaseVelocity,
                0.0, _PrimitiveAngularVelocity, 0.0, _SurfaceShapeMode, _SurfaceRoundness);
            float3 centrifugal;
            float radialFacing;
            float speedFractionSquared;
            float spinHeightWeight;
            height = FerrofluidPrimitiveSteadyHeight(height, field.localPosition, n, normalLoad, inverseHeightUnit,
                centrifugal, radialFacing, speedFractionSquared, spinHeightWeight);
            bool sphere = _SurfaceShapeMode > 1.5;
            // Leave room for the sphere's steady spin lift before compressing exceptional impacts.
            if (sphere)
                heightKnee += 0.85 * spinHeightWeight;

            float magnetInfluence;
            float3 magnetAxis = FerrofluidMagneticSpikeAxis(field, magnetInfluence);
            float3 localMagnetAxis = mul(magnetAxis, (float3x3)_FerrofluidObjectToWorld) / objectScale;
            // Outward steering starts with spin. The high-speed height boost has its own ramp.
            float spinWeight = smoothstep(0.0, 0.28, sqrt(speedFractionSquared)) * radialFacing;
            float spinAcceleration = length(centrifugal);
            float3 axis = normalize(lerp(localMagnetAxis, centrifugal / max(spinAcceleration, 0.000001), spinWeight));
            float3 target = axis * height * heightUnit;

            bool initialized = _PrimitiveTipStateValid > 0.5;
            float3 offset = initialized ? tex2Dlod(_SpringStateTex, uv).yzw : n * 0.44 * heightUnit;
            float3 velocity = initialized ? tex2Dlod(_TipVelocityTex, uv).xyz : 0.0;
            // Sphere offsets and their velocities travel together with the surface; rotating just the
            // velocity can repeatedly redirect the sideways spring's motion into axial extension.
            if (!sphere)
                velocity = mul((float3x3)_PrimitiveTipFrameRotation, velocity);
            float dt = _DeltaTimeMilliseconds * 0.001;
            if (sphere && initialized && spinWeight < 1.0)
            {
                // As a base slides around the sphere, carry its normal and tangent components
                // with it. Otherwise the changing surface normal turns leftover lean into height.
                float3 previousNormal = normalize(field.localPosition - (relativeBaseVelocity * dt * (1.0 - spinWeight)));
                float3 midpoint = previousNormal + n;
                float3 scaledMidpoint = midpoint / dot(n, midpoint);
                offset += (2.0 * n * dot(previousNormal, offset)) - (midpoint * dot(scaledMidpoint, offset));
                velocity += (2.0 * n * dot(previousNormal, velocity)) - (midpoint * dot(scaledMidpoint, velocity));
            }

            // Manual grabs limit the kick at the shell. Free motion still uses the tip's lever arm.
            float3 lever = field.localPosition + (_PrimitiveManualHold > 0.5 ? 0.0 : offset);
            float3 tipKick = FerrofluidPrimitiveVelocityKick(lever,
                _PrimitiveLinearVelocityDelta, _PrimitiveAngularVelocityDelta);
            float axialProjection = dot(axis, tipKick);
            float axialGain = axialProjection < 0.0 ? _SpikeImpulseResponse.x : _SpikeImpulseResponse.y;
            float3 axialKick = axis * axialProjection;
            velocity += (axialGain * axialKick) + (_SpikeImpulseResponse.z * (tipKick - axialKick));

            float3 error = target - offset;
            float axialErrorLength = dot(axis, error);
            float3 axialError = axis * axialErrorLength;
            float3 tangentError = error - axialError;
            float3 axialVelocity = axis * dot(axis, velocity);
            float stretch = max(length(tangentError) / _PrimitiveTipHomeLimit - _PrimitiveTipHomeSpring.z, 0.0);
            float farStretch = max(stretch - 0.16, 0.0);
            float homeStrength = _PrimitiveTipHomeSpring.x * (3.0 + _PrimitiveTipHomeSpring.w
                * (stretch * stretch + 64.0 * farStretch * farStretch));
            // A stretched shaft pulls sideways in proportion to its tension divided by its length.
            // At fast spin this keeps the tip radial while its base crosses the rotating cube faces.
            float spinStiffness = spinWeight * spinAcceleration / (heightUnit * max(height, 0.44));
            // Implicit spring step preserves the separate axial height and transverse home stiffness.
            // https://box2d.org/files/ErinCatto_SoftConstraints_GDC2011.pdf#page=32
            // A spinning sphere recovers faster from compression. Extra tension on an overextended
            // shaft keeps repeated changes in the base's direction from feeding a runaway tip.
            float axialStrength = _SpikeSpringStrength;
            if (sphere)
                axialStrength += spinStiffness * (0.25 * spinHeightWeight + max(-axialErrorLength * inverseHeightUnit - 0.65, 0.0));
            float axialStep = dt * axialStrength;
            float tangentStep = dt * (homeStrength + spinStiffness);
            float3 tangentVelocity = velocity - axialVelocity;
            float tangentDamping = _PrimitiveTipHomeSpring.y;
            if (sphere && dot(tangentError, tangentVelocity) > 0.0)
            {
                // A sphere's tips should relax after the initial bend. Dampen the return toward
                // the target, leaving the outward part of the impact response free to move.
                float returnDamping = 3.0 * sqrt(homeStrength);
                tangentDamping += (1.0 - spinWeight) * max(returnDamping - tangentDamping, 0.0);
            }

            velocity = (axialVelocity + (axialError * axialStep)) / (1.0 + dt * (_SpikeSpringDamping + axialStep))
                + (tangentVelocity + (tangentError * tangentStep)) / (1.0 + dt * (tangentDamping + tangentStep));
            offset += velocity * dt;

            // During compression, a smaller axial height also leaves less room for lateral motion.
            // Clip sideways displacement and velocity without transferring them into extension.
            float axialLength = dot(axis, offset);
            float3 lateral = offset - axis * axialLength;
            float clearance = 0.03 * heightUnit;
            float normalFacing = dot(n, axis);
            float minimumLength = clearance / normalFacing;
            if (axialLength < minimumLength)
            {
                axialLength = minimumLength;
                velocity -= axis * min(dot(axis, velocity), 0.0);
            }

            float lateralSquared = dot(lateral, lateral);
            if (lateralSquared > axialLength * axialLength)
            {
                float3 lateralDirection = lateral * rsqrt(lateralSquared);
                lateral = lateralDirection * axialLength;
                velocity -= lateralDirection * max(dot(lateralDirection, velocity), 0.0);
            }

            // A tilted desired axis can be close to the surface. Shorten the lateral component
            // again if it would cross the tangent plane, preserving the axial compression.
            float lateralClearance = max(0.0, normalFacing * axialLength - clearance);
            float intoSurface = -dot(n, lateral);
            if (intoSurface > lateralClearance)
            {
                lateral *= lateralClearance / intoSurface;
                velocity -= n * min(dot(n, velocity), 0.0);
            }

            offset = axis * axialLength + lateral;
            // Visible height follows compression along the desired axis, even as the tip leans.
            next.spring = float4(FerrofluidRenderTipLength(axialLength / heightUnit, heightKnee, _SpikeImpulseResponse.w), offset);
            next.velocity = float4(velocity, smoothstep(0.25, 0.6, frontFieldResponse));
            return next;
        }

        // Keep spring state per particle so moving spikes cannot inherit a neighbor's height and velocity.
        float4 FerrofluidHeightSpringFragment(FerrofluidSpringVaryings input) : SV_Target
        {
            int particleId = FerrofluidParticleId(input.uv);
            if (particleId >= _ParticleCount)
            {
                return float4(0.0, 0.0, 0.0, 0.0);
            }

            FerrofluidSiteField field;
            FerrofluidSiteFrame(input.uv, _FerrofluidObjectToWorld, field);
            float frontFieldResponse;
            float target = FerrofluidMagneticHeightTarget(field, frontFieldResponse);
            float4 state = tex2Dlod(_SpringStateTex, float4(input.uv, 0.0, 0.0));
            float deltaTime = _DeltaTimeMilliseconds * 0.001;
            if (_SurfaceShapeMode > 0.5)
            {
                float3 localPosition = field.localPosition;
                float3 localNormal = field.localNormal;
                #if defined(FERROFLUID_SITE_VELOCITY)
                float3 relativeVelocity = tex2Dlod(_SiteVelocityTex, float4(input.uv, 0.0, 0.0)).xyz;
                #else
                float4 primitiveState = tex2Dlod(_StateTex, float4(input.uv, 0.0, 0.0));
                float3 jx;
                float3 jy;
                FerrofluidPrimitiveFrame(
                    primitiveState.xy,
                    _SurfaceShapeMode,
                    _SurfaceRoundness,
                    _PrimitiveYawCosSin,
                    localPosition,
                    localNormal,
                    jx,
                    jy);
                float3 relativeVelocity = (jx * primitiveState.z) + (jy * primitiveState.w);
                #endif
                bool physicsImpulse = _PrimitivePhysicsImpulse > 0.5;
                float normalLoad = FerrofluidPrimitiveNormalInertialAcceleration(
                    localPosition,
                    localNormal,
                    relativeVelocity,
                    physicsImpulse ? 0.0 : _PrimitiveLinearAcceleration,
                    _PrimitiveAngularVelocity,
                    physicsImpulse ? 0.0 : _PrimitiveAngularAcceleration,
                    _SurfaceShapeMode,
                    _SurfaceRoundness);
                if (physicsImpulse)
                {
                    float3 kick = FerrofluidPrimitiveVelocityKick(localPosition, _PrimitiveLinearVelocityDelta, _PrimitiveAngularVelocityDelta);
                    float objectScale = length(mul((float3x3)_FerrofluidObjectToWorld, float3(1.0, 0.0, 0.0)));
                    float springUnits = objectScale / max(_FluidHeightScale * _HeightFactor, 0.000001);
                    float normalKick = dot(kick, localNormal);
                    float heightKick = (normalKick < 0.0 ? _SpikeImpulseResponse.x : _SpikeImpulseResponse.y) * normalKick * springUnits;

                    float3 centrifugal;
                    float radialFacing;
                    float speedFractionSquared;
                    float spinHeightWeight;
                    target = FerrofluidPrimitiveSteadyHeight(target, localPosition, localNormal, normalLoad, springUnits,
                        centrifugal, radialFacing, speedFractionSquared, spinHeightWeight);

                    // The progressive curve sets equilibrium. A single spring follows it and the
                    // magnet target without applying impact-recovery damping to ordinary hover.
                    // https://box2d.org/files/ErinCatto_SoftConstraints_GDC2011.pdf#page=32
                    float stepStrength = deltaTime * _SpikeSpringStrength;
                    float velocity = (state.y + heightKick + (stepStrength * (target - state.x)))
                        / (1.0 + (deltaTime * (_SpikeSpringDamping + stepStrength)));
                    float height = state.x + (velocity * deltaTime);
                    return height >= 0.03
                        ? float4(height, velocity, 0.0, 0.0)
                        : float4(0.03, max(velocity, 0.0), 0.0, 0.0);
                }

                // The reference path keeps the magnetic and inertial springs separate for replay.
                float magneticHeight = state.x - state.z;
                float magneticVelocity = state.y + ((((target - magneticHeight) * _SpikeSpringStrength) - (state.y * _SpikeSpringDamping)) * deltaTime);
                float magneticNext = magneticHeight + (magneticVelocity * deltaTime);
                float2 inertial = FerrofluidPrimitiveInertialSpringStep(
                    state.z,
                    state.w,
                    normalLoad,
                    _FluidHeightScale * _HeightFactor,
                    _SpikeSpringStrength,
                    _SpikeSpringDamping,
                    _DeltaTimeMilliseconds,
                    _SurfaceShapeMode < 1.5);
                // The fluid cannot invert through the body, so only the lower contact clamps the
                // offset while extension stays bounded by progressive resistance alone.
                float minOffset = 0.03 - magneticNext;
                if (inertial.x < minOffset)
                {
                    inertial.x = minOffset;
                    inertial.y = max(inertial.y, 0.0);
                }

                return float4(magneticNext + inertial.x, magneticVelocity, inertial.x, inertial.y);
            }

            float velocity = state.y + ((((target - state.x) * _SpikeSpringStrength) - (state.y * _SpikeSpringDamping)) * deltaTime);
            float height = state.x + (velocity * deltaTime);
            return float4(height, velocity, 0.0, 0.0);
        }

        // One positive cardinal B-spline per channel over the complete per-tap spike displacement.
        // Each tap composes its own axis, height, spring and flatten term before blending, so no
        // normalized-axis average or height-times-spring cross product can overshoot the nodes.
        struct FerrofluidSurfaceField
        {
            float3 offset;
            float3 offsetDu;
            float3 offsetDv;
            float density;
            float densityDu;
            float densityDv;
            float film;
        };

        float4 FerrofluidBsplineWeights(float t)
        {
            float oneMinusT = 1.0 - t;
            return float4(
                oneMinusT * oneMinusT * oneMinusT,
                (3.0 * t * t * t) - (6.0 * t * t) + 4.0,
                (-3.0 * t * t * t) + (3.0 * t * t) + (3.0 * t) + 1.0,
                t * t * t) / 6.0;
        }

        float4 FerrofluidBsplineDerivatives(float t)
        {
            float oneMinusT = 1.0 - t;
            return float4(
                -0.5 * oneMinusT * oneMinusT,
                (1.5 * t * t) - (2.0 * t),
                (-1.5 * t * t) + t + 0.5,
                0.5 * t * t);
        }

        struct FerrofluidSmoothingAxis
        {
            float4 weights;
            float4 derivatives;
            float4 tailWeights;
            float4 tailDerivatives;
            float2 outerWeights;
            float2 outerDerivatives;
        };
        // One degree elevation of the uniform cardinal basis; differentiating it gives the adjacent lower-degree difference.
        FerrofluidSmoothingAxis FerrofluidWidenSpline(float t, float degree, float4 lowerWeights, float4 lowerTail, float2 lowerOuter)
        {
            FerrofluidSmoothingAxis axis;
            float4 left = float4(0.0, lowerWeights.xyz);
            float4 tailLeft = float4(lowerWeights.w, lowerTail.xyz);
            float2 outerLeft = float2(lowerTail.w, lowerOuter.x);
            float4 offsets = float4(0.0, 1.0, 2.0, 3.0);
            float4 tailOffsets = float4(4.0, 5.0, 6.0, 7.0);
            float2 outerOffsets = float2(8.0, 9.0);
            axis.weights = (((degree - offsets + t) * left) + ((1.0 + offsets - t) * lowerWeights)) / degree;
            axis.derivatives = left - lowerWeights;
            axis.tailWeights = (((degree - tailOffsets + t) * tailLeft) + ((1.0 + tailOffsets - t) * lowerTail)) / degree;
            axis.tailDerivatives = tailLeft - lowerTail;
            axis.outerWeights = (((degree - outerOffsets + t) * outerLeft) + ((1.0 + outerOffsets - t) * lowerOuter)) / degree;
            axis.outerDerivatives = outerLeft - lowerOuter;
            return axis;
        }
        FerrofluidSmoothingAxis FerrofluidSurfaceAxis(float t, int width, float texelCount)
        {
            FerrofluidSmoothingAxis axis = (FerrofluidSmoothingAxis)0;
            if (width == 1)
                axis.weights.x = 1.0;
            else if (width == 2)
            {
                axis.weights.xy = float2(1.0 - t, t);
                axis.derivatives.xy = float2(-1.0, 1.0);
            }
            else if (width == 3)
                axis = FerrofluidWidenSpline(t, 2.0, float4(1.0 - t, t, 0.0, 0.0), 0.0, 0.0);
            else
            {
                axis.weights = FerrofluidBsplineWeights(t);
                axis.derivatives = FerrofluidBsplineDerivatives(t);
                [loop]
                for (int degree = 4; degree < width; degree++)
                    axis = FerrofluidWidenSpline(t, degree, axis.weights, axis.tailWeights, axis.outerWeights);
            }
            axis.derivatives *= texelCount;
            axis.tailDerivatives *= texelCount;
            axis.outerDerivatives *= texelCount;
            return axis;
        }
        float2 FerrofluidSurfaceWeight(FerrofluidSmoothingAxis axis, int width, int tap)
        {
            if (width > 8 && tap >= 8)
                return float2(axis.outerWeights[tap - 8], axis.outerDerivatives[tap - 8]);
            if (width > 4 && tap >= 4)
                return float2(axis.tailWeights[tap - 4], axis.tailDerivatives[tap - 4]);
            return float2(axis.weights[tap], axis.derivatives[tap]);
        }

        FerrofluidSurfaceField FerrofluidSampleSurfaceField(float2 uv, int width)
        {
        #if defined(FERROFLUID_DENSITY_ONLY)
            // Plain fluid has no particle height map; displacement is fully analytic.
            FerrofluidSurfaceField empty = (FerrofluidSurfaceField)0;
            return empty;
        #else
            float2 texelCoord = (uv * _HeightMapTex_TexelSize.zw) - 0.5;
            // Odd widths center on the nearest texel; even widths center on the gap around the query.
            float2 shiftedCoord = texelCoord + ((width & 1) != 0 ? 0.5 : 0.0);
            float2 texelBase = floor(shiftedCoord);
            float2 texelFrac = shiftedCoord - texelBase;
            int first = -((width - 1) / 2);
        #if !defined(FERROFLUID_PRIMITIVE_ATLAS)
            float2 firstTexel = texelBase + first;
            bool foldTaps = any(firstTexel < 0.0) || any(firstTexel + width > _HeightMapTex_TexelSize.zw);
        #endif
            FerrofluidSmoothingAxis axisX = FerrofluidSurfaceAxis(texelFrac.x, width, _HeightMapTex_TexelSize.z);
            FerrofluidSmoothingAxis axisY = FerrofluidSurfaceAxis(texelFrac.y, width, _HeightMapTex_TexelSize.w);

#if !defined(FERROFLUID_DENSITY_ONLY)
            float bulgeFieldStrength = min(_MagneticFieldStrength, _MagnetHeightStrengthCap);
            float globalSpikeFlatten = _SurfaceShapeMode > 0.5
                ? saturate(_PrimitiveGlobalSpikeFlatten * bulgeFieldStrength)
                : 0.0;
#endif

            FerrofluidSurfaceField field;
            field.offset = 0.0;
            field.offsetDu = 0.0;
            field.offsetDv = 0.0;
            field.density = 0.0;
            field.densityDu = 0.0;
            field.densityDv = 0.0;
            field.film = 0.0;

#if defined(FERROFLUID_RESOLVED_TAPS) && !defined(FERROFLUID_DENSITY_ONLY)
            int2 texSize = int2(_HeightMapTex_TexelSize.zw);
            int2 maxTexel = texSize - 1;
            int2 baseTexel = int2(texelBase) + first;
            [loop]
            for (int row = 0; row < width; row++)
            {
                float2 y = FerrofluidSurfaceWeight(axisY, width, row);
#if defined(FERROFLUID_PRIMITIVE_ATLAS)
                int ty = clamp(baseTexel.y + row, 0, maxTexel.y);
#else
                int ty = baseTexel.y + row;
                ty = ty < 0 ? ty + texSize.y : (ty >= texSize.y ? ty - texSize.y : ty);
#endif
                float3 rowOffset = 0.0;
                float3 rowOffsetDu = 0.0;
                float rowDensity = 0.0;
                float rowDensityDu = 0.0;
                float rowFilm = 0.0;
                [loop]
                for (int column = 0; column < width; column++)
                {
                    float2 x = FerrofluidSurfaceWeight(axisX, width, column);
#if defined(FERROFLUID_PRIMITIVE_ATLAS)
                    int tx = clamp(baseTexel.x + column, 0, maxTexel.x);
#else
                    int tx = baseTexel.x + column;
                    tx = tx < 0 ? tx + texSize.x : (tx >= texSize.x ? tx - texSize.x : tx);
#endif
                    float4 resolved = _ResolvedOffsetTex.Load(int3(tx, ty, 0));
                    float tapFilm = _ResolvedFilmTex.Load(int3(tx, ty, 0));
                    rowOffset += resolved.xyz * x.x;
                    rowOffsetDu += resolved.xyz * x.y;
                    rowDensity += resolved.w * x.x;
                    rowDensityDu += resolved.w * x.y;
                    rowFilm += tapFilm * x.x;
                }

                field.offset += rowOffset * y.x;
                field.offsetDu += rowOffsetDu * y.x;
                field.offsetDv += rowOffset * y.y;
                field.density += rowDensity * y.x;
                field.densityDu += rowDensityDu * y.x;
                field.densityDv += rowDensity * y.y;
                field.film += rowFilm * y.x;
            }
#else
            [loop]
            for (int row = 0; row < width; row++)
            {
                float2 y = FerrofluidSurfaceWeight(axisY, width, row);
                [loop]
                for (int column = 0; column < width; column++)
                {
                    float2 x = FerrofluidSurfaceWeight(axisX, width, column);
                    // Fold each tap, not just the requested UV, so both copies of an edge share one neighborhood.
                    float2 tapUv = (texelBase + float2(column + first, row + first) + 0.5) * _HeightMapTex_TexelSize.xy;
                #if !defined(FERROFLUID_PRIMITIVE_ATLAS)
                    if (foldTaps)
                        tapUv = SurfaceHeightUv(tapUv);
                #endif
                    float4 height = tex2Dlod(_HeightMapTex, float4(tapUv, 0.0, 0.0));
                    float tapDensity = height.b;
#if !defined(FERROFLUID_DENSITY_ONLY)
                    float2 particleUv = FerrofluidParticleUv((int)round(height.g));
                    float3 direction;
                    float instantHeightScale;
                    float sharpening;
                    SpikeDeformation(particleUv, direction, instantHeightScale, sharpening);
                    float spring = tex2Dlod(_SpringStateTex, float4(particleUv, 0.0, 0.0)).x;
                    float selectedHeight = lerp(height.r, height.a, sharpening) * _SpikesEnabled;
                    float3 tapOffset = direction * selectedHeight * spring * _FluidHeightScale * (1.0 - globalSpikeFlatten);
                    float lutHeightScale = _SurfaceShapeMode > 0.5 ? max(spring - 0.26, 0.0) : spring;
                    float tapFilm = selectedHeight * lutHeightScale * (1.0 - globalSpikeFlatten);
#endif

                    float weightXY = y.x * x.x;
#if !defined(FERROFLUID_DENSITY_ONLY)
                    field.offset += tapOffset * weightXY;
                    field.offsetDu += tapOffset * (y.x * x.y);
                    field.offsetDv += tapOffset * (y.y * x.x);
#endif
                    field.density += tapDensity * weightXY;
                    field.densityDu += tapDensity * (y.x * x.y);
                    field.densityDv += tapDensity * (y.y * x.x);
#if !defined(FERROFLUID_DENSITY_ONLY)
                    field.film += tapFilm * weightXY;
#endif
                }
            }
#endif

#if !defined(FERROFLUID_DENSITY_ONLY)
            field.film /= max(_HeightFactor * _MaximumHeight, 0.000001);
#endif
            return field;
        #endif
        }

        #if defined(FERROFLUID_PRIMITIVE_ATLAS)
        float2 FerrofluidSphereSampleUv(float3 normal, float hemisphere, out float2 latitudinalGradient, out float2 atlasScale)
        {
            float denominator = 1.0 + (hemisphere * normal.y);
            float projectionScale = rsqrt(denominator) / (2.0 * FerrofluidSphereAtlasHalfSpan);
            float2 tile = (normal.xz * projectionScale) + 0.5;
            latitudinalGradient = normal.xz * (0.5 * hemisphere / denominator);
            atlasScale = projectionScale * float2(0.5, 1.0);
            return float2((tile.x * 0.5) + (hemisphere < 0.0 ? 0.5 : 0.0), tile.y);
        }

        FerrofluidSurfaceField EvaluatePrimitiveField(int width, float3 radial, float3 tangent, float3 bitangent)
        {
            bool overlap = abs(radial.y) < FerrofluidSphereAtlasOverlap;
            float t = saturate((radial.y + FerrofluidSphereAtlasOverlap) / (2.0 * FerrofluidSphereAtlasOverlap));
            float north = t * t * (3.0 - (2.0 * t));
            float2 blendGradient = (3.0 * t * (1.0 - t) / FerrofluidSphereAtlasOverlap) * float2(tangent.y, bitangent.y);
            FerrofluidSurfaceField result = (FerrofluidSurfaceField)0;
            int chartCount = overlap ? 2 : 1;
            [loop]
            for (int chart = 0; chart < chartCount; chart++)
            {
                float2 latitude;
                float2 atlasScale;
                float hemisphere = (overlap ? chart == 1 : radial.y >= 0.0) ? 1.0 : -1.0;
                float2 chartUv = FerrofluidSphereSampleUv(radial, hemisphere, latitude, atlasScale);
                FerrofluidSurfaceField field = FerrofluidSampleSurfaceField(chartUv, width);

                // The spline derivatives already include texture size. Apply the atlas UV Jacobian.
                float2 du = (tangent.xz - (latitude * tangent.y)) * atlasScale;
                float2 dv = (bitangent.xz - (latitude * bitangent.y)) * atlasScale;
                float weight = overlap ? (hemisphere > 0.0 ? north : 1.0 - north) : 1.0;
                float2 weightGradient = hemisphere * blendGradient;
                result.offset += field.offset * weight;
                result.offsetDu += (((field.offsetDu * du.x) + (field.offsetDv * du.y)) * weight) + (field.offset * weightGradient.x);
                result.offsetDv += (((field.offsetDu * dv.x) + (field.offsetDv * dv.y)) * weight) + (field.offset * weightGradient.y);
                result.density += field.density * weight;
                result.densityDu += (dot(float2(field.densityDu, field.densityDv), du) * weight) + (field.density * weightGradient.x);
                result.densityDv += (dot(float2(field.densityDu, field.densityDv), dv) * weight) + (field.density * weightGradient.y);
                result.film += field.film * weight;
            }

            return result;
        }
        #endif

        float FerrofluidFluidSpinMeanRPerpSquared()
        {
            if (_SurfaceShapeMode > 1.5)
                return 1.0 / 6.0;
            float r = saturate(_SurfaceRoundness);
            return lerp(0.25552, 1.0 / 6.0, r * r * (0.4 + (0.6 * r)));
        }

        float4 FerrofluidImpactShudder(float3 radial, float4 pulse, float front, float cosine)
        {
            float decay = saturate(1.0 - front / 0.52);
            [branch]
            if (decay == 0.0)
                return 0.0;

            // Two broad modes move independently of the crest and fade toward the contact patch.
            const float3 obliqueAxis = float3(0.48, -0.64, 0.6);
            float oblique = dot(radial, obliqueAxis);
            float axialWeight, obliqueWeight;
            sincos(front * 17.0 + 0.65, axialWeight, obliqueWeight);
            float axial = 0.5 * (3.0 * cosine * cosine - 1.0);
            float sideways = oblique * (2.5 * oblique * oblique - 1.5);
            float height = axialWeight * axial + obliqueWeight * sideways;
            float3 slope = (3.0 * axialWeight * cosine) * pulse.xyz
                + (obliqueWeight * (7.5 * oblique * oblique - 1.5)) * obliqueAxis;
            float awayFromContact = 0.5 * (1.0 - cosine);
            return (0.38 * pulse.w * decay * decay) * float4(
                awayFromContact * slope - (0.5 * height) * pulse.xyz, awayFromContact * height);
        }

        float2 FerrofluidRippleProfile(float d)
        {
            float squared = d * d;
            [branch]
            if (squared >= 1.0)
                return 0.0;

            float envelope = 1.0 - squared;
            float height = envelope * envelope * (1.0 - 3.0 * squared);
            float slope = d * envelope * (5.0 - 9.0 * squared);
            return float2(slope, height);
        }

        float2 FerrofluidImpactCrests(float offset, float spacing, float inverseSpacing, float inverseHalfWidth)
        {
            // A spreading crest can overlap its neighbors. Tight crests only need the nearest profile.
            float betweenCrests = spacing * inverseHalfWidth;
            [branch]
            if (betweenCrests < 2.0)
            {
                float d = offset * inverseHalfWidth;
                return FerrofluidRippleProfile(d)
                    + 0.5 * FerrofluidRippleProfile(d + betweenCrests)
                    + 0.25 * FerrofluidRippleProfile(d + 2.0 * betweenCrests);
            }

            float ring = clamp(floor(0.5 - offset * inverseSpacing), 0.0, 2.0);
            return exp2(-ring) * FerrofluidRippleProfile(inverseHalfWidth * (offset + ring * spacing));
        }

        float2 FerrofluidImpactOrbit(float arc, float front, float spacing, float inverseSpacing, float inverseHalfWidth)
        {
            // Each lap reaches a point on the outward and return legs. Select the lap nearest
            // the middle crest and exclude negative laps so no crests appear before launch.
            float2 paths = float2(arc, 2.0 - arc);
            float2 laps = max(0.0, floor(0.5 * (front - spacing + 1.0 - paths)));
            float2 offsets = paths + 2.0 * laps - front;
            float2 outward = FerrofluidImpactCrests(offsets.x, spacing, inverseSpacing, inverseHalfWidth);
            float2 returning = FerrofluidImpactCrests(offsets.y, spacing, inverseSpacing, inverseHalfWidth);
            return float2(outward.x - returning.x, outward.y + returning.y);
        }

        float4 FerrofluidImpactWave(float3 radial, float4 pulse, float front, float inverseWidthScale)
        {
            [branch]
            if (pulse.w == 0.0)
                return 0.0;

            const float inversePi = 0.31830988618;
            float cosine = clamp(dot(radial, pulse.xyz), -1.0, 1.0);
            float4 shudder = FerrofluidImpactShudder(radial, pulse, front, cosine);
            float arc = acos(cosine) * inversePi;
            float spacing = _FluidRippleFronts.z;
            float inverseSpacing = _FluidRippleFronts.w;
            // Strong impacts and airborne motion use 9.6 cm wide crests at 15 cm spacing.
            float inverseHalfWidth = inverseSpacing * (inverseWidthScale / 0.32);
            float2 impact = FerrofluidImpactOrbit(arc, front, spacing, inverseSpacing, inverseHalfWidth);
            // The opposite pole is the remainder of the same half circumference.
            float2 opposite = 0.65 * FerrofluidImpactOrbit(1.0 - arc, front, spacing, inverseSpacing, inverseHalfWidth);
            float arcDerivative = 2.0 * inversePi * rsqrt(max(1.0 - cosine * cosine, 0.000001));
            float slope = (impact.x - opposite.x) * inverseHalfWidth * arcDerivative;
            return shudder + pulse.w * float4(pulse.xyz * slope, impact.y + opposite.y);
        }

        // xyz is the gradient with respect to object position, w is world-space height.
        float4 FerrofluidFluidSurface(float3 position)
        {
            float3 axis = _FluidSpinDeformation.xyz;
            float spinAmplitude = _FluidSpinDeformation.w;
            float4 surface = 0.0;
            [branch]
            if (spinAmplitude > 0.0)
            {
                float axial = dot(position, axis);
                float square = max(dot(position, position) - axial * axial, 0.0);
                float inverseMean = 1.0 / FerrofluidFluidSpinMeanRPerpSquared();
                surface = float4(2.0 * spinAmplitude * inverseMean * (position - axial * axis),
                    spinAmplitude * (square * inverseMean - 1.0));
            }

            [branch]
            if (_FluidRippleA.w == 0.0 && _FluidRippleB.w == 0.0 && _FluidRippleHistoryCount == 0.0 && _FluidSpinWake.w == 0.0)
                return surface;

            float invRadius = rsqrt(dot(position, position));
            float3 radial = position * invRadius;
            // Heights are signed, so a crest can reinforce another crest or cancel a trough.
            float4 wave = FerrofluidImpactWave(radial, _FluidRippleA, _FluidRippleFronts.x, _FluidRippleWidths.x)
                + FerrofluidImpactWave(radial, _FluidRippleB, _FluidRippleFronts.y, _FluidRippleWidths.y);
            [loop]
            for (int i = 0; i < (int)_FluidRippleHistoryCount; i++)
            {
                float2 phaseAndWidth = _FluidRippleHistory[2 * i + 1].xy;
                wave += FerrofluidImpactWave(radial, _FluidRippleHistory[2 * i], phaseAndWidth.x, phaseAndWidth.y);
            }

            [branch]
            if (_FluidSpinWake.w != 0.0)
            {
                float3 crest = _FluidSpinWake.xyz;
                float3 across = cross(axis, crest);
                float x = dot(radial, crest);
                float y = dot(radial, across);
                float z = dot(radial, axis);
                float lobes = x * x - y * y;
                float latitude = 1.0 - 5.0 * z * z;
                wave += _FluidSpinWake.w * float4(
                    2.0 * latitude * (x * crest - y * across) - (10.0 * z * lobes) * axis,
                    lobes * latitude);
            }

            surface.xyz += invRadius * (wave.xyz - radial * dot(radial, wave.xyz));
            surface.w += wave.w;
            return surface;
        }

        // Support follows the queried surface point, not the spike owning a height-map texel.
        float FerrofluidSupportBulge(float3 worldBasePosition, float3 worldSurfaceNormal)
        {
            float bulgeHeight = 0.0;
            if (_BulgeFieldStrength > 0.0)
            {
                bulgeHeight = FerrofluidMagnetBulge(worldBasePosition, worldSurfaceNormal, _MagneticFieldPosition, _BulgeFieldStrength, _BulgeAmplification);
            }
            if (_BulgeSecondaryFieldStrength > 0.0)
            {
                bulgeHeight += FerrofluidMagnetBulge(worldBasePosition, worldSurfaceNormal, _SecondaryMagneticFieldPosition, _BulgeSecondaryFieldStrength, 1.0);
            }
            return bulgeHeight;
        }

        bool FerrofluidInSurfaceFrustum(float4 samplePosition, int count, int offset, float padding)
        {
            if (count < 0)
                return false;

            for (int i = 0; i < count; i++)
            {
                if (dot(_SurfaceFrustumPlanes[offset + i], samplePosition) < -padding)
                    return false;
            }

            return true;
        }

        bool FerrofluidBehindSurfaceCore(float3 samplePosition, float4 eye, float coreRadius, float padding)
        {
            if (eye.w == 0.0 || coreRadius <= 0.0)
                return false;

            float centerDistanceSquared = eye.w * eye.w;
            float coreRadiusSquared = coreRadius * coreRadius;
            if (centerDistanceSquared <= coreRadiusSquared)
                return false;

            float3 centerToPoint = samplePosition - _SurfaceVisibilityBody.xyz;
            float depth = dot(centerToPoint, eye.xyz);
            if (depth <= padding)
                return false;

            // The entire displaced sample must fit inside the core's projected silhouette.
            float lateral = length(centerToPoint - depth * eye.xyz) + padding;
            float nearestDepth = eye.w + depth - padding;
            return lateral * lateral * (centerDistanceSquared - coreRadiusSquared)
                < nearestDepth * nearestDepth * coreRadiusSquared;
        }

        bool FerrofluidOutsideVisibleSurface(float3 worldBasePosition)
        {
            [branch]
            if (_SurfaceFrustumCounts.w == 0.0)
                return false;

            float diameter = _SurfaceVisibilityBody.w;
            float padding = _SurfaceFrustumCounts.z;
            float coreRadius = 0.0;
            [branch]
            if (_SurfaceFrustumCounts.w > 1.0)
            {
                // Positive spline weights cannot push the reconstruction past its largest input.
                float2 bounds = _SurfaceDisplacementBounds[0];
                float displacement = (bounds.x * abs(_FluidHeightScale) * _HeightFactor * _SpikesEnabled) + bounds.y;
                float bulge = abs(_BulgeHeight) * (_SurfaceShapeMode > 1.5 ? _SphereBulgeScale : 1.0);
                float primary = max(min(_BulgeFieldStrength, _MagnetHeightStrengthCap), 0.0) * _BulgeAmplification;
                float secondary = max(min(_BulgeSecondaryFieldStrength, _MagnetHeightStrengthCap), 0.0);
                padding = displacement + (abs(primary) + secondary) * bulge;
                // Both base shapes enclose this sphere after subtracting inward displacement and mesh chord error.
                coreRadius = 0.49 * diameter - displacement + min(primary, 0.0) * bulge;
            }

            // Preserve triangles meeting the view edge and the neighboring samples read by the normal cache.
            padding += 0.125 * diameter;
            float4 samplePosition = float4(worldBasePosition, 1.0);
            bool inLeftEye = FerrofluidInSurfaceFrustum(samplePosition, (int)_SurfaceFrustumCounts.x, 0, padding)
                && !FerrofluidBehindSurfaceCore(worldBasePosition, _SurfaceVisibilityLeftEye, coreRadius, padding);
            [branch]
            if (inLeftEye)
                return false;
            return !FerrofluidInSurfaceFrustum(samplePosition, (int)_SurfaceFrustumCounts.y, 6, padding)
                || FerrofluidBehindSurfaceCore(worldBasePosition, _SurfaceVisibilityRightEye, coreRadius, padding);
        }

        float3 FerrofluidDisplacedWorldSample(float2 uv, bool shadow)
        {
            float3 basePosition;
            float3 baseNormal;
            BaseSurface(uv, basePosition, baseNormal);
            float3 worldBasePosition = RenderedWorldPosition(basePosition, unity_ObjectToWorld);
            [branch]
            if (!shadow && FerrofluidOutsideVisibleSurface(worldBasePosition))
                return worldBasePosition;

            float3 worldSurfaceNormal = RenderedWorldDirection(basePosition, baseNormal, unity_ObjectToWorld);
            float bulgeHeight = FerrofluidSupportBulge(worldBasePosition, worldSurfaceNormal);
        #if defined(FERROFLUID_DENSITY_ONLY)
            return worldBasePosition + (worldSurfaceNormal * (bulgeHeight + FerrofluidFluidSurface(basePosition).w));
        #else
            int width = (int)(shadow && _ShadowSmoothingWidth > 0.0 ? _ShadowSmoothingWidth : _SurfaceSmoothingWidth);
        #if defined(FERROFLUID_PRIMITIVE_ATLAS)
            FerrofluidSurfaceField field = EvaluatePrimitiveField(width, normalize(basePosition), 0.0, 0.0);
        #else
            FerrofluidSurfaceField field = FerrofluidSampleSurfaceField(SurfaceHeightUv(uv), width);
        #endif
            return worldBasePosition + field.offset + (worldSurfaceNormal * (bulgeHeight + field.density));
        #endif
        }

        float3 FerrofluidDisplacedSample(float2 uv, bool shadow)
        {
            return mul(unity_WorldToObject, float4(FerrofluidDisplacedWorldSample(uv, shadow), 1.0)).xyz;
        }

        int3 FerrofluidMeshTexel(float2 uv)
        {
            return int3(int2(round(uv * _MeshPositionResolution)), 0);
        }

        #if defined(FERROFLUID_PRIMITIVE_ATLAS) && !defined(FERROFLUID_CACHED_NORMALS)
        float FerrofluidPrimitiveBulgeDerivative(float3 position, float3 normal, float3 dp, float3 dn)
        {
            float step = 0.002;
            float3 before = position - (dp * step);
            float3 after = position + (dp * step);
            float beforeHeight = FerrofluidSupportBulge(RenderedWorldPosition(before, unity_ObjectToWorld),
                RenderedWorldDirection(before, normal - (dn * step), unity_ObjectToWorld));
            float afterHeight = FerrofluidSupportBulge(RenderedWorldPosition(after, unity_ObjectToWorld),
                RenderedWorldDirection(after, normal + (dn * step), unity_ObjectToWorld));
            return (afterHeight - beforeHeight) / (2.0 * step);
        }
        #endif

        FerrofluidSurfaceVaryings FerrofluidSurfaceVertex(FerrofluidSurfaceInput input)
        {
            UNITY_SETUP_INSTANCE_ID(input);
            FerrofluidSurfaceVaryings output;
            UNITY_INITIALIZE_OUTPUT(FerrofluidSurfaceVaryings, output);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
            float2 uv = input.uv;
            output.surfaceUv = input.uv;
            float3 analyticBasePosition;
            float3 analyticNormal;
            BaseSurface(uv, analyticBasePosition, analyticNormal);
            float3 worldBasePosition = RenderedWorldPosition(analyticBasePosition, unity_ObjectToWorld);
            float3 worldAnalyticNormal = RenderedWorldDirection(analyticBasePosition, analyticNormal, unity_ObjectToWorld);
            [branch]
            if (FerrofluidOutsideVisibleSurface(worldBasePosition))
            {
                output.worldPosition = worldBasePosition;
                output.worldNormal = worldAnalyticNormal;
                output.vertex = UnityWorldToClipPos(worldBasePosition);
                return output;
            }

        #if defined(FERROFLUID_PRIMITIVE_ATLAS)
            float3 radial = normalize(analyticBasePosition);
            float3 reference = abs(radial.y) < 0.9 ? float3(0.0, 1.0, 0.0) : float3(1.0, 0.0, 0.0);
            float3 tangent = normalize(cross(reference, radial));
            float3 bitangent = cross(radial, tangent);
        #endif
        #if defined(FERROFLUID_DENSITY_ONLY)
            FerrofluidSurfaceField field = (FerrofluidSurfaceField)0;
            float4 fluidSurface = FerrofluidFluidSurface(analyticBasePosition);
            field.density = fluidSurface.w;
        #elif defined(FERROFLUID_PRIMITIVE_ATLAS)
            FerrofluidSurfaceField field = EvaluatePrimitiveField((int)_SurfaceSmoothingWidth, radial, tangent, bitangent);
        #else
            FerrofluidSurfaceField field = FerrofluidSampleSurfaceField(SurfaceHeightUv(uv), (int)_SurfaceSmoothingWidth);
        #endif
            // Film follows the same node weights as the geometry: density adds on top before saturating.
            output.spikeHeight = saturate(field.film
                + (field.density / (_FluidHeightScale * max(_HeightFactor * _MaximumHeight, 0.000001))));
            float bulgeHeight = FerrofluidSupportBulge(worldBasePosition, worldAnalyticNormal);
            float3 worldPosition = worldBasePosition
                + field.offset
                + (worldAnalyticNormal * (bulgeHeight + field.density));

            #if defined(FERROFLUID_CACHED_NORMALS)
            // The beauty pixel replaces this with the baked continuous normal; skip reconstruction.
            float3 worldNormal = worldAnalyticNormal;
            #elif defined(FERROFLUID_PRIMITIVE_ATLAS)
                float3 baseDu = tangent * 0.5;
                float3 baseDv = bitangent * 0.5;
                float3 normalDu = tangent;
                float3 normalDv = bitangent;
                float exponent = RoundedCubeExponent(_SurfaceRoundness);
                if (_SurfaceShapeMode < 1.5 && exponent > 2.0)
                {
                    // Differentiate the radial projection and the unit gradient of the cube's
                    // implicit surface in the same directions as the height-field derivative.
                    float radius = length(analyticBasePosition);
                    float3 radialOverCosine = radial / dot(analyticNormal, radial);
                    baseDu = radius * (tangent - (radialOverCosine * dot(analyticNormal, tangent)));
                    baseDv = radius * (bitangent - (radialOverCosine * dot(analyticNormal, bitangent)));
                    float3 a = abs(analyticBasePosition);
                    float3 power = pow(a, exponent - 2.0);
                    float3 normalGradient = ((exponent - 1.0) / length(a * power)) * power;
                    normalDu = normalGradient * baseDu;
                    normalDv = normalGradient * baseDv;
                    normalDu -= analyticNormal * dot(analyticNormal, normalDu);
                    normalDv -= analyticNormal * dot(analyticNormal, normalDv);
                }

                float3x3 objectToWorld = (float3x3)unity_ObjectToWorld;
                float inverseScale = rsqrt(dot(objectToWorld[0], objectToWorld[0]));
                float bulgeDu = 0.0;
                float bulgeDv = 0.0;
                if (_BulgeFieldStrength > 0.0 || _BulgeSecondaryFieldStrength > 0.0)
                {
                    bulgeDu = FerrofluidPrimitiveBulgeDerivative(analyticBasePosition, analyticNormal, baseDu, normalDu);
                    bulgeDv = FerrofluidPrimitiveBulgeDerivative(analyticBasePosition, analyticNormal, baseDv, normalDv);
                }

            #if defined(FERROFLUID_DENSITY_ONLY)
                field.densityDu = dot(fluidSurface.xyz, baseDu);
                field.densityDv = dot(fluidSurface.xyz, baseDv);
            #endif
                float support = bulgeHeight + field.density;
                float3 surfaceDu = mul(objectToWorld, baseDu + (normalDu * support * inverseScale))
                    + field.offsetDu + (worldAnalyticNormal * (bulgeDu + field.densityDu));
                float3 surfaceDv = mul(objectToWorld, baseDv + (normalDv * support * inverseScale))
                    + field.offsetDv + (worldAnalyticNormal * (bulgeDv + field.densityDv));
                float3 worldNormal = normalize(cross(surfaceDu, surfaceDv));
            #else
            // Analytic UV derivatives of the reconstructed field replace the four displaced normal samples.
            float2 epsilon = 2.0 * _HeightMapTex_TexelSize.xy;
            float2 previousPerimeterUv = uv - float2(epsilon.x, 0.0);
            float2 nextPerimeterUv = uv + float2(epsilon.x, 0.0);
            float2 previousCrossSectionUv = uv - float2(0.0, epsilon.y);
            float2 nextCrossSectionUv = uv + float2(0.0, epsilon.y);
            // Use the undeformed surface's winding to orient normals.
            // Comparing against the base normal would incorrectly flip the underside of an overhanging spike.
            float3 basePreviousPerimeter;
            float3 baseNextPerimeter;
            float3 basePreviousCross;
            float3 baseNextCross;
            float3 normalPreviousPerimeter;
            float3 normalNextPerimeter;
            float3 normalPreviousCross;
            float3 normalNextCross;
            BaseSurface(previousPerimeterUv, basePreviousPerimeter, normalPreviousPerimeter);
            BaseSurface(nextPerimeterUv, baseNextPerimeter, normalNextPerimeter);
            BaseSurface(previousCrossSectionUv, basePreviousCross, normalPreviousCross);
            BaseSurface(nextCrossSectionUv, baseNextCross, normalNextCross);
            float3 baseFiniteNormal = cross(
                baseNextPerimeter - basePreviousPerimeter,
                baseNextCross - basePreviousCross);
            float chartWinding = dot(baseFiniteNormal, baseFiniteNormal) > 0.000000001
                ? (dot(baseFiniteNormal, analyticNormal) >= 0.0 ? 1.0 : -1.0)
                : 0.0;

            // The base tangent comes from the analytic base secants alone. For primitives the
            // octahedral chart folds bias those secants, so they are projected onto the analytic
            // tangent plane like the seam fix; displacement slopes still come from the field.
            float3 baseTangentU = baseNextPerimeter - basePreviousPerimeter;
            float3 baseTangentV = baseNextCross - basePreviousCross;
            if (_SurfaceShapeMode > 0.5)
            {
                baseTangentU -= analyticNormal * dot(baseTangentU, analyticNormal);
                baseTangentV -= analyticNormal * dot(baseTangentV, analyticNormal);
            }
            float2 derivativeSpan = 2.0 * epsilon;
            // Rendered base positions carry the torus's skew and curved-canvas warp, so the
            // rendered secants are evaluated once and reused for the support queries below.
            float3 worldBasePreviousPerimeter = RenderedWorldPosition(basePreviousPerimeter, unity_ObjectToWorld);
            float3 worldBaseNextPerimeter = RenderedWorldPosition(baseNextPerimeter, unity_ObjectToWorld);
            float3 worldBasePreviousCross = RenderedWorldPosition(basePreviousCross, unity_ObjectToWorld);
            float3 worldBaseNextCross = RenderedWorldPosition(baseNextCross, unity_ObjectToWorld);
            float3 worldTangentU;
            float3 worldTangentV;
            if (_SurfaceShapeMode > 0.5)
            {
                // Primitives have no canvas warp; the projected local secant transforms directly.
                worldTangentU = mul((float3x3)unity_ObjectToWorld, baseTangentU / derivativeSpan.x);
                worldTangentV = mul((float3x3)unity_ObjectToWorld, baseTangentV / derivativeSpan.y);
            }
            else
            {
                worldTangentU = (worldBaseNextPerimeter - worldBasePreviousPerimeter) / derivativeSpan.x;
                worldTangentV = (worldBaseNextCross - worldBasePreviousCross) / derivativeSpan.y;
            }

            // Support derivatives reuse the four analytic base evaluations: normal change times the
            // support height plus the normal times the bulge and density change along the surface.
            float3 worldNormalPreviousPerimeter = RenderedWorldDirection(basePreviousPerimeter, normalPreviousPerimeter, unity_ObjectToWorld);
            float3 worldNormalNextPerimeter = RenderedWorldDirection(baseNextPerimeter, normalNextPerimeter, unity_ObjectToWorld);
            float3 worldNormalPreviousCross = RenderedWorldDirection(basePreviousCross, normalPreviousCross, unity_ObjectToWorld);
            float3 worldNormalNextCross = RenderedWorldDirection(baseNextCross, normalNextCross, unity_ObjectToWorld);
            float3 worldNormalDu = (worldNormalNextPerimeter - worldNormalPreviousPerimeter) / derivativeSpan.x;
            float3 worldNormalDv = (worldNormalNextCross - worldNormalPreviousCross) / derivativeSpan.y;
            float bulgeNextPerimeter = FerrofluidSupportBulge(worldBaseNextPerimeter, worldNormalNextPerimeter);
            float bulgePreviousPerimeter = FerrofluidSupportBulge(worldBasePreviousPerimeter, worldNormalPreviousPerimeter);
            float bulgeNextCross = FerrofluidSupportBulge(worldBaseNextCross, worldNormalNextCross);
            float bulgePreviousCross = FerrofluidSupportBulge(worldBasePreviousCross, worldNormalPreviousCross);
            #if defined(FERROFLUID_DENSITY_ONLY)
            field.densityDu = (FerrofluidFluidSurface(baseNextPerimeter).w - FerrofluidFluidSurface(basePreviousPerimeter).w) / derivativeSpan.x;
            field.densityDv = (FerrofluidFluidSurface(baseNextCross).w - FerrofluidFluidSurface(basePreviousCross).w) / derivativeSpan.y;
            #endif
            float bulgeDu = (bulgeNextPerimeter - bulgePreviousPerimeter) / derivativeSpan.x;
            float bulgeDv = (bulgeNextCross - bulgePreviousCross) / derivativeSpan.y;
            float3 supportDu = (worldNormalDu * (bulgeHeight + field.density)) + (worldAnalyticNormal * (bulgeDu + field.densityDu));
            float3 supportDv = (worldNormalDv * (bulgeHeight + field.density)) + (worldAnalyticNormal * (bulgeDv + field.densityDv));

            float3 finiteNormal = cross(
                worldTangentU + field.offsetDu + supportDu,
                worldTangentV + field.offsetDv + supportDv);
            // At chart singularities the base secants cannot establish winding. Orient the resulting normal outward there.
            chartWinding = chartWinding == 0.0
                ? (dot(finiteNormal, worldAnalyticNormal) >= 0.0 ? 1.0 : -1.0)
                : chartWinding;
            finiteNormal *= chartWinding;

            float3 worldNormal;
            if (dot(finiteNormal, finiteNormal) > 0.000000001)
            {
                worldNormal = normalize(finiteNormal);
            }
            else if (_SurfaceShapeMode > 0.5)
            {
                // UV derivatives collapse at chart tips and the bottom pole, but physical tangent samples still capture the displaced slope.
                float3 reference = abs(analyticNormal.y) < 0.9 ? float3(0.0, 1.0, 0.0) : float3(1.0, 0.0, 0.0);
                float3 tangent = normalize(cross(analyticNormal, reference));
                float3 bitangent = cross(analyticNormal, tangent);
                float step = _HeightMapTex_TexelSize.x;
                float2 minusT = FerrofluidPrimitiveSurfaceUv(analyticBasePosition - (tangent * step), _PrimitiveYawCosSin);
                float2 plusT = FerrofluidPrimitiveSurfaceUv(analyticBasePosition + (tangent * step), _PrimitiveYawCosSin);
                float2 minusB = FerrofluidPrimitiveSurfaceUv(analyticBasePosition - (bitangent * step), _PrimitiveYawCosSin);
                float2 plusB = FerrofluidPrimitiveSurfaceUv(analyticBasePosition + (bitangent * step), _PrimitiveYawCosSin);
                float3 physicalNormal = cross(
                    FerrofluidDisplacedSample(plusT, false) - FerrofluidDisplacedSample(minusT, false),
                    FerrofluidDisplacedSample(plusB, false) - FerrofluidDisplacedSample(minusB, false));
                worldNormal = normalize(mul((float3x3)unity_ObjectToWorld, physicalNormal));
            }
            else
            {
                worldNormal = worldAnalyticNormal;
            }
            #endif

            output.worldPosition = worldPosition;
            output.worldNormal = worldNormal;
            output.vertex = UnityWorldToClipPos(worldPosition);
            return output;
        }

        FerrofluidSurfaceVaryings FerrofluidMeshVertex(FerrofluidSurfaceInput input)
        {
        #if defined(FERROFLUID_MESH_POSITIONS) && (defined(FERROFLUID_CACHED_NORMALS) || defined(FERROFLUID_DENSITY_ONLY))
            UNITY_SETUP_INSTANCE_ID(input);
            FerrofluidSurfaceVaryings output;
            UNITY_INITIALIZE_OUTPUT(FerrofluidSurfaceVaryings, output);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
            output.surfaceUv = input.uv;
            int3 texel = FerrofluidMeshTexel(input.uv);
            output.worldPosition = _MeshPositionTex.Load(texel).xyz;
        #if defined(FERROFLUID_DENSITY_ONLY)
            float4 normal = _MeshNormalTex.Load(texel);
            output.worldNormal = normal.xyz;
            output.spikeHeight = normal.w;
        #endif
            output.vertex = UnityWorldToClipPos(output.worldPosition);
            return output;
        #else
            return FerrofluidSurfaceVertex(input);
        #endif
        }

        // Validation renders this pass to read back the deformed surface's world positions.
        // It keeps the draw's own clip positions so a fullscreen blit covers the render target.
        FerrofluidSurfaceVaryings FerrofluidWorldPositionVertex(FerrofluidSurfaceInput input)
        {
            FerrofluidSurfaceVaryings output = FerrofluidSurfaceVertex(input);
            output.vertex = input.vertex;
            return output;
        }

        float4 FerrofluidWorldPositionFragment(FerrofluidSurfaceVaryings input) : SV_Target
        {
            // Validation mode 1 reads the deformed normal and spike film; 0 reads the world position.
            [branch]
            if (_ValidationOutput > 0.5)
            {
                return float4(normalize(input.worldNormal), input.spikeHeight);
            }

            return float4(input.worldPosition, 1.0);
        }

        // Floor shadow mask: the real deformed silhouette projected along the light onto the
        // floor. Reuses the production displacement path so the mask matches the rendered
        // mesh, then remaps clip space into the mask's world bounds. No normal/lighting work.
        float4 FerrofluidShadowMaskVertex(FerrofluidSurfaceInput input) : SV_POSITION
        {
            UNITY_SETUP_INSTANCE_ID(input);
        #if defined(FERROFLUID_MESH_POSITIONS)
            float3 localPosition = mul(unity_WorldToObject, float4(_MeshPositionTex.Load(FerrofluidMeshTexel(input.uv)).xyz, 1.0)).xyz;
        #else
            float3 localPosition = FerrofluidDisplacedSample(input.uv, true);
        #endif
            float3 worldPosition = mul(unity_ObjectToWorld, float4(localPosition, 1.0)).xyz;
            float2 hit = worldPosition.xz
                - ((worldPosition.y - _FerroMaskFloorY) * _FerroMaskSlope);
            float2 maskClip = (hit - _FerroMaskCenter) * _FerroMaskInvExtent;
#if UNITY_UV_STARTS_AT_TOP
            // ReadPixels and tex2D share bottom-left UV origin: negate clip-Y on APIs whose
            // clip space runs top-down so positive world Z maps to positive texture V.
            maskClip.y = -maskClip.y;
#endif
            return float4(maskClip.x, maskClip.y, 0.0, 1.0);
        }

        fixed4 FerrofluidShadowMaskFragment() : SV_Target
        {
            return fixed4(1.0, 1.0, 1.0, 1.0);
        }

        // Attenuates only the captured floor image where the body shadow mask covers the
        // reflection's floor hit, without fading out by fragment height.
        float FerrofluidReflectionShadowFactor(float3 worldPosition, float3 reflectionRay)
        {
            if (_FerrofluidReflectionShadowParameters.w < 0.5f
                || reflectionRay.y >= -0.0001f
                || worldPosition.y < _FerrofluidReflectionShadowParameters.x)
            {
                return 1.0f;
            }

            // Project the sample's reflection ray onto the floor plane inside the mask's
            // shared world bounds; hits outside the footprint keep full brightness.
            float floorDistance = (worldPosition.y - _FerrofluidReflectionShadowParameters.x) / -reflectionRay.y;
            float2 shadowHit = worldPosition.xz + (reflectionRay.xz * floorDistance);
            float2 shadowUV = (shadowHit - _FerrofluidReflectionShadowBounds.xy) * _FerrofluidReflectionShadowBounds.zw;
            if (shadowUV.x < 0.0f || shadowUV.x > 1.0f || shadowUV.y < 0.0f || shadowUV.y > 1.0f)
                return 1.0f;

            float coverage = _FerrofluidReflectionShadowMask.SampleLevel(sampler_FerrofluidMenuLightReflections, shadowUV, 0).r;
            return 1.0f - (_FerrofluidReflectionShadowParameters.z * coverage);
        }

        float3 FerrofluidSampleViewReflection(float3 worldPosition, float3 viewDirection, float3 lightingNormal)
        {
            // physical; artistic knobs were removed, so the room cube, feet patch, and the
            // procedural light atlas each arrive with their own slider strength.
            float3 reflectionRay = reflect(-viewDirection, lightingNormal);
            float inverseDownwardRay = rcp(max(-reflectionRay.y, 0.0001));
            float3 radiance = float3(0.0, 0.0, 0.0);
        #if defined(FERROFLUID_ROOM_REFLECTIONS)
            // Stretch room depth around the capture viewpoint so both ends of the room move outward.
            float3 roomPosition = worldPosition;
            roomPosition.z += (worldPosition.z - _FerrofluidRoomCapturePosition.z) * _FerrofluidRoomCapturePosition.w;
            float3 roomRay = reflectionRay;
            roomRay.z += reflectionRay.z * _FerrofluidRoomCapturePosition.w;

            float floorT = (worldPosition.y - _FerrofluidFloorReflectionY) * inverseDownwardRay;
            float2 floorHit = roomPosition.xz + floorT * roomRay.xz;
            float2 floorUV = (floorHit - _FerrofluidFloorReflectionBounds.xy) * _FerrofluidFloorReflectionBounds.zw;
            float floorValid =
                worldPosition.y > _FerrofluidFloorReflectionY
                && reflectionRay.y < -0.0001
                && floorUV.x >= 0.0 && floorUV.x <= 1.0
                && floorUV.y >= 0.0 && floorUV.y <= 1.0
                ? 1.0 : 0.0;
            float reflectionShadow = FerrofluidReflectionShadowFactor(worldPosition, reflectionRay);
            float3 floorPatch = tex2Dgrad(_FerrofluidFloorReflection, floorUV, ddx(floorUV), ddy(floorUV)).rgb * floorValid * _FerrofluidReflectionStrengths.y * reflectionShadow;

            // The horizon band is baked into the room cubemap; the opaque floor at
            // _FerrofluidRoomFloorY reprojects downward rays to the captured ground.
            float roomFloorY = _FerrofluidRoomFloorY;
            bool roomFloorHit = worldPosition.y >= roomFloorY && reflectionRay.y < -0.0001;
            float floorDistance = roomFloorHit ? (worldPosition.y - roomFloorY) / (-reflectionRay.y) : 1e9;
            float3 groundCaptureDirection = float3(0.0, -1.0, 0.0);
            if (roomFloorHit)
                groundCaptureDirection = normalize(roomPosition + floorDistance * roomRay - _FerrofluidRoomCapturePosition.xyz);

            // Far room: sign plane first, ground reprojection when floor-blocked, else ray.
            float planeDenominator = dot(roomRay, _FerrofluidRoomLogoPlane.xyz);
            float planeT = abs(planeDenominator) > 1e-6
                ? -(dot(roomPosition, _FerrofluidRoomLogoPlane.xyz) + _FerrofluidRoomLogoPlane.w) / planeDenominator
                : -1.0;
            bool planeHit = planeT > 0.0001 && planeT < floorDistance;
            float3 farDirection;
            if (planeHit)
                farDirection = normalize(roomPosition + planeT * roomRay - _FerrofluidRoomCapturePosition.xyz);
            else if (roomFloorHit)
                farDirection = groundCaptureDirection;
            else
                farDirection = roomRay;
            float3 farRoom = texCUBE(_FerrofluidRoomEnvironment, farDirection).rgb;
            // Rays that reach the room floor take the body shadow; nearer sign hits and
            // rays that miss the floor keep the unattenuated capture.
            if (roomFloorHit && !planeHit)
                farRoom *= reflectionShadow;

            radiance = farRoom * _FerrofluidReflectionStrengths.x + floorPatch;
        #else
            // The legacy JPG import ships gamma-encoded; convert so the same linear HDR add works.
            // NOREF keeps procedural lights live but must not fall back to the legacy JPG.
        #if !defined(FERROFLUID_NO_REFLECTIONS)
            radiance = GammaToLinearSpace(FerrofluidSampleEnvironment(reflectionRay)) * _FerrofluidReflectionStrengths.x;
        #endif
        #endif
            // Procedural light atlases stay live without the optional room pack; FERROFLUID_NO_REFLECTIONS
            // only suppresses the captured room and feet patch above.
            [branch]
            if (_FerrofluidMenuLightCount > 0)
            {
                // Each saved light contributes its local-space reference plane; the collection
                // replaces the single-map legacy path while active.
                float3 collection = float3(0.0, 0.0, 0.0);
                [unroll]
                for (int lightIndex = 0; lightIndex < 8; lightIndex++)
                {
                    if (lightIndex >= _FerrofluidMenuLightCount)
                        break;
                    if (_FerrofluidMenuLightFlags[lightIndex].x < 0.5)
                        continue;
                    float3 localOrigin = mul(_FerrofluidMenuLightWorldToLocal[lightIndex], float4(worldPosition, 1.0)).xyz;
                    float3 localRay = mul(_FerrofluidMenuLightWorldToLocal[lightIndex], float4(reflectionRay, 0.0)).xyz;
                    float denominator = localRay.y;
                    denominator = abs(denominator) < 0.0001 ? (denominator >= 0.0 ? 0.0001 : -0.0001) : denominator;
                    float hitT = -localOrigin.y / denominator;
                    float3 localHit = localOrigin + hitT * localRay;
                    float4 lightBounds = _FerrofluidMenuLightBounds[lightIndex];
                    float2 lightUV = (localHit.xz - lightBounds.xy) * lightBounds.zw;
                    float2 lightUVx = ddx(lightUV);
                    float2 lightUVy = ddy(lightUV);
                    // Sampling inside the hit-test branch returns black in the room-disabled D3D11 variants.
                #if defined(FERROFLUID_SPLIT_MENU_LIGHT_REFLECTIONS)
                    float3 lightSample = FerrofluidSampleMenuLightBank(lightIndex, lightUV, lightUVx, lightUVy);
                #else
                    float3 lightSample = _FerrofluidMenuLightReflections.SampleGrad(sampler_FerrofluidMenuLightReflections, float3(lightUV, lightIndex), lightUVx, lightUVy).rgb;
                #endif
                    [branch]
                    if (abs(localRay.y) > 0.0001 && hitT > 0.0 && all(lightUV >= 0.0) && all(lightUV <= 1.0))
                    {
                        // A floor light's vertical faces emit more than its top. Approximate the
                        // directional response with cos^2 against the local in-plane side
                        // normal so the reflected floor reads bright at grazing angles.
                        if (_FerrofluidMenuLightFlags[lightIndex].y > 0.0)
                        {
                            float slope = _FerrofluidMenuLightFlags[lightIndex].z * localHit.x;
                            float sideDot = slope * localRay.x - localRay.z;
                            float sideWeight = saturate(sideDot * sideDot / (1.0 + slope * slope));
                            lightSample *= 1.0 + _FerrofluidMenuLightFlags[lightIndex].y * sideWeight;
                        }

                        collection += lightSample;
                    }
                }
                float3 collectionLuma = dot(collection, float3(0.2126, 0.7152, 0.0722)).xxx;
                radiance += lerp(collectionLuma, collection, _FerrofluidReflectionStrengths.w) * _FerrofluidReflectionStrengths.z;
            }
            else if (_FerrofluidParabolaReflectionEnabled > 0.5)
            {
                float lightT = (worldPosition.y - _FerrofluidParabolaReflectionY) * inverseDownwardRay;
                float2 lightHit = worldPosition.xz + lightT * reflectionRay.xz;
                float2 lightUV = (lightHit - _FerrofluidParabolaReflectionBounds.xy) * _FerrofluidParabolaReflectionBounds.zw;
                float lightValid =
                    worldPosition.y > _FerrofluidParabolaReflectionY
                    && reflectionRay.y < -0.0001
                    && lightUV.x >= 0.0 && lightUV.x <= 1.0
                    && lightUV.y >= 0.0 && lightUV.y <= 1.0
                    ? 1.0 : 0.0;
                float3 parabola = tex2Dgrad(_FerrofluidParabolaReflection, lightUV, ddx(lightUV), ddy(lightUV)).rgb;
                float3 parabolaLuma = dot(parabola, float3(0.2126, 0.7152, 0.0722)).xxx;
                radiance += lerp(parabolaLuma, parabola, _FerrofluidReflectionStrengths.w) * lightValid * _FerrofluidReflectionStrengths.z;
            }

            return radiance;
        }

        float FerrofluidTorusReflectionShadowFactor(float2 uv)
        {
            [branch]
            if (_SurfaceShapeMode > 0.5 || (_TorusReflectionShadow.x <= 0.0 && _TorusReflectionShadow.y <= 0.0))
            {
                return 1.0;
            }

            float2 wrappedUv = frac(uv);
            float2 centerCurve = RoundedRectangleCenterline(wrappedUv.x);
            float2 outward = RoundedRectangleOutward(centerCurve);
            float2 tubeDirection = outward * cos(wrappedUv.y * 6.28318530718);
            float bottomWeight = smoothstep(0.0, 1.0, saturate(-tubeDirection.y));
            float rightWeight = smoothstep(0.0, 1.0, saturate(tubeDirection.x));
            return (1.0 - (saturate(_TorusReflectionShadow.x) * bottomWeight))
                * (1.0 - (saturate(_TorusReflectionShadow.y) * rightWeight));
        }

        float4 FerrofluidShadeSurface(FerrofluidSurfaceVaryings input, float facing, float3 cameraPosition)
        {
        #if defined(FERROFLUID_ENVIRONMENT_CAPTURE)
            clip(-1.0);
        #endif
            // Dither the fade because framebuffer alpha must stay zero to avoid bloom.
            #if defined(FERROFLUID_DITHER_FADE)
            [branch]
            if (_FadeAlpha < 0.999)
            {
                float fadeDither = frac(52.9829189 * frac(input.vertex.x * 0.06711056 + input.vertex.y * 0.00583715));
                clip(_FadeAlpha - fadeDither);
            }
            #endif

            [branch]
            if (_Exposure <= 0.000001)
            {
                return float4(_EmissionStrength.xxx, 0.0);
            }

            float3 viewDirection = normalize(cameraPosition - input.worldPosition);
            float3 surfaceDirection = normalize(input.worldNormal);
            float3 lightingNormal = facing < 0.0 ? -surfaceDirection : surfaceDirection;
            float3 reflectedEnvironment = FerrofluidSampleViewReflection(input.worldPosition, viewDirection, lightingNormal);
            float3 color = _FerrofluidBaseColor.rgb * _Exposure;

            [branch]
            if (_FerrofluidThinFilmStrength > 0.0)
            {
                float surfaceIncidence = 1.0 - saturate(abs(dot(surfaceDirection, viewDirection)));
                float thinFilmHeight = saturate((input.spikeHeight * _ThinFilmScale) + _ThinFilmOffset);
                float2 filmUv = float2(saturate(surfaceIncidence * _ThinFilmAngleRate), thinFilmHeight);
                float3 filmColor = tex2D(_ThinFilmTex, filmUv).rgb;
                float filmAlpha = lerp(0.18, 0.65, smoothstep(0.05, 0.85, surfaceIncidence));
                // Minified lookup mips mix brighter angles into the silhouette. Fade the film using the actual viewing angle.
                filmAlpha *= 1.0 - smoothstep(0.7, 1.0, surfaceIncidence);
                if (_SurfaceShapeMode > 0.5)
                {
                    // Fade the filtered tint when the lookup footprint spans a large part of a spike's color band.
                    float2 filmDx = ddx(filmUv) * _ThinFilmTex_TexelSize.zw;
                    float2 filmDy = ddy(filmUv) * _ThinFilmTex_TexelSize.zw;
                    float footprintSquared = max(dot(filmDx, filmDx), dot(filmDy, filmDy));
                    filmAlpha *= lerp(1.0, 0.55, smoothstep(256.0, 4096.0, footprintSquared));
                }

                color += GammaToLinearSpace(filmColor * filmAlpha) * _FerrofluidThinFilmStrength * _Exposure;
            }

            // Fixed two-sided Fresnel: Cull Off means wound normals can flip, so use the
            // absolute incidence. Front reflections weight the reflectivity master;
            // grazing peaks at 1 + 1.62 like the approved prototype.
            float incidence = 1.0 - saturate(abs(dot(lightingNormal, viewDirection)));
            float incidence2 = incidence * incidence;
            float reflectionGain = 1.0 + (1.62 * incidence2 * incidence2 * incidence);
            float torusReflectionShadow = FerrofluidTorusReflectionShadowFactor(input.surfaceUv);
            color += reflectedEnvironment * torusReflectionShadow * _Reflectivity * reflectionGain * _Exposure;
            color += _EmissionStrength;

            // Beat Saber's bloom prefilter multiplies RGB by alpha. Zero alpha keeps the surface out of bloom.
            return float4(color, 0.0);
        }

        // Filtered bicubic sample of the baked continuous normal/film cache (beauty path only).
        float4 FerrofluidSampleSurfaceCache(sampler2D cacheTexture, float2 uv)
        {
            float size = _SurfaceNormalLogicalSize;
            float2 q = uv * size - 0.5;
            float2 b = floor(q);
            float4 wx = FerrofluidBsplineWeights(frac(q.x));
            float4 wy = FerrofluidBsplineWeights(frac(q.y));
            float2 gx = float2(wx.x + wx.y, wx.z + wx.w);
            float2 gy = float2(wy.x + wy.y, wy.z + wy.w);
            float2 ox = float2(-1 + wx.y / gx.x, 1 + wx.w / gx.y);
            float2 oy = float2(-1 + wy.y / gy.x, 1 + wy.w / gy.y);
            float4 sum = 0;
            float inv = _SurfaceNormalTex_TexelSize.x;
            for (int i = 0; i < 2; i++)
            {
                for (int j = 0; j < 2; j++)
                {
                    float2 pos = float2(b.x + ox[i] + 2.5, b.y + oy[j] + 2.5) * inv;
                    sum += tex2D(cacheTexture, pos) * (gx[i] * gy[j]);
                }
            }
            return sum;
        }

        float4 FerrofluidSampleNormalCache(float2 uv)
        {
            return FerrofluidSampleSurfaceCache(_SurfaceNormalTex, uv);
        }

        struct FerrofluidNormalCacheVaryings
        {
            float4 vertex : SV_POSITION;
            float2 uv : TEXCOORD0;
        };

        FerrofluidNormalCacheVaryings FerrofluidNormalCacheVertex(uint vertexId : SV_VertexID)
        {
            FerrofluidNormalCacheVaryings output;
            float2 uv = float2((vertexId << 1) & 2, vertexId & 2);
            output.uv = uv;
            float2 clip = uv * 2 - 1;
            #if UNITY_UV_STARTS_AT_TOP
            clip.y = -clip.y;
            #endif
            output.vertex = float4(clip, 0, 1);
            return output;
        }

        struct FerrofluidNormalCacheOutput
        {
            float4 normal : SV_Target0;
            float4 position : SV_Target1;
        };

        FerrofluidNormalCacheOutput FerrofluidNormalCacheFragment(FerrofluidNormalCacheVaryings input)
        {
            float size = _SurfaceNormalLogicalSize;
            float2 queryUv = (input.uv * (size + 4) - 2) / size;
            FerrofluidSurfaceInput surfaceInput = (FerrofluidSurfaceInput)0;
            surfaceInput.uv = SurfaceHeightUv(queryUv);
            FerrofluidSurfaceVaryings exact = FerrofluidSurfaceVertex(surfaceInput);
            FerrofluidNormalCacheOutput output;
            output.normal = float4(exact.worldNormal, exact.spikeHeight);
            output.position = float4(exact.worldPosition, 0);
            return output;
        }

        struct FerrofluidMeshBakeOutput
        {
            float4 position : SV_Target0;
        #if defined(FERROFLUID_DENSITY_ONLY)
            float4 normal : SV_Target1;
        #endif
        };

        FerrofluidMeshBakeOutput FerrofluidBakeMeshPosition(FerrofluidNormalCacheVaryings input)
        {
            // D3D11 SV_POSITION and Texture2D.Load address the same integer texels.
            // Read the same CPU-generated coordinates as the mesh, including its rounding.
            int2 texel = int2(input.vertex.xy) + _MeshPositionCoordinateOffset;
            float2 uv = float2(_MeshPositionCoordinates[texel.x], _MeshPositionCoordinates[texel.y]);
            FerrofluidMeshBakeOutput output;
        #if defined(FERROFLUID_DENSITY_ONLY)
            // Preserve the same analytical shading inputs that the plain-fluid vertex shader computes.
            FerrofluidSurfaceInput surfaceInput = (FerrofluidSurfaceInput)0;
            surfaceInput.uv = uv;
            FerrofluidSurfaceVaryings displaced = FerrofluidSurfaceVertex(surfaceInput);
            output.position = float4(displaced.worldPosition, 1.0);
            output.normal = float4(displaced.worldNormal, displaced.spikeHeight);
        #else
            output.position = float4(FerrofluidDisplacedWorldSample(uv, false), 1.0);
        #endif
            return output;
        }

        struct FerrofluidResolvedTapOutput
        {
            float4 offsetDensity : SV_Target0;
            float film : SV_Target1;
        };

        FerrofluidResolvedTapOutput FerrofluidResolveSurfaceTapsFragment(FerrofluidNormalCacheVaryings input)
        {
            float2 tapUv = (floor(input.vertex.xy) + 0.5) * _HeightMapTex_TexelSize.xy;
            float4 height = tex2Dlod(_HeightMapTex, float4(tapUv, 0.0, 0.0));
            float bulgeFieldStrength = min(_MagneticFieldStrength, _MagnetHeightStrengthCap);
            float globalSpikeFlatten = _SurfaceShapeMode > 0.5
                ? saturate(_PrimitiveGlobalSpikeFlatten * bulgeFieldStrength)
                : 0.0;
            float2 particleUv = FerrofluidParticleUv((int)round(height.g));
            float3 direction;
            float instantHeightScale;
            float sharpening;
            SpikeDeformation(particleUv, direction, instantHeightScale, sharpening);
            float spring = tex2Dlod(_SpringStateTex, float4(particleUv, 0.0, 0.0)).x;
            float selectedHeight = lerp(height.r, height.a, sharpening) * _SpikesEnabled;
            float3 tapOffset = direction * selectedHeight * spring * _FluidHeightScale * (1.0 - globalSpikeFlatten);
            float lutHeightScale = _SurfaceShapeMode > 0.5 ? max(spring - 0.26, 0.0) : spring;
            float tapFilm = selectedHeight * lutHeightScale * (1.0 - globalSpikeFlatten);
            FerrofluidResolvedTapOutput output;
            output.offsetDensity = float4(tapOffset, height.b);
            output.film = tapFilm;
            return output;
        }

        float4 FerrofluidDepthFragment(FerrofluidSurfaceVaryings input) : SV_Target
        {
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            // Fading and environment capture must not fill discarded pixels with depth.
            #if defined(FERROFLUID_DITHER_FADE) || defined(FERROFLUID_ENVIRONMENT_CAPTURE)
            clip(-1.0);
            #endif
            return 0.0;
        }

        #if !defined(FERROFLUID_DITHER_FADE) && !defined(FERROFLUID_ENVIRONMENT_CAPTURE)
        [earlydepthstencil]
        #endif
        float4 FerrofluidSurfaceFragment(FerrofluidSurfaceVaryings input, fixed facing : VFACE) : SV_Target
        {
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            // Each eye needs its own view direction for reflections and thin-film highlights.
            #if defined(USING_STEREO_MATRICES)
            float3 cameraPosition = unity_StereoWorldSpaceCameraPos[unity_StereoEyeIndex];
            #else
            float3 cameraPosition = _WorldSpaceCameraPos.xyz;
            #endif
            #if defined(FERROFLUID_CACHED_NORMALS)
            float3 fieldPosition = FerrofluidSampleSurfaceCache(_SurfacePositionTex, input.surfaceUv).xyz;
            // The corrected UV can leave the chart; fold it like the bake's padding queries.
            input.surfaceUv = SurfaceHeightUv(FerrofluidCorrectSurfaceUv(input.surfaceUv, input.worldPosition, fieldPosition, cameraPosition, _SurfaceNormalLogicalSize));
            float4 cachedNormal = FerrofluidSampleNormalCache(input.surfaceUv);
            input.worldNormal = cachedNormal.rgb;
            input.spikeHeight = cachedNormal.a;
            #endif
            return FerrofluidShadeSurface(input, facing, cameraPosition);
        }

        struct FerrofluidShadingInput
        {
            float4 vertex : POSITION;
            float3 normal : NORMAL;
            float2 uv : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        FerrofluidSurfaceVaryings FerrofluidShadingValidationVertex(FerrofluidShadingInput input)
        {
            UNITY_SETUP_INSTANCE_ID(input);
            FerrofluidSurfaceVaryings output;
            UNITY_INITIALIZE_OUTPUT(FerrofluidSurfaceVaryings, output);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
            output.vertex = input.vertex;
            output.worldPosition = _ValidationWorldOffset;
            output.worldNormal = input.normal;
            output.spikeHeight = input.uv.y;
            output.surfaceUv = input.uv;
            return output;
        }

        float4 FerrofluidShadingValidationFragment(FerrofluidSurfaceVaryings input) : SV_Target
        {
            // Raw linear reflection for the marker-value oracle; display gamma would corrupt the
            // constant slice colors the GPU fixtures compare.
            if (_ValidationOutput > 3.5)
                return float4(FerrofluidSampleViewReflection(_ValidationWorldPosition, normalize(_ValidationCameraPosition - _ValidationWorldPosition), normalize(input.worldNormal)), 1.0);

            if (_ValidationOutput > 1.5)
            {
                // The raw reflection seam reports display gamma like the legacy callers.
                return float4(FerrofluidRoomColor(FerrofluidSampleViewReflection(_ValidationWorldPosition, normalize(_ValidationCameraPosition - input.worldPosition), normalize(input.worldNormal))), 1.0);
            }

            return FerrofluidShadeSurface(input, 1.0, _ValidationCameraPosition);
        }
        ENDCG

        Pass
        {
            Name "FERROFLUID_DEPTH_PREPASS"
            Tags { "LightMode"="Always" }
            Cull Off
            ZWrite On
            ZTest LEqual
            ColorMask 0
            CGPROGRAM
            #pragma vertex FerrofluidMeshVertex
            #pragma multi_compile_local_vertex _ FERROFLUID_PRIMITIVE_ATLAS
            #pragma multi_compile_local_vertex _ FERROFLUID_RESOLVED_TAPS
            #pragma fragment FerrofluidDepthFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_local _ FERROFLUID_CACHED_DEFORMATION
            #pragma multi_compile_local _ FERROFLUID_CACHED_NORMALS
            #pragma multi_compile_local _ FERROFLUID_DITHER_FADE
            #pragma multi_compile_local _ FERROFLUID_DENSITY_ONLY
            #pragma multi_compile _ FERROFLUID_ENVIRONMENT_CAPTURE
            #pragma multi_compile_local_vertex _ FERROFLUID_MESH_POSITIONS
            ENDCG
        }

        // Only Graphics.Blit should run this pass. A custom LightMode prevents a second draw during normal rendering.
        Pass
        {
            Name "FERROFLUID_HEIGHT_SPRING"
            Tags { "LightMode"="FerrofluidHeightSpring" }
            Cull Off
            ZWrite Off
            ZTest Always

            CGPROGRAM
            #pragma vertex FerrofluidSpringVertex
            #pragma fragment FerrofluidHeightSpringFragment
            #pragma multi_compile_local_fragment _ FERROFLUID_SITE_VELOCITY
            ENDCG
        }

        Pass
        {
            Name "FERROFLUID_SITE_DEFORMATION"
            Tags { "LightMode"="FerrofluidSiteDeformation" }
            Cull Off
            ZWrite Off
            ZTest Always

            CGPROGRAM
            #pragma vertex FerrofluidSpringVertex
            #pragma fragment FerrofluidSiteDeformationFragment
            ENDCG
        }

        Pass
        {
            Name "FERROFLUID_SITE_BULGE"
            Tags { "LightMode"="FerrofluidSiteBulge" }
            Cull Off
            ZWrite Off
            ZTest Always

            CGPROGRAM
            #pragma vertex FerrofluidSpringVertex
            #pragma fragment FerrofluidSiteBulgeFragment
            ENDCG
        }

        // Only the native validation harness draws this pass via an explicit pass index. A custom
        // LightMode keeps it out of the game's normal rendering.
        Pass
        {
            Name "FERROFLUID_WORLD_POSITION"
            Tags { "LightMode"="FerrofluidWorldPosition" }
            Cull Off
            ZWrite Off
            ZTest Always

            CGPROGRAM
            #pragma vertex FerrofluidWorldPositionVertex
            #pragma multi_compile_local_vertex _ FERROFLUID_PRIMITIVE_ATLAS
            #pragma fragment FerrofluidWorldPositionFragment
            #pragma multi_compile_local _ FERROFLUID_CACHED_DEFORMATION
            #pragma multi_compile_local _ FERROFLUID_DENSITY_ONLY
            ENDCG
        }

        Pass
        {
            Name "FERROFLUID_SHADING_VALIDATION"
            Tags { "LightMode"="FerrofluidShadingValidation" }
            Cull Off
            ZWrite Off
            ZTest Always

            CGPROGRAM
            #pragma vertex FerrofluidShadingValidationVertex
            #pragma fragment FerrofluidShadingValidationFragment
            #pragma multi_compile_local _ FERROFLUID_DITHER_FADE
            #pragma multi_compile _ FERROFLUID_ROOM_REFLECTIONS FERROFLUID_NO_REFLECTIONS
            #pragma multi_compile _ FERROFLUID_SPLIT_MENU_LIGHT_REFLECTIONS
            #pragma multi_compile _ FERROFLUID_ENVIRONMENT_CAPTURE
            ENDCG
        }

        // Only the floor shadow mask command buffer draws this pass via an explicit pass
        // index. A custom LightMode keeps it out of the game's normal rendering, and the
        // offscreen mask target stays mono with no instancing variants.
        Pass
        {
            Name "FERROFLUID_SHADOW_MASK"
            Tags { "LightMode" = "FerrofluidShadowMask" }
            Cull Off
            ZWrite Off
            ZTest Always
            ColorMask R
            Blend Off

            CGPROGRAM
            #pragma vertex FerrofluidShadowMaskVertex
            #pragma multi_compile_local_vertex _ FERROFLUID_PRIMITIVE_ATLAS
            #pragma multi_compile_local_vertex _ FERROFLUID_RESOLVED_TAPS
            #pragma fragment FerrofluidShadowMaskFragment
            #pragma multi_compile_local _ FERROFLUID_CACHED_DEFORMATION
            #pragma multi_compile_local _ FERROFLUID_DENSITY_ONLY
            #pragma multi_compile_local_vertex _ FERROFLUID_MESH_POSITIONS
            ENDCG
        }

        // Bakes the continuous field normal + film into a padded cache texture. Driven by an
        // explicit DrawProcedural call only; never part of the camera's normal rendering.
        Pass
        {
            Name "FERROFLUID_SURFACE_NORMAL_CACHE"
            Tags { "LightMode"="FerrofluidSurfaceNormalCache" }
            Cull Off
            ZWrite Off
            ZTest Always

            CGPROGRAM
            #pragma vertex FerrofluidNormalCacheVertex
            #pragma multi_compile_local_fragment _ FERROFLUID_PRIMITIVE_ATLAS
            #pragma multi_compile_local_fragment _ FERROFLUID_RESOLVED_TAPS
            #pragma fragment FerrofluidNormalCacheFragment
            #pragma multi_compile_local _ FERROFLUID_CACHED_DEFORMATION
            ENDCG
        }

        // Keep the simulation blit slots unchanged by appending beauty after the utility passes.
        // Deformation can reverse local winding, so render both sides to avoid holes.
        Pass
        {
            Name "FERROFLUID_SURFACE"
            Cull Off
            ZWrite On
            ZTest LEqual

            CGPROGRAM
            #pragma vertex FerrofluidMeshVertex
            #pragma multi_compile_local_vertex _ FERROFLUID_PRIMITIVE_ATLAS
            #pragma multi_compile_local_vertex _ FERROFLUID_RESOLVED_TAPS
            #pragma fragment FerrofluidSurfaceFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_local _ FERROFLUID_CACHED_DEFORMATION
            #pragma multi_compile_local _ FERROFLUID_CACHED_NORMALS
            #pragma multi_compile_local _ FERROFLUID_DITHER_FADE
            #pragma multi_compile_local _ FERROFLUID_DENSITY_ONLY
            #pragma multi_compile _ FERROFLUID_ROOM_REFLECTIONS FERROFLUID_NO_REFLECTIONS
            #pragma multi_compile _ FERROFLUID_SPLIT_MENU_LIGHT_REFLECTIONS
            #pragma multi_compile _ FERROFLUID_ENVIRONMENT_CAPTURE
            #pragma multi_compile_local_vertex _ FERROFLUID_MESH_POSITIONS
            ENDCG
        }

        Pass
        {
            Name "FERROFLUID_BAKE_MESH_POSITIONS"
            Tags { "LightMode"="FerrofluidBakeMeshPositions" }
            Cull Off
            ZWrite Off
            ZTest Always
            CGPROGRAM
            #pragma vertex FerrofluidNormalCacheVertex
            #pragma multi_compile_local_fragment _ FERROFLUID_PRIMITIVE_ATLAS
            #pragma multi_compile_local_fragment _ FERROFLUID_RESOLVED_TAPS
            #pragma fragment FerrofluidBakeMeshPosition
            #pragma multi_compile_local _ FERROFLUID_CACHED_DEFORMATION
            #pragma multi_compile_local _ FERROFLUID_DENSITY_ONLY
            ENDCG
        }

        Pass
        {
            Name "FERROFLUID_RESOLVE_SURFACE_TAPS"
            Tags { "LightMode"="FerrofluidResolveSurfaceTaps" }
            Cull Off
            ZWrite Off
            ZTest Always
            CGPROGRAM
            #pragma vertex FerrofluidNormalCacheVertex
            #pragma fragment FerrofluidResolveSurfaceTapsFragment
            #pragma multi_compile_local _ FERROFLUID_CACHED_DEFORMATION
            ENDCG
        }

        Pass
        {
            Name "FERROFLUID_TIP_MOMENTUM"
            Tags { "LightMode"="FerrofluidTipMomentum" }
            Cull Off
            ZWrite Off
            ZTest Always
            CGPROGRAM
            #pragma vertex FerrofluidNormalCacheVertex
            #pragma fragment FerrofluidTipMomentumFragment
            ENDCG
        }
    }

    Fallback Off
}
