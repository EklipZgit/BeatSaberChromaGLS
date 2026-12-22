using System.Collections.Generic;
using UnityEngine;

namespace ChromaGLS.Settings
{
    // CPU copy of the cube and sphere deformation math. Keep it in sync with the surface shader.
    internal static class FerrofluidPrimitiveDeformation
    {
        internal static DeformationSettings EvaluateSettings(
            FerrofluidSurfaceShape shape,
            Config config,
            float sourceWorldScale)
        {
            Vector2 spikeShape = FerrofluidGpuSimulation.EvaluateSpikeShape(
                config.FerrofluidSpikeBaseSize,
                config.FerrofluidSpikeHeightScale);
            return new DeformationSettings
            {
                Roundness = FerrofluidEnvironmentObjects.EvaluateRoundness(shape, config),
                YawDegrees = FerrofluidEnvironmentObjects.EvaluateChartYawDegrees(shape, config),
                BulgeRadius = Mathf.Clamp(config.BulgeRadius, 0.1f, 3.2f) * sourceWorldScale,
                BulgeHeight = FerrofluidGpuSimulation.EvaluateBulgeHeight(shape, config.BulgeHeight, sourceWorldScale),
                SpikeMoundCurvature = Mathf.Clamp(config.FerrofluidSpikeMoundCurvature, 1f, 4f),
                SpikeHeightRadius = Mathf.Clamp(config.FerrofluidSpikeHeightRadius, 0.1f, 3.2f) * sourceWorldScale,
                SpikeTiltRadius = Mathf.Clamp(config.FerrofluidSpikeTiltRadius, 0.1f, 3.2f) * sourceWorldScale,
                PeakWidth = Mathf.Clamp(config.PeakWidth, 0.03f, 1f) * sourceWorldScale,
                DeadZoneRadius = Mathf.Clamp(config.MagnetHeightDeadZoneRadius, 0f, 0.5f) * sourceWorldScale,
                FluidHeightScale = spikeShape.y * sourceWorldScale,
                SpikeFactor = spikeShape.x,
                HeightFalloffExponent = Mathf.Clamp(config.HeightFalloffExponent, 0.25f, 8f),
                HeightGain = Mathf.Clamp(config.HeightGain, 0f, 4f),
                BackHeightLoss = Mathf.Clamp(config.BackHeightLoss, 0f, 4f),
                BackHeightFalloffExponent = Mathf.Clamp(config.BackHeightFalloffExponent, 0.05f, 8f),
                HeightStrengthCap = Mathf.Clamp01(config.MagnetHeightStrengthCap),
                MaximumHeight = Mathf.Clamp(config.MaximumHeight, 0.2f, 3f),
                MaximumTiltRadians = Mathf.Clamp(config.MaximumTiltDegrees, 0f, 85f) * Mathf.Deg2Rad,
                TiltPeakRadiusMultiplier = Mathf.Clamp(config.TiltPeakRadiusMultiplier, 0.1f, 1.5f),
                TiltReturnRadiusMultiplier = Mathf.Clamp(config.TiltReturnRadiusMultiplier, 0.2f, 3f),
                TiltRiseExponent = Mathf.Clamp(config.TiltRiseExponent, 0.25f, 6f),
                TiltReturnExponent = Mathf.Clamp(config.TiltReturnExponent, 0.25f, 6f),
                FlattenRadius = Mathf.Clamp(config.FerrofluidPrimitiveFlattenRadius, 0.05f, 2f),
                FlattenExponent = Mathf.Clamp(config.FerrofluidPrimitiveFlattenExponent, 0.25f, 6f),
                GlobalSpikeFlatten = Mathf.Clamp01(config.FerrofluidPrimitiveGlobalFlatten),
                SphereBulgeScale = Mathf.Clamp(config.FerrofluidSphereBulgeScale, 0f, 1.5f),
                CellMetric = FerrofluidGpuSimulation.EvaluatePrimitiveCellMetric(config.FerrofluidPrimitiveSpikeSize),
                SpikeBaseCutoff = FerrofluidGpuSimulation.EvaluateSpikeBaseCutoff(config.FerrofluidSpikeBaseCutoff),
                SpikesEnabled = config.FerrofluidSpikesEnabled ? 1f : 0f,
                SpringStrength = Mathf.Clamp(config.FerrofluidSpikeSpringStrength, 1f, 800f),
                SpringDamping = Mathf.Clamp(config.FerrofluidSpikeSpringDamping, 0f, 80f),
                QuadraticExtension = shape == FerrofluidSurfaceShape.RoundedCube,
            };
        }

