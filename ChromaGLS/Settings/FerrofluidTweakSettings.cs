namespace ChromaGLS.Settings
{
    // Shared explicit copy for every session-only [Ignore] tweak property. Save/cancel/reset
    // all route through this so the modal cannot drift from the shipped property set; the
    // persisted toggles (Enabled/Cube/Sphere/Border/floor light) are deliberately excluded.
    // The tuning and performance modals snapshot disjoint subsets so one cannot reset the other.
    internal static class FerrofluidTweakSettings
    {
        internal static void Copy(Config source, Config destination)
        {
            CopyTuning(source, destination);
            CopyPhysics(source, destination);
            CopyPerformance(source, destination);
        }

        internal static void CopyTuning(Config source, Config destination)
        {
            destination.FerrofluidSpikesEnabled = source.FerrofluidSpikesEnabled;
            destination.FerrofluidBodyEnabled = source.FerrofluidBodyEnabled;
            destination.FerrofluidEmissionStrength = source.FerrofluidEmissionStrength;
            destination.FerrofluidExposure = source.FerrofluidExposure;
            destination.FerrofluidLutScale = source.FerrofluidLutScale;
            destination.FerrofluidLutOffset = source.FerrofluidLutOffset;
            destination.FerrofluidLutOffsetOverridden = source.FerrofluidLutOffsetOverridden;
            destination.FerrofluidReflectivity = source.FerrofluidReflectivity;
            destination.FerrofluidBaseRed = source.FerrofluidBaseRed;
            destination.FerrofluidBaseGreen = source.FerrofluidBaseGreen;
            destination.FerrofluidBaseBlue = source.FerrofluidBaseBlue;
            destination.FerrofluidRoomReflectionStrength = source.FerrofluidRoomReflectionStrength;
            destination.FerrofluidInfoButtonRoomReflectionScale = source.FerrofluidInfoButtonRoomReflectionScale;
            destination.FerrofluidFeetReflectionStrength = source.FerrofluidFeetReflectionStrength;
            destination.FerrofluidParabolaReflectionStrength = source.FerrofluidParabolaReflectionStrength;
            destination.FerrofluidParabolaReflectionSaturation = source.FerrofluidParabolaReflectionSaturation;
            destination.FerrofluidThinFilmStrength = source.FerrofluidThinFilmStrength;
            destination.FerrofluidThinFilmAngleRate = source.FerrofluidThinFilmAngleRate;
            destination.FerrofluidThinFilmAngleRateOverridden = source.FerrofluidThinFilmAngleRateOverridden;
            destination.FerrofluidSpikeBaseSize = source.FerrofluidSpikeBaseSize;
            destination.FerrofluidSpikeHeightScale = source.FerrofluidSpikeHeightScale;
            destination.FerrofluidSpikeMoundCurvature = source.FerrofluidSpikeMoundCurvature;
            destination.FerrofluidSpikeBaseCutoff = source.FerrofluidSpikeBaseCutoff;
            destination.FerrofluidSpikeDensity = source.FerrofluidSpikeDensity;
            destination.FerrofluidCubeSpikeDensity = source.FerrofluidCubeSpikeDensity;
            destination.FerrofluidSphereSpikeDensity = source.FerrofluidSphereSpikeDensity;
            destination.ParticleMass = source.ParticleMass;
            destination.RestDensity = source.RestDensity;
            destination.GasConstant = source.GasConstant;
            destination.Viscosity = source.Viscosity;
            destination.MagnetRadius = source.MagnetRadius;
            destination.MagnetMaximumSlide = source.MagnetMaximumSlide;
            destination.MagnetSlideFraction = source.MagnetSlideFraction;
            destination.MagnetSlideFalloffExponent = source.MagnetSlideFalloffExponent;
            destination.MagnetElasticity = source.MagnetElasticity;
            destination.MagnetDamping = source.MagnetDamping;
            destination.MagnetForwardDistance = source.MagnetForwardDistance;
            destination.BulgeRadius = source.BulgeRadius;
            destination.BulgeHeight = source.BulgeHeight;
            destination.FerrofluidSpikeHeightRadius = source.FerrofluidSpikeHeightRadius;
            destination.FerrofluidSpikeTiltRadius = source.FerrofluidSpikeTiltRadius;
            destination.HeightFalloffExponent = source.HeightFalloffExponent;
            destination.PeakWidth = source.PeakWidth;
            destination.HeightGain = source.HeightGain;
            destination.BackHeightLoss = source.BackHeightLoss;
            destination.BackHeightFalloffExponent = source.BackHeightFalloffExponent;
            destination.MagnetHeightStrengthCap = source.MagnetHeightStrengthCap;
            destination.MagnetHeightDeadZoneRadius = source.MagnetHeightDeadZoneRadius;
            destination.MaximumHeight = source.MaximumHeight;
            destination.MaximumTiltDegrees = source.MaximumTiltDegrees;
            destination.TiltPeakRadiusMultiplier = source.TiltPeakRadiusMultiplier;
            destination.TiltReturnRadiusMultiplier = source.TiltReturnRadiusMultiplier;
            destination.TiltRiseExponent = source.TiltRiseExponent;
            destination.TiltReturnExponent = source.TiltReturnExponent;
            destination.InnerCornerFan = source.InnerCornerFan;
            destination.FerrofluidSpikeSpringStrength = source.FerrofluidSpikeSpringStrength;
            destination.FerrofluidSpikeSpringDamping = source.FerrofluidSpikeSpringDamping;
            destination.FerrofluidSpikeImpulseInwardGain = source.FerrofluidSpikeImpulseInwardGain;
            destination.FerrofluidSpikeImpulseOutwardGain = source.FerrofluidSpikeImpulseOutwardGain;
            destination.FerrofluidSpikeImpulseLateralGain = source.FerrofluidSpikeImpulseLateralGain;
            destination.FerrofluidSpikeStretchCompression = source.FerrofluidSpikeStretchCompression;
            destination.FerrofluidPrimitiveSpikeSize = source.FerrofluidPrimitiveSpikeSize;
            destination.FerrofluidPrimitiveFlattenRadius = source.FerrofluidPrimitiveFlattenRadius;
            destination.FerrofluidPrimitiveFlattenExponent = source.FerrofluidPrimitiveFlattenExponent;
            destination.FerrofluidPrimitiveGlobalFlatten = source.FerrofluidPrimitiveGlobalFlatten;
            destination.FerrofluidSphereBulgeScale = source.FerrofluidSphereBulgeScale;
            destination.FerrofluidCubeRoundness = source.FerrofluidCubeRoundness;
            destination.FerrofluidSphereChartYaw = source.FerrofluidSphereChartYaw;
            destination.FerrofluidSphereCompressionStrength = source.FerrofluidSphereCompressionStrength;
            destination.FerrofluidHomeElasticityGain = source.FerrofluidHomeElasticityGain;
            destination.FerrofluidHomeQuadraticPower = source.FerrofluidHomeQuadraticPower;
            destination.FerrofluidHomeSoftRange = source.FerrofluidHomeSoftRange;
            destination.FerrofluidHomeTravelLimit = source.FerrofluidHomeTravelLimit;
            destination.FerrofluidHomeDampingGain = source.FerrofluidHomeDampingGain;
        }

        internal static void CopyPhysics(Config source, Config destination)
        {
            destination.FerrofluidWallLockAngle = source.FerrofluidWallLockAngle;
            destination.FerrofluidWallRestitutionScale = source.FerrofluidWallRestitutionScale;
            destination.FerrofluidWallFriction = source.FerrofluidWallFriction;
            destination.FerrofluidSphereRestitution = source.FerrofluidSphereRestitution;
            destination.FerrofluidCubeRestitution = source.FerrofluidCubeRestitution;
            destination.FerrofluidFloorAssistanceEnabled = source.FerrofluidFloorAssistanceEnabled;
            destination.FerrofluidCubeFloorFriction = source.FerrofluidCubeFloorFriction;
            destination.FerrofluidCubeFloorStaticFriction = source.FerrofluidCubeFloorStaticFriction;
            destination.FerrofluidFloorFriction = source.FerrofluidFloorFriction;
            destination.FerrofluidCubeCornerFriction = source.FerrofluidCubeCornerFriction;
            destination.FerrofluidCubeImpactRotationalResistance = source.FerrofluidCubeImpactRotationalResistance;
            destination.FerrofluidCubeImpactMaximumKickSpeed = source.FerrofluidCubeImpactMaximumKickSpeed;
            destination.FerrofluidCubeFaceLandingStrength = source.FerrofluidCubeFaceLandingStrength;
            destination.FerrofluidCubeFaceDampingStrength = source.FerrofluidCubeFaceDampingStrength;
            destination.FerrofluidCubeFaceDampingExponent = source.FerrofluidCubeFaceDampingExponent;
            destination.FerrofluidCubeFaceDampingStartAngle = source.FerrofluidCubeFaceDampingStartAngle;
        }

        internal static void CopyPerformance(Config source, Config destination)
        {
            destination.SimulationSteps = source.SimulationSteps;
            destination.FluidMeshResolution = source.FluidMeshResolution;
            destination.FluidMeshScreenScale = source.FluidMeshScreenScale;

            destination.FerroMeshResolution = source.FerroMeshResolution;
            destination.FerroAdaptiveMeshResolution = source.FerroAdaptiveMeshResolution;
            destination.FerroAdaptiveSmoothing = source.FerroAdaptiveSmoothing;
            destination.FerroSmoothingCloseWidth = source.FerroSmoothingCloseWidth;
            destination.FerroSmoothingCloseDistance = source.FerroSmoothingCloseDistance;
            destination.FerroSmoothingMediumDistance = source.FerroSmoothingMediumDistance;
            destination.FerroSmoothingFarDistance = source.FerroSmoothingFarDistance;
            destination.FerroCacheCloseDistance = source.FerroCacheCloseDistance;
            destination.FerroCacheMediumDistance = source.FerroCacheMediumDistance;
            destination.FerroCacheFarDistance = source.FerroCacheFarDistance;
            destination.FerroCacheCloseSize = source.FerroCacheCloseSize;
            destination.FerroCacheMediumSize = source.FerroCacheMediumSize;
            destination.FerroCacheFarSize = source.FerroCacheFarSize;
            destination.FerroHeightMapSize = source.FerroHeightMapSize;
            destination.FerrofluidSurfaceSmoothing = source.FerrofluidSurfaceSmoothing;
        }
    }
}