        // Match FerrofluidSiteFrame, FerrofluidMagneticHeightTarget, and SpikeDeformation for closed shapes.
        // Return spike direction and target height, with apex sharpening in the out parameter.
        internal static Vector4 EvaluateSiteDeformation(
            DeformationSettings settings,
            FerrofluidSurfaceShape shape,
            Vector4 site,
            Vector3 magnetPosition,
            float magneticFieldStrength,
            out float apexSharpening,
            float heightAmplification = 1f)
        {
            Vector3 sitePosition = new(site.x, site.y, site.z);
            Vector3 siteDirection = sitePosition.normalized;
            Vector3 surfaceNormal = shape == FerrofluidSurfaceShape.Sphere
                ? siteDirection
                : FerrofluidEnvironmentObjects.EvaluateSurfaceNormalFromDirection(shape, siteDirection, settings.Roundness);
            Vector3 fieldVector = magnetPosition - sitePosition;
            float fieldDistance = fieldVector.magnitude;
            Vector3 fieldDirection = fieldVector / Mathf.Max(fieldDistance, 0.000001f);
            float radiusScale = 1f + Mathf.Clamp01((heightAmplification - 1f) / FerrofluidGrabPhysics.MagnetHeightBoost);
            fieldDistance /= radiusScale;
            float fieldFacing = Vector3.Dot(surfaceNormal, fieldDirection);
            Vector3 tangentField = fieldVector - (surfaceNormal * Vector3.Dot(fieldVector, surfaceNormal));
            float tangentFieldDistance = tangentField.magnitude / radiusScale;

            float heightFieldDistance = Mathf.Max(fieldDistance - settings.DeadZoneRadius, 0f);
            float normalizedHeightFieldDistance = heightFieldDistance / settings.SpikeHeightRadius;
            float heightFieldStrength = Mathf.Min(magneticFieldStrength, settings.HeightStrengthCap);
            float compactEnvelope = BulgeEnvelope(normalizedHeightFieldDistance, settings.HeightFalloffExponent);
            float exponentialPeak = Mathf.Exp(-Mathf.Pow(
                heightFieldDistance / settings.PeakWidth,
                settings.HeightFalloffExponent));
            float frontUnitResponse = Mathf.Max(fieldFacing, 0f) * compactEnvelope * exponentialPeak;
            float frontFieldResponse = heightFieldStrength * frontUnitResponse;
            float frontHeightGain = settings.HeightGain
                * heightAmplification
                * heightFieldStrength
                * EvaluateSpikeMoundResponse(frontUnitResponse, settings.SpikeMoundCurvature);
            float primitiveBackHeightRadius = settings.SpikeHeightRadius * settings.FlattenRadius;
            float normalizedBackHeightDistance = heightFieldDistance / Mathf.Max(primitiveBackHeightRadius, 0.000001f);
            float backFieldResponse = heightFieldStrength
                * Mathf.Pow(
                    Mathf.Max(0f, 1f - normalizedBackHeightDistance),
                    settings.FlattenExponent * (settings.BackHeightFalloffExponent / 2.65f));
            float backHeightLoss = settings.BackHeightLoss * heightAmplification * Mathf.Max(-fieldFacing, 0f) * backFieldResponse;
            float primitiveMaximumHeight = 0.44f
                + (heightAmplification * (Mathf.Min(settings.MaximumHeight, 1.37f) - 0.44f));
            float heightTarget = Mathf.Clamp(
                0.44f + frontHeightGain - backHeightLoss,
                0.03f,
                primitiveMaximumHeight);
            apexSharpening = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((frontFieldResponse - 0.25f) / 0.35f));

            float tangentLength = tangentField.magnitude;
            Vector3 tangentAwayFromField = tangentLength > 0.000001f
                ? -tangentField / tangentLength
                : Vector3.zero;
            float tiltPeakDistance = Mathf.Max(settings.SpikeTiltRadius * settings.TiltPeakRadiusMultiplier, 0.000001f);
            float tiltReturnDistance = Mathf.Max(
                settings.SpikeTiltRadius * settings.TiltReturnRadiusMultiplier,
                tiltPeakDistance + 0.000001f);
            float normalizedTiltRise = Mathf.Clamp01(tangentFieldDistance / tiltPeakDistance);
            float tiltAngle = settings.MaximumTiltRadians * Mathf.Pow(normalizedTiltRise, settings.TiltRiseExponent);
            float tiltReturnBase = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(
                (tangentFieldDistance - tiltPeakDistance) / (tiltReturnDistance - tiltPeakDistance)));
            float tiltReturn = Mathf.Pow(tiltReturnBase, settings.TiltReturnExponent);
            float magnetEngagement = Mathf.Clamp01(magneticFieldStrength);
            float fieldAxisWeight = tiltReturn
                * magnetEngagement
                * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((fieldFacing + 0.2f) / 0.65f));
            float clampedAngle = Mathf.Min(tiltAngle * fieldAxisWeight, settings.MaximumTiltRadians);
            Vector3 spikeDirection = (
                (surfaceNormal * Mathf.Cos(clampedAngle))
                + (tangentAwayFromField * Mathf.Sin(clampedAngle))).normalized;
            return new Vector4(spikeDirection.x, spikeDirection.y, spikeDirection.z, heightTarget);
        }

        // CPU mirror of the surface shader's FerrofluidPrimitiveNormalInertialAcceleration: the
        // outward constraint load from body linear, angular, centrifugal, and Coriolis
        // acceleration, accounting for the normal acceleration required by relative surface flow.
        internal static float EvaluateNormalInertialAcceleration(
            DeformationSettings settings,
            FerrofluidSurfaceShape shape,
            Vector3 position,
            Vector3 relativeVelocity,
            Vector3 linearAcceleration,
            Vector3 angularVelocity,
            Vector3 angularAcceleration)
        {
            Vector3 normal = shape == FerrofluidSurfaceShape.Sphere
                ? position.normalized
                : FerrofluidEnvironmentObjects.EvaluateSurfaceNormalFromDirection(shape, position.normalized, settings.Roundness);
            Vector3 acceleration = -linearAcceleration
                - Vector3.Cross(angularAcceleration, position)
                - Vector3.Cross(angularVelocity, Vector3.Cross(angularVelocity, position))
                - (2f * Vector3.Cross(angularVelocity, relativeVelocity));

            float exponent = shape == FerrofluidSurfaceShape.Sphere ? 2f : Mathf.Lerp(8f, 2f, Mathf.Clamp01(settings.Roundness));
            float curvature;
            if (exponent <= 2f)
            {
                curvature = Vector3.Dot(relativeVelocity, relativeVelocity) / position.magnitude;
            }
            else
            {
                Vector3 powered = new(
                    Mathf.Pow(Mathf.Abs(position.x), exponent - 2f),
                    Mathf.Pow(Mathf.Abs(position.y), exponent - 2f),
                    Mathf.Pow(Mathf.Abs(position.z), exponent - 2f));
                Vector3 gradient = new(
                    Mathf.Pow(Mathf.Abs(position.x), exponent - 1f),
                    Mathf.Pow(Mathf.Abs(position.y), exponent - 1f),
                    Mathf.Pow(Mathf.Abs(position.z), exponent - 1f));
                curvature = (exponent - 1f)
                    * Vector3.Dot(powered, Vector3.Scale(relativeVelocity, relativeVelocity))
                    / gradient.magnitude;
            }

            return Vector3.Dot(acceleration, normal) + curvature;
        }

        // CPU mirror of the surface shader's inertial material: compression follows the soft
        // 2k*x linear spring while extension keeps a stiff 20k*x plus a progressive nonlinear
        // term (cube 200k*x^2 for visible spin-height gradient, sphere 400k*x^3 calibration),
        // and only the body floor limits it. The static offset solves that = 0.5*load/h.
        internal static float EvaluateInertialHeightTarget(
            DeformationSettings settings,
            float magneticTarget,
            float normalAcceleration)
        {
            float localHeightPerSpringUnit = settings.FluidHeightScale * FerrofluidGpuSimulation.HeightFactorValue;
            float offset = SolveInertialOffset(
                (normalAcceleration <= 0f ? 2f : 20f) * settings.SpringStrength,
                (settings.QuadraticExtension ? 200f : 400f) * settings.SpringStrength,
                0.5f * normalAcceleration / localHeightPerSpringUnit,
                settings.QuadraticExtension);
            return Mathf.Max(0.03f, magneticTarget + offset);
        }

        // CPU mirror of the surface shader's combined spring step: x carries the combined render
        // height, y the magnetic velocity, and zw the separate inertial offset and velocity. The
        // magnetic spring integrates toward its own target while the inertial channel adds the
        // progressive material response on top.
        internal static Vector4 StepPrimitiveSpring(
            DeformationSettings settings,
            Vector4 state,
            float magneticTarget,
            float normalAcceleration,
            float deltaTimeMilliseconds)
        {
            Vector2 magnetic = StepSpring(
                new Vector2(state.x - state.z, state.y),
                magneticTarget,
                settings.SpringStrength,
                settings.SpringDamping,
                deltaTimeMilliseconds);
            float deltaTime = deltaTimeMilliseconds * 0.001f;
            float external = 0.5f * normalAcceleration / (settings.FluidHeightScale * FerrofluidGpuSimulation.HeightFactorValue);
            float positive = Mathf.Max(state.z, 0f);
            float oldLinear = (state.z < 0f ? 2f : 20f) * settings.SpringStrength;
            float restoring = (oldLinear * state.z)
                + ((settings.QuadraticExtension ? 200f : 400f) * settings.SpringStrength
                    * positive * positive * (settings.QuadraticExtension ? 1f : positive));
            float slope = oldLinear + (settings.QuadraticExtension
                ? 400f * settings.SpringStrength * positive
                : 1200f * settings.SpringStrength * positive * positive);
            float damping = settings.SpringDamping;
            if (state.z * (external - restoring) < 0f && (state.z < 0f || external >= 0f))
                damping *= 1f + (0.05f * slope);
            float constant = ((1f + (damping * deltaTime)) * state.z)
                + (state.w * deltaTime)
                + (external * deltaTime * deltaTime);
            float linear = 1f + (damping * deltaTime) + ((constant <= 0f ? 2f : 20f) * settings.SpringStrength * deltaTime * deltaTime);
            float nonlinear = (settings.QuadraticExtension ? 200f : 400f) * settings.SpringStrength * deltaTime * deltaTime;
            float offset = SolveInertialOffset(linear, nonlinear, constant, settings.QuadraticExtension);
            float inertialVelocity = (offset - state.z) / deltaTime;

            // The fluid cannot invert through the body, so only the lower contact clamps the offset.
            float minOffset = 0.03f - magnetic.x;
            if (offset < minOffset)
            {
                offset = minOffset;
                inertialVelocity = Mathf.Max(inertialVelocity, 0f);
            }

            return new Vector4(magnetic.x + offset, magnetic.y, offset, inertialVelocity);
        }

        // Solve linear*x + nonlinear*x^p = constant: linear division for nonpositive constant,
        // the closed quadratic root for the cube's 200k*x^2 extension law, otherwise Newton
        // from the smaller monotone cubic bound for the sphere's 400k*x^3 calibration.
        private static float SolveInertialOffset(float linear, float nonlinear, float constant, bool quadraticExtension)
        {
            if (constant <= 0f)
                return constant / linear;
            if (quadraticExtension)
                return (2f * constant) / (linear + Mathf.Sqrt((linear * linear) + (4f * nonlinear * constant)));
            float next = Mathf.Min(constant / linear, Mathf.Pow(constant / nonlinear, 1f / 3f));
            for (int iteration = 0; iteration < 4; iteration++)
            {
                next -= ((linear * next) + (nonlinear * next * next * next) - constant)
                    / (linear + (3f * nonlinear * next * next));
            }

            return next;
        }

        internal static float EvaluateSpikeMoundResponse(float response, float curvature)
        {
            return 1f - Mathf.Pow(1f - Mathf.Clamp01(response), curvature);
        }

        // Match the height map's .gb channels: choose the nearest site after normalizing distance by its spacing.
        internal static int EvaluateTexelSiteOwner(
            DeformationSettings settings,
            FerrofluidSurfaceShape shape,
            int texelX,
            int texelY,
            Vector4[] sites)
        {
            int mapSize = FerrofluidGpuSimulation.PrimitiveHeightMapSize;
            int clampedX = Mathf.Clamp(texelX, 0, mapSize - 1);
            int clampedY = Mathf.Clamp(texelY, 0, mapSize - 1);
            Vector2 texelUv = new((clampedX + 0.5f) / mapSize, (clampedY + 0.5f) / mapSize);
            Vector3 surfacePoint = FerrofluidEnvironmentObjects.EvaluateSurfacePosition(
                shape,
                texelUv,
                settings.Roundness,
                settings.YawDegrees);
            int owner = 0;
            float nearestDistance = float.MaxValue;
            for (int index = 0; index < sites.Length; index++)
            {
                Vector4 site = sites[index];
                float distance = (Vector3.Distance(surfacePoint, new Vector3(site.x, site.y, site.z)) / Mathf.Max(site.w, 0.0001f))
                    * settings.CellMetric
                    * FerrofluidGpuSimulation.HeightMapScaleFactor;
                if (distance < nearestDistance)
                {
                    nearestDistance = distance;
                    owner = index;
                }
            }

            return owner;
        }

        internal static Vector2 StepSpring(
            Vector2 state,
            float target,
            float springStrength,
            float springDamping,
            float deltaTimeMilliseconds)
        {
            float deltaTime = deltaTimeMilliseconds * 0.001f;
            float velocity = state.y + ((((target - state.x) * springStrength) - (state.y * springDamping)) * deltaTime);
            return new Vector2(state.x + (velocity * deltaTime), velocity);
        }

        // Blend the four height-map texels' spike frames so adjacent cells remain continuous at different heights.
        internal static void EvaluateDeformationFrame(
            DeformationSettings settings,
            FerrofluidSurfaceShape shape,
            Vector2 heightUv,
            Vector4[] deformations,
            float[] apexSharpenings,
            float[] springScales,
            int[] texelOwners,
            out Vector3 spikeDirection,
            out float magneticHeightScale,
            out float apexSharpening)
        {
            EvaluateFrameTexels(
                heightUv,
                texelOwners,
                out int owner00,
                out int owner10,
                out int owner01,
                out int owner11,
                out float fracX,
                out float fracY);
            Vector3 direction00 = new(deformations[owner00].x, deformations[owner00].y, deformations[owner00].z);
            Vector3 direction10 = new(deformations[owner10].x, deformations[owner10].y, deformations[owner10].z);
            Vector3 direction01 = new(deformations[owner01].x, deformations[owner01].y, deformations[owner01].z);
            Vector3 direction11 = new(deformations[owner11].x, deformations[owner11].y, deformations[owner11].z);
            Vector3 blendedAxis = Vector3.Lerp(
                Vector3.Lerp(direction00, direction10, fracX),
                Vector3.Lerp(direction01, direction11, fracX),
                fracY);
            spikeDirection = blendedAxis / Mathf.Max(blendedAxis.magnitude, 0.0001f);
            apexSharpening = Mathf.Lerp(
                Mathf.Lerp(apexSharpenings[owner00], apexSharpenings[owner10], fracX),
                Mathf.Lerp(apexSharpenings[owner01], apexSharpenings[owner11], fracX),
                fracY);
            magneticHeightScale = Mathf.Lerp(
                Mathf.Lerp(springScales[owner00], springScales[owner10], fracX),
                Mathf.Lerp(springScales[owner01], springScales[owner11], fracX),
                fracY);
        }

        private static void EvaluateFrameTexels(
            Vector2 heightUv,
            int[] texelOwners,
            out int owner00,
            out int owner10,
            out int owner01,
            out int owner11,
            out float fracX,
            out float fracY)
        {
            int mapSize = FerrofluidGpuSimulation.PrimitiveHeightMapSize;
            Vector2 texelCoord = (heightUv * mapSize) - new Vector2(0.5f, 0.5f);
            int baseX = Mathf.FloorToInt(texelCoord.x);
            int baseY = Mathf.FloorToInt(texelCoord.y);
            fracX = Mathf.Clamp01(texelCoord.x - baseX);
            fracY = Mathf.Clamp01(texelCoord.y - baseY);
            owner00 = texelOwners[CornerIndex(baseX, baseY, mapSize)];
            owner10 = texelOwners[CornerIndex(baseX + 1, baseY, mapSize)];
            owner01 = texelOwners[CornerIndex(baseX, baseY + 1, mapSize)];
            owner11 = texelOwners[CornerIndex(baseX + 1, baseY + 1, mapSize)];
        }

        internal static Vector3 EvaluateSiteBulgeOffset(
            DeformationSettings settings,
            FerrofluidSurfaceShape shape,
            Vector4 site,
            Vector3 magnetPosition,
            float magneticFieldStrength,
            float heightAmplification = 1f)
        {
            Vector3 sitePosition = new(site.x, site.y, site.z);
            Vector3 siteDirection = sitePosition.normalized;
            Vector3 surfaceNormal = shape == FerrofluidSurfaceShape.Sphere
                ? siteDirection
                : FerrofluidEnvironmentObjects.EvaluateSurfaceNormalFromDirection(shape, siteDirection, settings.Roundness);
            Vector3 fieldVector = magnetPosition - sitePosition;
            float fieldDistance = fieldVector.magnitude;
            float fieldFacing = Vector3.Dot(surfaceNormal, fieldVector / Mathf.Max(fieldDistance, 0.000001f));
            float bulgeFieldStrength = Mathf.Min(magneticFieldStrength, settings.HeightStrengthCap);
            float bulgeRadial = Mathf.Exp(
                -0.5f
                * Mathf.Max(settings.HeightFalloffExponent, 0.25f)
                * fieldVector.sqrMagnitude
                / (settings.BulgeRadius * settings.BulgeRadius));
            float bulgeOuter = 1.35f * ((settings.BulgeRadius * 1.5f) + settings.DeadZoneRadius);

            // One radial bell avoids a narrow facing-driven crest on a wider mound. The outer
            // blend feathers the skirt over the outer 55% of a wider radius, and the facing
            // blend gates only the back-side tail so the front keeps a coherent profile.
            float bulgeOuterBlend = QuinticEase(Mathf.Clamp01((bulgeOuter - fieldDistance) / (bulgeOuter * 0.55f)));
            float bulgeBackBlend = QuinticEase(Mathf.Clamp01(1f + fieldFacing));
            float bulgeHeight = settings.BulgeHeight
                * bulgeRadial
                * bulgeOuterBlend
                * bulgeBackBlend
                * bulgeFieldStrength
                * (shape == FerrofluidSurfaceShape.Sphere ? settings.SphereBulgeScale : 1f);

            return surfaceNormal * (bulgeHeight * heightAmplification);
        }

        internal static Vector3 EvaluatePrimitiveBulgeFrame(
            DeformationSettings settings,
            FerrofluidSurfaceShape shape,
            Vector2 heightUv,
            Vector4[] sites,
            int[] texelOwners,
            Vector3 magnetPosition,
            float magneticFieldStrength,
            float heightAmplification = 1f)
        {
            EvaluateFrameTexels(
                heightUv,
                texelOwners,
                out int owner00,
                out int owner10,
                out int owner01,
                out int owner11,
                out float fracX,
                out float fracY);
            Vector3 offset00 = EvaluateSiteBulgeOffset(settings, shape, sites[owner00], magnetPosition, magneticFieldStrength, heightAmplification);
            Vector3 offset10 = EvaluateSiteBulgeOffset(settings, shape, sites[owner10], magnetPosition, magneticFieldStrength, heightAmplification);
            Vector3 offset01 = EvaluateSiteBulgeOffset(settings, shape, sites[owner01], magnetPosition, magneticFieldStrength, heightAmplification);
            Vector3 offset11 = EvaluateSiteBulgeOffset(settings, shape, sites[owner11], magnetPosition, magneticFieldStrength, heightAmplification);
            return Vector3.Lerp(
                Vector3.Lerp(offset00, offset10, fracX),
                Vector3.Lerp(offset01, offset11, fracX),
                fracY);
        }

        internal static Vector3 EvaluateDisplacedPositionWithFrame(
            DeformationSettings settings,
            FerrofluidSurfaceShape shape,
            Vector2 chartUv,
            Vector4[] sites,
            Vector3 spikeDirection,
            float magneticHeightScale,
            float apexSharpening,
            Vector3 magnetPosition,
            float magneticFieldStrength,
            Config config,
            Vector3 primitiveBulgeOffset)
        {
            return EvaluateDisplacedPositionWithFrameCore(
                settings,
                shape,
                chartUv,
                sites,
                spikeDirection,
                magneticHeightScale,
                apexSharpening,
                magneticFieldStrength,
                config,
                primitiveBulgeOffset,
                null);
        }

        private static Vector3 EvaluateDisplacedPositionWithFrameCore(
            DeformationSettings settings,
            FerrofluidSurfaceShape shape,
            Vector2 chartUv,
            Vector4[] sites,
            Vector3 spikeDirection,
            float magneticHeightScale,
            float apexSharpening,
            float magneticFieldStrength,
            Config config,
            Vector3 primitiveBulgeOffset,
            PrimitiveConeProfileCache? coneProfileCache)
        {
            Vector2 heightUv = FoldChartUv(chartUv);
            Vector3 basePosition = FerrofluidEnvironmentObjects.EvaluateSurfacePosition(
                shape,
                heightUv,
                settings.Roundness,
                settings.YawDegrees);
            float smoothHeight;
            float sharpHeight;
            if (coneProfileCache == null)
            {
                FerrofluidEnvironmentObjects.EvaluatePrimitiveConeProfiles(
                    shape,
                    basePosition,
                    sites,
                    config,
                    out smoothHeight,
                    out sharpHeight);
            }
            else
            {
                coneProfileCache.Get(
                    heightUv,
                    settings,
                    out smoothHeight,
                    out sharpHeight);
            }

            float bulgeFieldStrength = Mathf.Min(magneticFieldStrength, settings.HeightStrengthCap);
            float globalSpikeFlatten = Mathf.Clamp01(settings.GlobalSpikeFlatten * bulgeFieldStrength);
            float selectedHeight = Mathf.Lerp(
                smoothHeight * FerrofluidGpuSimulation.HeightFactorValue,
                sharpHeight * FerrofluidGpuSimulation.HeightFactorValue,
                apexSharpening)
                * settings.SpikesEnabled;
            return basePosition
                + primitiveBulgeOffset
                + (spikeDirection * selectedHeight * settings.FluidHeightScale * magneticHeightScale * (1f - globalSpikeFlatten));
        }

        internal static Vector3 EvaluateDisplacedPosition(
            DeformationSettings settings,
            FerrofluidSurfaceShape shape,
            Vector2 chartUv,
            Vector4[] sites,
            Vector4[] deformations,
            float[] apexSharpenings,
            float[] springScales,
            int[] texelOwners,
            Vector3 magnetPosition,
            float magneticFieldStrength,
            Config config,
            float heightAmplification = 1f,
            PrimitiveConeProfileCache? coneProfileCache = null)
        {
            Vector2 heightUv = FoldChartUv(chartUv);
            EvaluateDeformationFrame(
                settings,
                shape,
                heightUv,
                deformations,
                apexSharpenings,
                springScales,
                texelOwners,
                out Vector3 spikeDirection,
                out float magneticHeightScale,
                out float apexSharpening);
            Vector3 primitiveBulgeOffset = EvaluatePrimitiveBulgeFrame(
                settings,
                shape,
                heightUv,
                sites,
                texelOwners,
                magnetPosition,
                magneticFieldStrength,
                heightAmplification);
            return EvaluateDisplacedPositionWithFrameCore(
                settings,
                shape,
                heightUv,
                sites,
                spikeDirection,
                magneticHeightScale,
                apexSharpening,
                magneticFieldStrength,
                config,
                primitiveBulgeOffset,
                coneProfileCache);
        }

        // This gradient is unoriented. Multiply by chart winding to get the outward normal.
        internal static Vector3 EvaluateRawFiniteNormal(
            DeformationSettings settings,
            FerrofluidSurfaceShape shape,
            Vector2 chartUv,
            Vector4[] sites,
            Vector4[] deformations,
            float[] apexSharpenings,
            float[] springScales,
            int[] texelOwners,
            Vector3 magnetPosition,
            float magneticFieldStrength,
            Config config,
            PrimitiveConeProfileCache? coneProfileCache = null)
        {
            float epsilon = 2f / FerrofluidGpuSimulation.PrimitiveHeightMapSize;
            Vector3 previousPerimeter = EvaluateDisplacedPosition(
                settings, shape, chartUv - new Vector2(epsilon, 0f), sites, deformations, apexSharpenings, springScales, texelOwners, magnetPosition, magneticFieldStrength, config, coneProfileCache: coneProfileCache);
            Vector3 nextPerimeter = EvaluateDisplacedPosition(
                settings, shape, chartUv + new Vector2(epsilon, 0f), sites, deformations, apexSharpenings, springScales, texelOwners, magnetPosition, magneticFieldStrength, config, coneProfileCache: coneProfileCache);
            Vector3 previousCross = EvaluateDisplacedPosition(
                settings, shape, chartUv - new Vector2(0f, epsilon), sites, deformations, apexSharpenings, springScales, texelOwners, magnetPosition, magneticFieldStrength, config, coneProfileCache: coneProfileCache);
            Vector3 nextCross = EvaluateDisplacedPosition(
                settings, shape, chartUv + new Vector2(0f, epsilon), sites, deformations, apexSharpenings, springScales, texelOwners, magnetPosition, magneticFieldStrength, config, coneProfileCache: coneProfileCache);
            return Vector3.Cross(nextPerimeter - previousPerimeter, nextCross - previousCross);
        }

        // At chart poles, the base tangents collapse. Use the displaced normal's agreement with the analytic normal to choose winding.
        internal static float EvaluateRenderedWinding(
            DeformationSettings settings,
            FerrofluidSurfaceShape shape,
            Vector2 chartUv,
            Vector4[] sites,
            Vector4[] deformations,
            float[] apexSharpenings,
            float[] springScales,
            int[] texelOwners,
            Vector3 magnetPosition,
            float magneticFieldStrength,
            Config config,
            PrimitiveConeProfileCache? coneProfileCache = null)
        {
            float epsilon = 2f / FerrofluidGpuSimulation.PrimitiveHeightMapSize;
            Vector3 previousPerimeter = FerrofluidEnvironmentObjects.EvaluateSurfacePosition(
                shape, FoldChartUv(chartUv - new Vector2(epsilon, 0f)), settings.Roundness, settings.YawDegrees);
            Vector3 nextPerimeter = FerrofluidEnvironmentObjects.EvaluateSurfacePosition(
                shape, FoldChartUv(chartUv + new Vector2(epsilon, 0f)), settings.Roundness, settings.YawDegrees);
            Vector3 previousCross = FerrofluidEnvironmentObjects.EvaluateSurfacePosition(
                shape, FoldChartUv(chartUv - new Vector2(0f, epsilon)), settings.Roundness, settings.YawDegrees);
            Vector3 nextCross = FerrofluidEnvironmentObjects.EvaluateSurfacePosition(
                shape, FoldChartUv(chartUv + new Vector2(0f, epsilon)), settings.Roundness, settings.YawDegrees);
            Vector3 baseFinite = Vector3.Cross(nextPerimeter - previousPerimeter, nextCross - previousCross);
            Vector3 analyticNormal = FerrofluidEnvironmentObjects.EvaluateSurfaceNormal(
                shape,
                chartUv,
                settings.Roundness,
                settings.YawDegrees);
            if (baseFinite.sqrMagnitude > 0.000000001f)
            {
                return Vector3.Dot(baseFinite, analyticNormal) >= 0f ? 1f : -1f;
            }

            Vector3 displacedFinite = EvaluateRawFiniteNormal(
                settings, shape, chartUv, sites, deformations, apexSharpenings, springScales, texelOwners, magnetPosition, magneticFieldStrength, config, coneProfileCache);
            return Vector3.Dot(displacedFinite, analyticNormal) >= 0f ? 1f : -1f;
        }

        // Use the chart's fixed winding to orient normals. Comparing against the analytic normal would flip spike undersides.
        internal static Vector3 EvaluateRenderedNormal(
            DeformationSettings settings,
            FerrofluidSurfaceShape shape,
            Vector2 chartUv,
            Vector4[] sites,
            Vector4[] deformations,
            float[] apexSharpenings,
            float[] springScales,
            int[] texelOwners,
            Vector3 magnetPosition,
            float magneticFieldStrength,
            Config config,
            PrimitiveConeProfileCache? coneProfileCache = null)
        {
            Vector3 finiteNormal = EvaluateRawFiniteNormal(
                settings,
                shape,
                chartUv,
                sites,
                deformations,
                apexSharpenings,
                springScales,
                texelOwners,
                magnetPosition,
                magneticFieldStrength,
                config,
                coneProfileCache);
            float winding = EvaluateRenderedWinding(
                settings,
                shape,
                chartUv,
                sites,
                deformations,
                apexSharpenings,
                springScales,
                texelOwners,
                magnetPosition,
                magneticFieldStrength,
                config,
                coneProfileCache);
            return EvaluateRenderedNormalFromFiniteNormal(
                settings,
                shape,
                chartUv,
                sites,
                deformations,
                apexSharpenings,
                springScales,
                texelOwners,
                magnetPosition,
                magneticFieldStrength,
                config,
                finiteNormal,
                winding,
                coneProfileCache);
        }

        internal static Vector3 EvaluateRenderedNormalFromFiniteNormal(
            DeformationSettings settings,
            FerrofluidSurfaceShape shape,
            Vector2 chartUv,
            Vector4[] sites,
            Vector4[] deformations,
            float[] apexSharpenings,
            float[] springScales,
            int[] texelOwners,
            Vector3 magnetPosition,
            float magneticFieldStrength,
            Config config,
            Vector3 finiteNormal,
            float winding,
            PrimitiveConeProfileCache? coneProfileCache = null)
        {
            Vector3 analyticNormal = FerrofluidEnvironmentObjects.EvaluateSurfaceNormal(
                shape,
                chartUv,
                settings.Roundness,
                settings.YawDegrees);
            if (finiteNormal.sqrMagnitude > 0.000000001f)
                return finiteNormal.normalized * winding;

            Vector3 center = FerrofluidEnvironmentObjects.EvaluateSurfacePosition(
                shape,
                FoldChartUv(chartUv),
                settings.Roundness,
                settings.YawDegrees);
            Vector3 reference = Mathf.Abs(analyticNormal.y) < 0.9f ? Vector3.up : Vector3.right;
            Vector3 tangent = Vector3.Cross(analyticNormal, reference).normalized;
            Vector3 bitangent = Vector3.Cross(analyticNormal, tangent);
            float step = 1f / FerrofluidGpuSimulation.PrimitiveHeightMapSize;
            Vector2 minusT = FerrofluidEnvironmentObjects.EvaluateSurfaceUv(center - (tangent * step), settings.YawDegrees);
            Vector2 plusT = FerrofluidEnvironmentObjects.EvaluateSurfaceUv(center + (tangent * step), settings.YawDegrees);
            Vector2 minusB = FerrofluidEnvironmentObjects.EvaluateSurfaceUv(center - (bitangent * step), settings.YawDegrees);
            Vector2 plusB = FerrofluidEnvironmentObjects.EvaluateSurfaceUv(center + (bitangent * step), settings.YawDegrees);
            Vector3 left = EvaluateDisplacedPosition(
                settings,
                shape,
                minusT,
                sites,
                deformations,
                apexSharpenings,
                springScales,
                texelOwners,
                magnetPosition,
                magneticFieldStrength,
                config,
                coneProfileCache: coneProfileCache);
            Vector3 right = EvaluateDisplacedPosition(
                settings,
                shape,
                plusT,
                sites,
                deformations,
                apexSharpenings,
                springScales,
                texelOwners,
                magnetPosition,
                magneticFieldStrength,
                config,
                coneProfileCache: coneProfileCache);
            Vector3 bottom = EvaluateDisplacedPosition(
                settings,
                shape,
                minusB,
                sites,
                deformations,
                apexSharpenings,
                springScales,
                texelOwners,
                magnetPosition,
                magneticFieldStrength,
                config,
                coneProfileCache: coneProfileCache);
            Vector3 top = EvaluateDisplacedPosition(
                settings,
                shape,
                plusB,
                sites,
                deformations,
                apexSharpenings,
                springScales,
                texelOwners,
                magnetPosition,
                magneticFieldStrength,
                config,
                coneProfileCache: coneProfileCache);
            return Vector3.Cross(right - left, top - bottom).normalized;
        }

        // Match SurfaceHeightUv by folding samples across octahedral edges rather than clamping them.
        private static Vector2 FoldChartUv(Vector2 uv)
        {
            if (uv.x < 0f)
            {
                uv = new Vector2(-uv.x, 1f - uv.y);
            }
            else if (uv.x > 1f)
            {
                uv = new Vector2(2f - uv.x, 1f - uv.y);
            }

            if (uv.y < 0f)
            {
                uv = new Vector2(1f - uv.x, -uv.y);
            }
            else if (uv.y > 1f)
            {
                uv = new Vector2(1f - uv.x, 2f - uv.y);
            }

            return uv;
        }

        private static float QuinticEase(float unit)
            => unit * unit * unit * ((unit * ((6f * unit) - 15f)) + 10f);

        private static float BulgeEnvelope(float normalizedDistance, float exponent)
        {
            float distanceSquared = normalizedDistance * normalizedDistance;
            return Mathf.Pow(Mathf.Max(0f, 1f - (distanceSquared * distanceSquared)), exponent);
        }

        private static int CornerIndex(int texelX, int texelY, int mapSize)
        {
            Vector2 folded = FoldChartUv(new Vector2((texelX + 0.5f) / mapSize, (texelY + 0.5f) / mapSize));
            int x = Mathf.FloorToInt(folded.x * mapSize);
            int y = Mathf.FloorToInt(folded.y * mapSize);
            return (y * mapSize) + x;
        }

        // Use the same clamps as ApplyConfiguration and ApplyWorldScaleParameters so the CPU copy matches the shader.
        internal struct DeformationSettings
        {
            internal float Roundness;
            internal float YawDegrees;
            internal float BulgeRadius;
            internal float BulgeHeight;
            internal float SpikeMoundCurvature;
            internal float SpikeHeightRadius;
            internal float SpikeTiltRadius;
            internal float PeakWidth;
            internal float DeadZoneRadius;
            internal float FluidHeightScale;
            internal float SpikeFactor;
            internal float HeightFalloffExponent;
            internal float HeightGain;
            internal float BackHeightLoss;
            internal float BackHeightFalloffExponent;
            internal float HeightStrengthCap;
            internal float MaximumHeight;
            internal float MaximumTiltRadians;
            internal float TiltPeakRadiusMultiplier;
            internal float TiltReturnRadiusMultiplier;
            internal float TiltRiseExponent;
            internal float TiltReturnExponent;
            internal float FlattenRadius;
            internal float FlattenExponent;
            internal float GlobalSpikeFlatten;
            internal float SphereBulgeScale;
            internal float CellMetric;
            internal float SpikeBaseCutoff;
            internal float SpikesEnabled;
            internal float SpringStrength;
            internal float SpringDamping;
            internal bool QuadraticExtension;
        }

        // Cone profiles depend only on the fixed primitive lattice and sample UV, not on the magnet
        // sweep or per-frame deformation state. The continuity regression reuses this cache across
        // sweeps while evaluating the same profile formula on first use.
        internal sealed class PrimitiveConeProfileCache
        {
            private readonly FerrofluidSurfaceShape _shape;
            private readonly Vector4[] _sites;
            private readonly Config _config;
            private readonly Dictionary<Vector2, ConeProfile> _profiles = new();

            internal PrimitiveConeProfileCache(FerrofluidSurfaceShape shape, Vector4[] sites, Config config)
            {
                _shape = shape;
                _sites = sites;
                _config = config;
            }

            internal void Get(
                Vector2 heightUv,
                DeformationSettings settings,
                out float smoothHeight,
                out float sharpHeight)
            {
                if (!_profiles.TryGetValue(heightUv, out ConeProfile profile))
                {
                    Vector3 surfacePoint = FerrofluidEnvironmentObjects.EvaluateSurfacePosition(
                        _shape,
                        heightUv,
                        settings.Roundness,
                        settings.YawDegrees);
                    FerrofluidEnvironmentObjects.EvaluatePrimitiveConeProfiles(
                        _shape,
                        surfacePoint,
                        _sites,
                        _config,
                        out float smooth,
                        out float sharp);
                    profile = new ConeProfile(smooth, sharp);
                    _profiles.Add(heightUv, profile);
                }

                smoothHeight = profile.SmoothHeight;
                sharpHeight = profile.SharpHeight;
            }

            private readonly struct ConeProfile
            {
                internal ConeProfile(float smoothHeight, float sharpHeight)
                {
                    SmoothHeight = smoothHeight;
                    SharpHeight = sharpHeight;
                }

                internal float SmoothHeight { get; }

                internal float SharpHeight { get; }
            }
        }
    }
}
