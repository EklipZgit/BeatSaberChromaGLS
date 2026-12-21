using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.Parser;
using HMUI;
using JetBrains.Annotations;
using UnityEngine;

namespace ChromaGLS.Settings
{
    internal sealed class FerrofluidSettingsUI : System.IDisposable
    {
        private const string ModalResourceName = "ChromaGLS.Settings.ferrofluid-settings.bsml";
        private const float SurfaceDistanceStep = 0.05f;

        private readonly Config _config;
        private readonly FerrofluidTweakEditSession _session;
        private GameObject? _markupRoot;
        private RectTransform? _previewAnchor;
        private BSMLParserParams? _parserParams;
        private bool _loading;

        [UIObject("ferro-settings-modal")]
        private GameObject? _modalObject;

        [UIObject("ferro-performance-modal")]
        private GameObject? _performanceModalObject;

        [UIObject("ferro-physics-modal")]
        private GameObject? _physicsModalObject;

        private ModalKind _activeModal;

        internal FerrofluidSettingsUI(Config config)
            : this(config, Plugin.ApplyFerrofluidSettings)
        {
        }

        internal FerrofluidSettingsUI(Config config, Action<Config> apply)
        {
            _config = config;
            _session = new FerrofluidTweakEditSession(config, apply);
        }

        private enum ModalKind
        {
            Tuning,
            Physics,
            Performance,
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-wall-lock-angle")]
        public float WallLockAngle
        {
            get => _config.FerrofluidWallLockAngle;
            set => Preview(config => config.FerrofluidWallLockAngle = Mathf.Clamp(value, 0f, 15f));
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-wall-restitution-scale")]
        public float WallRestitutionScale
        {
            get => _config.FerrofluidWallRestitutionScale;
            set => Preview(config => config.FerrofluidWallRestitutionScale = Mathf.Clamp(value, 0f, 1.5f));
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-wall-friction")]
        public float WallFriction
        {
            get => _config.FerrofluidWallFriction;
            set => Preview(config => config.FerrofluidWallFriction = Mathf.Clamp01(value));
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-sphere-restitution")]
        public float SphereRestitution
        {
            get => _config.FerrofluidSphereRestitution;
            set => Preview(config => config.FerrofluidSphereRestitution = Mathf.Clamp01(value));
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-cube-restitution")]
        public float CubeRestitution
        {
            get => _config.FerrofluidCubeRestitution;
            set => Preview(config => config.FerrofluidCubeRestitution = Mathf.Clamp01(value));
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-floor-assistance-enabled")]
        public bool FloorAssistanceEnabled
        {
            get => _config.FerrofluidFloorAssistanceEnabled;
            set => Preview(config => config.FerrofluidFloorAssistanceEnabled = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-cube-floor-friction")]
        public float CubeFloorFriction
        {
            get => _config.FerrofluidCubeFloorFriction;
            set => Preview(config => config.FerrofluidCubeFloorFriction = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-cube-floor-static-friction")]
        public float CubeFloorStaticFriction
        {
            get => _config.FerrofluidCubeFloorStaticFriction;
            set => Preview(config => config.FerrofluidCubeFloorStaticFriction = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-floor-friction")]
        public float FloorFriction
        {
            get => _config.FerrofluidFloorFriction;
            set => Preview(config => config.FerrofluidFloorFriction = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-cube-corner-friction")]
        public float CubeCornerFriction
        {
            get => _config.FerrofluidCubeCornerFriction;
            set => Preview(config => config.FerrofluidCubeCornerFriction = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-cube-impact-rotational-resistance")]
        public float CubeImpactRotationalResistance
        {
            get => _config.FerrofluidCubeImpactRotationalResistance;
            set => Preview(config => config.FerrofluidCubeImpactRotationalResistance = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-cube-impact-maximum-kick-speed")]
        public float CubeImpactMaximumKickSpeed
        {
            get => _config.FerrofluidCubeImpactMaximumKickSpeed;
            set => Preview(config => config.FerrofluidCubeImpactMaximumKickSpeed = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-cube-face-landing-strength")]
        public float CubeFaceLandingStrength
        {
            get => _config.FerrofluidCubeFaceLandingStrength;
            set => Preview(config => config.FerrofluidCubeFaceLandingStrength = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-cube-face-damping-strength")]
        public float CubeFaceDampingStrength
        {
            get => _config.FerrofluidCubeFaceDampingStrength;
            set => Preview(config => config.FerrofluidCubeFaceDampingStrength = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-cube-face-damping-exponent")]
        public float CubeFaceDampingExponent
        {
            get => _config.FerrofluidCubeFaceDampingExponent;
            set => Preview(config => config.FerrofluidCubeFaceDampingExponent = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-cube-face-damping-start-angle")]
        public float CubeFaceDampingStartAngle
        {
            get => _config.FerrofluidCubeFaceDampingStartAngle;
            set => Preview(config => config.FerrofluidCubeFaceDampingStartAngle = value);
        }

        [UsedImplicitly]
        [UIValue("simulation-steps")]
        public float SimulationSteps
        {
            get => _config.SimulationSteps;
            set => Preview(config => config.SimulationSteps = Mathf.RoundToInt(value));
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-base-red")]
        public float FerrofluidBaseRed
        {
            get => _config.FerrofluidBaseRed;
            set => Preview(config => config.FerrofluidBaseRed = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-base-green")]
        public float FerrofluidBaseGreen
        {
            get => _config.FerrofluidBaseGreen;
            set => Preview(config => config.FerrofluidBaseGreen = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-base-blue")]
        public float FerrofluidBaseBlue
        {
            get => _config.FerrofluidBaseBlue;
            set => Preview(config => config.FerrofluidBaseBlue = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-room-reflection-strength")]
        public float FerrofluidRoomReflectionStrength
        {
            get => _config.FerrofluidRoomReflectionStrength;
            set => Preview(config => config.FerrofluidRoomReflectionStrength = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-info-button-room-reflection-scale")]
        public float FerrofluidInfoButtonRoomReflectionScale
        {
            get => _config.FerrofluidInfoButtonRoomReflectionScale;
            set => Preview(config => config.FerrofluidInfoButtonRoomReflectionScale = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-feet-reflection-strength")]
        public float FerrofluidFeetReflectionStrength
        {
            get => _config.FerrofluidFeetReflectionStrength;
            set => Preview(config => config.FerrofluidFeetReflectionStrength = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-parabola-reflection-strength")]
        public float FerrofluidParabolaReflectionStrength
        {
            get => _config.FerrofluidParabolaReflectionStrength;
            set => Preview(config => config.FerrofluidParabolaReflectionStrength = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-parabola-reflection-saturation")]
        public float FerrofluidParabolaReflectionSaturation
        {
            get => _config.FerrofluidParabolaReflectionSaturation;
            set => Preview(config => config.FerrofluidParabolaReflectionSaturation = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-thin-film-strength")]
        public float FerrofluidThinFilmStrength
        {
            get => _config.FerrofluidThinFilmStrength;
            set => Preview(config => config.FerrofluidThinFilmStrength = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-thin-film-angle-rate")]
        public float FerrofluidThinFilmAngleRate
        {
            get => FerrofluidThinFilmSettings.EvaluateAngleRate(_config);
            set => Preview(config => config.FerrofluidThinFilmAngleRate = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-spikes-enabled")]
        public bool FerrofluidSpikesEnabled
        {
            get => _config.FerrofluidSpikesEnabled;
            set => Preview(config => config.FerrofluidSpikesEnabled = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-body-enabled")]
        public bool FerrofluidBodyEnabled
        {
            get => _config.FerrofluidBodyEnabled;
            set => Preview(config => config.FerrofluidBodyEnabled = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-emission-strength")]
        public float FerrofluidEmissionStrength
        {
            get => _config.FerrofluidEmissionStrength;
            set => Preview(config => config.FerrofluidEmissionStrength = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-sphere-compression-strength")]
        public float FerrofluidSphereCompressionStrength
        {
            get => _config.FerrofluidSphereCompressionStrength;
            set => Preview(config => config.FerrofluidSphereCompressionStrength = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-home-elasticity-gain")]
        public float FerrofluidHomeElasticityGain
        {
            get => _config.FerrofluidHomeElasticityGain;
            set => Preview(config => config.FerrofluidHomeElasticityGain = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-home-quadratic-power")]
        public float FerrofluidHomeQuadraticPower
        {
            get => _config.FerrofluidHomeQuadraticPower;
            set => Preview(config => config.FerrofluidHomeQuadraticPower = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-home-soft-range")]
        public float FerrofluidHomeSoftRange
        {
            get => _config.FerrofluidHomeSoftRange;
            set => Preview(config => config.FerrofluidHomeSoftRange = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-home-travel-limit")]
        public float FerrofluidHomeTravelLimit
        {
            get => _config.FerrofluidHomeTravelLimit;
            set => Preview(config => config.FerrofluidHomeTravelLimit = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-home-damping-gain")]
        public float FerrofluidHomeDampingGain
        {
            get => _config.FerrofluidHomeDampingGain;
            set => Preview(config => config.FerrofluidHomeDampingGain = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-exposure")]
        public float FerrofluidExposure
        {
            get => _config.FerrofluidExposure;
            set => Preview(config => config.FerrofluidExposure = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-lut-scale")]
        public float FerrofluidLutScale
        {
            get => _config.FerrofluidLutScale;
            set => Preview(config => config.FerrofluidLutScale = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-lut-offset")]
        public float FerrofluidLutOffset
        {
            get => FerrofluidThinFilmSettings.EvaluateLutOffset(_config, FerrofluidSurfaceShape.RoundedCube);
            set => Preview(config => config.FerrofluidLutOffset = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-reflectivity")]
        public float FerrofluidReflectivity
        {
            get => _config.FerrofluidReflectivity;
            set => Preview(config => config.FerrofluidReflectivity = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-spike-base-size")]
        public float FerrofluidSpikeBaseSize
        {
            get => _config.FerrofluidSpikeBaseSize;
            set => Preview(config => config.FerrofluidSpikeBaseSize = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-spike-height-scale")]
        public float FerrofluidSpikeHeightScale
        {
            get => _config.FerrofluidSpikeHeightScale;
            set => Preview(config => config.FerrofluidSpikeHeightScale = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-spike-mound-curvature")]
        public float FerrofluidSpikeMoundCurvature
        {
            get => _config.FerrofluidSpikeMoundCurvature;
            set => Preview(config => config.FerrofluidSpikeMoundCurvature = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-spike-density")]
        public float FerrofluidSpikeDensity
        {
            get => _config.FerrofluidSpikeDensity;
            set => Preview(config => config.FerrofluidSpikeDensity = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-spike-base-cutoff")]
        public float FerrofluidSpikeBaseCutoff
        {
            get => _config.FerrofluidSpikeBaseCutoff;
            set => Preview(config => config.FerrofluidSpikeBaseCutoff = value);
        }

        [UsedImplicitly]
        [UIValue("particle-mass")]
        public float ParticleMass
        {
            get => _config.ParticleMass;
            set => Preview(config => config.ParticleMass = value);
        }

        [UsedImplicitly]
        [UIValue("rest-density")]
        public float RestDensity
        {
            get => _config.RestDensity;
            set => Preview(config => config.RestDensity = value);
        }

        [UsedImplicitly]
        [UIValue("gas-constant")]
        public float GasConstant
        {
            get => _config.GasConstant;
            set => Preview(config => config.GasConstant = value);
        }

        [UsedImplicitly]
        [UIValue("viscosity")]
        public float Viscosity
        {
            get => _config.Viscosity;
            set => Preview(config => config.Viscosity = value);
        }

        [UsedImplicitly]
        [UIValue("magnet-radius")]
        public float MagnetRadius
        {
            get => _config.MagnetRadius;
            set => Preview(config => config.MagnetRadius = value);
        }

        [UsedImplicitly]
        [UIValue("magnet-maximum-slide")]
        public float MagnetMaximumSlide
        {
            get => _config.MagnetMaximumSlide;
            set => Preview(config => config.MagnetMaximumSlide = value);
        }

        [UsedImplicitly]
        [UIValue("magnet-slide-fraction")]
        public float MagnetSlideFraction
        {
            get => _config.MagnetSlideFraction;
            set => Preview(config => config.MagnetSlideFraction = value);
        }

        [UsedImplicitly]
        [UIValue("magnet-slide-falloff-exponent")]
        public float MagnetSlideFalloffExponent
        {
            get => _config.MagnetSlideFalloffExponent;
            set => Preview(config => config.MagnetSlideFalloffExponent = value);
        }

        [UsedImplicitly]
        [UIValue("magnet-elasticity")]
        public float MagnetElasticity
        {
            get => _config.MagnetElasticity;
            set => Preview(config => config.MagnetElasticity = value);
        }

        [UsedImplicitly]
        [UIValue("magnet-damping")]
        public float MagnetDamping
        {
            get => _config.MagnetDamping;
            set => Preview(config => config.MagnetDamping = value);
        }

        [UsedImplicitly]
        [UIValue("magnet-forward-distance")]
        public float MagnetForwardDistance
        {
            get => _config.MagnetForwardDistance;
            set => Preview(config => config.MagnetForwardDistance = value);
        }

        [UsedImplicitly]
        [UIValue("bulge-radius")]
        public float BulgeRadius
        {
            get => _config.BulgeRadius;
            set => Preview(config => config.BulgeRadius = value);
        }

        [UsedImplicitly]
        [UIValue("bulge-height")]
        public float BulgeHeight
        {
            get => _config.BulgeHeight;
            set => Preview(config => config.BulgeHeight = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-spike-height-radius")]
        public float FerrofluidSpikeHeightRadius
        {
            get => _config.FerrofluidSpikeHeightRadius;
            set => Preview(config => config.FerrofluidSpikeHeightRadius = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-spike-tilt-radius")]
        public float FerrofluidSpikeTiltRadius
        {
            get => _config.FerrofluidSpikeTiltRadius;
            set => Preview(config => config.FerrofluidSpikeTiltRadius = value);
        }

        [UsedImplicitly]
        [UIValue("height-falloff-exponent")]
        public float HeightFalloffExponent
        {
            get => _config.HeightFalloffExponent;
            set => Preview(config => config.HeightFalloffExponent = value);
        }

        [UsedImplicitly]
        [UIValue("peak-width")]
        public float PeakWidth
        {
            get => _config.PeakWidth;
            set => Preview(config => config.PeakWidth = value);
        }

        [UsedImplicitly]
        [UIValue("height-gain")]
        public float HeightGain
        {
            get => _config.HeightGain;
            set => Preview(config => config.HeightGain = value);
        }

        [UsedImplicitly]
        [UIValue("back-height-loss")]
        public float BackHeightLoss
        {
            get => _config.BackHeightLoss;
            set => Preview(config => config.BackHeightLoss = value);
        }

        [UsedImplicitly]
        [UIValue("back-height-falloff-exponent")]
        public float BackHeightFalloffExponent
        {
            get => _config.BackHeightFalloffExponent;
            set => Preview(config => config.BackHeightFalloffExponent = value);
        }

        [UsedImplicitly]
        [UIValue("magnet-height-strength-cap")]
        public float MagnetHeightStrengthCap
        {
            get => _config.MagnetHeightStrengthCap;
            set => Preview(config => config.MagnetHeightStrengthCap = value);
        }

        [UsedImplicitly]
        [UIValue("magnet-height-dead-zone-radius")]
        public float MagnetHeightDeadZoneRadius
        {
            get => _config.MagnetHeightDeadZoneRadius;
            set => Preview(config => config.MagnetHeightDeadZoneRadius = value);
        }

        [UsedImplicitly]
        [UIValue("maximum-height")]
        public float MaximumHeight
        {
            get => _config.MaximumHeight;
            set => Preview(config => config.MaximumHeight = value);
        }

        [UsedImplicitly]
        [UIValue("maximum-tilt-degrees")]
        public float MaximumTiltDegrees
        {
            get => _config.MaximumTiltDegrees;
            set => Preview(config => config.MaximumTiltDegrees = value);
        }

        [UsedImplicitly]
        [UIValue("tilt-peak-radius-multiplier")]
        public float TiltPeakRadiusMultiplier
        {
            get => _config.TiltPeakRadiusMultiplier;
            set => Preview(config => config.TiltPeakRadiusMultiplier = value);
        }

        [UsedImplicitly]
        [UIValue("tilt-return-radius-multiplier")]
        public float TiltReturnRadiusMultiplier
        {
            get => _config.TiltReturnRadiusMultiplier;
            set => Preview(config => config.TiltReturnRadiusMultiplier = value);
        }

        [UsedImplicitly]
        [UIValue("tilt-rise-exponent")]
        public float TiltRiseExponent
        {
            get => _config.TiltRiseExponent;
            set => Preview(config => config.TiltRiseExponent = value);
        }

        [UsedImplicitly]
        [UIValue("tilt-return-exponent")]
        public float TiltReturnExponent
        {
            get => _config.TiltReturnExponent;
            set => Preview(config => config.TiltReturnExponent = value);
        }

        [UsedImplicitly]
        [UIValue("inner-corner-fan")]
        public float InnerCornerFan
        {
            get => _config.InnerCornerFan;
            set => Preview(config => config.InnerCornerFan = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-spike-spring-strength")]
        public float FerrofluidSpikeSpringStrength
        {
            get => _config.FerrofluidSpikeSpringStrength;
            set => Preview(config => config.FerrofluidSpikeSpringStrength = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-spike-spring-damping")]
        public float FerrofluidSpikeSpringDamping
        {
            get => _config.FerrofluidSpikeSpringDamping;
            set => Preview(config => config.FerrofluidSpikeSpringDamping = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-spike-impulse-inward-gain")]
        public float FerrofluidSpikeImpulseInwardGain
        {
            get => _config.FerrofluidSpikeImpulseInwardGain;
            set => Preview(config => config.FerrofluidSpikeImpulseInwardGain = Mathf.Clamp(value, 0f, 4f));
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-spike-impulse-outward-gain")]
        public float FerrofluidSpikeImpulseOutwardGain
        {
            get => _config.FerrofluidSpikeImpulseOutwardGain;
            set => Preview(config => config.FerrofluidSpikeImpulseOutwardGain = Mathf.Clamp(value, 0f, 4f));
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-spike-impulse-lateral-gain")]
        public float FerrofluidSpikeImpulseLateralGain
        {
            get => _config.FerrofluidSpikeImpulseLateralGain;
            set => Preview(config => config.FerrofluidSpikeImpulseLateralGain = Mathf.Clamp(value, 0f, 4f));
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-spike-stretch-compression")]
        public float FerrofluidSpikeStretchCompression
        {
            get => _config.FerrofluidSpikeStretchCompression;
            set => Preview(config => config.FerrofluidSpikeStretchCompression = Mathf.Clamp(value, 0f, 3f));
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-primitive-spike-size")]
        public float FerrofluidPrimitiveSpikeSize
        {
            get => _config.FerrofluidPrimitiveSpikeSize;
            set => Preview(config => config.FerrofluidPrimitiveSpikeSize = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-primitive-flatten-radius")]
        public float FerrofluidPrimitiveFlattenRadius
        {
            get => _config.FerrofluidPrimitiveFlattenRadius;
            set => Preview(config => config.FerrofluidPrimitiveFlattenRadius = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-primitive-flatten-exponent")]
        public float FerrofluidPrimitiveFlattenExponent
        {
            get => _config.FerrofluidPrimitiveFlattenExponent;
            set => Preview(config => config.FerrofluidPrimitiveFlattenExponent = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-primitive-global-flatten")]
        public float FerrofluidPrimitiveGlobalFlatten
        {
            get => _config.FerrofluidPrimitiveGlobalFlatten;
            set => Preview(config => config.FerrofluidPrimitiveGlobalFlatten = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-sphere-bulge-scale")]
        public float FerrofluidSphereBulgeScale
        {
            get => _config.FerrofluidSphereBulgeScale;
            set => Preview(config => config.FerrofluidSphereBulgeScale = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-cube-spike-density")]
        public float FerrofluidCubeSpikeDensity
        {
            get => _config.FerrofluidCubeSpikeDensity;
            set => Preview(config => config.FerrofluidCubeSpikeDensity = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-sphere-spike-density")]
        public float FerrofluidSphereSpikeDensity
        {
            get => _config.FerrofluidSphereSpikeDensity;
            set => Preview(config => config.FerrofluidSphereSpikeDensity = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-cube-roundness")]
        public float FerrofluidCubeRoundness
        {
            get => _config.FerrofluidCubeRoundness;
            set => Preview(config => config.FerrofluidCubeRoundness = value);
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-sphere-chart-yaw")]
        public float FerrofluidSphereChartYaw
        {
            get => _config.FerrofluidSphereChartYaw;
            set => Preview(config => config.FerrofluidSphereChartYaw = value);
        }

        [UsedImplicitly]
        [UIValue("fluid-mesh-resolution")]
        public float FluidMeshResolution
        {
            get => _config.FluidMeshResolution;
            set => Preview(config => config.FluidMeshResolution = Mathf.RoundToInt(value));
        }

        [UsedImplicitly]
        [UIValue("fluid-mesh-screen-scale")]
        public float FluidMeshScreenScale
        {
            get => _config.FluidMeshScreenScale;
            set => Preview(config => config.FluidMeshScreenScale = Mathf.Clamp(value, 0.25f, 2f));
        }

        [UsedImplicitly]
        [UIValue("ferro-mesh-resolution")]
        public float FerroMeshResolution
        {
            get => _config.FerroMeshResolution;
            set => Preview(config => config.FerroMeshResolution = Mathf.RoundToInt(value));
        }

        [UsedImplicitly]
        [UIValue("ferro-adaptive-mesh-resolution")]
        public bool FerroAdaptiveMeshResolution
        {
            get => _config.FerroAdaptiveMeshResolution;
            set => Preview(config => config.FerroAdaptiveMeshResolution = value);
        }

        [UsedImplicitly]
        [UIValue("ferro-adaptive-smoothing")]
        public bool FerroAdaptiveSmoothing
        {
            get => _config.FerroAdaptiveSmoothing;
            set => Preview(config => config.FerroAdaptiveSmoothing = value);
        }

        [UsedImplicitly]
        [UIValue("surface-smoothing")]
        public float FerroSmoothingCloseWidth
        {
            get => _config.FerroSmoothingCloseWidth;
            set => Preview(config => config.FerroSmoothingCloseWidth = Mathf.Clamp(
                Mathf.RoundToInt(value),
                FerrofluidGpuSimulation.FarSurfaceSmoothingWidth,
                FerrofluidGpuSimulation.MaxSurfaceSmoothingWidth));
        }

        [UsedImplicitly]
        [UIValue("ferro-smoothing-close-distance")]
        public float FerroSmoothingCloseDistance
        {
            get => _config.FerroSmoothingCloseDistance;
            set => PreviewSurfaceDistance(
                value,
                0.1f,
                _config.FerroSmoothingMediumDistance - SurfaceDistanceStep,
                static (config, distance) => config.FerroSmoothingCloseDistance = distance);
        }

        [UsedImplicitly]
        [UIValue("ferro-smoothing-medium-distance")]
        public float FerroSmoothingMediumDistance
        {
            get => _config.FerroSmoothingMediumDistance;
            set => PreviewSurfaceDistance(
                value,
                _config.FerroSmoothingCloseDistance + SurfaceDistanceStep,
                _config.FerroSmoothingFarDistance - SurfaceDistanceStep,
                static (config, distance) => config.FerroSmoothingMediumDistance = distance);
        }

        [UsedImplicitly]
        [UIValue("ferro-smoothing-far-distance")]
        public float FerroSmoothingFarDistance
        {
            get => _config.FerroSmoothingFarDistance;
            set => PreviewSurfaceDistance(
                value,
                _config.FerroSmoothingMediumDistance + SurfaceDistanceStep,
                8f,
                static (config, distance) => config.FerroSmoothingFarDistance = distance);
        }

        [UsedImplicitly]
        [UIValue("ferro-cache-close-distance")]
        public float FerroCacheCloseDistance
        {
            get => _config.FerroCacheCloseDistance;
            set => PreviewSurfaceDistance(
                value,
                0.1f,
                _config.FerroCacheMediumDistance - SurfaceDistanceStep,
                static (config, distance) => config.FerroCacheCloseDistance = distance);
        }

        [UsedImplicitly]
        [UIValue("ferro-cache-medium-distance")]
        public float FerroCacheMediumDistance
        {
            get => _config.FerroCacheMediumDistance;
            set => PreviewSurfaceDistance(
                value,
                _config.FerroCacheCloseDistance + SurfaceDistanceStep,
                _config.FerroCacheFarDistance - SurfaceDistanceStep,
                static (config, distance) => config.FerroCacheMediumDistance = distance);
        }

        [UsedImplicitly]
        [UIValue("ferro-cache-far-distance")]
        public float FerroCacheFarDistance
        {
            get => _config.FerroCacheFarDistance;
            set => PreviewSurfaceDistance(
                value,
                _config.FerroCacheMediumDistance + SurfaceDistanceStep,
                8f,
                static (config, distance) => config.FerroCacheFarDistance = distance);
        }

        [UsedImplicitly]
        [UIValue("ferro-cache-close-size")]
        public float FerroCacheCloseSize
        {
            get => _config.FerroCacheCloseSize;
            set => Preview(config => config.FerroCacheCloseSize = ClampSurfaceCacheSize(value));
        }

        [UsedImplicitly]
        [UIValue("ferro-cache-medium-size")]
        public float FerroCacheMediumSize
        {
            get => _config.FerroCacheMediumSize;
            set => Preview(config => config.FerroCacheMediumSize = ClampSurfaceCacheSize(value));
        }

        [UsedImplicitly]
        [UIValue("ferro-cache-far-size")]
        public float FerroCacheFarSize
        {
            get => _config.FerroCacheFarSize;
            set => Preview(config => config.FerroCacheFarSize = ClampSurfaceCacheSize(value));
        }

        [UsedImplicitly]
        [UIValue("ferro-height-map-size")]
        public float FerroHeightMapSize
        {
            get => _config.FerroHeightMapSize;
            set => Preview(config => config.FerroHeightMapSize = Mathf.RoundToInt(value));
        }

        [UsedImplicitly]
        [UIValue("fixed-surface-smoothing")]
        public float FerrofluidSurfaceSmoothing
        {
            get => _config.FerrofluidSurfaceSmoothing;
            set => Preview(config => config.FerrofluidSurfaceSmoothing = Mathf.Clamp(Mathf.RoundToInt(value), 1, 6));
        }

        internal void Open(RectTransform anchor) => OpenModal(anchor, ModalKind.Tuning);

        internal void OpenPhysics(RectTransform anchor) => OpenModal(anchor, ModalKind.Physics);

        internal void OpenPerformance(RectTransform anchor) => OpenModal(anchor, ModalKind.Performance);

        private void OpenModal(RectTransform anchor, ModalKind modalKind)
        {
            if (_session.IsEditing)
                return;

            if (_markupRoot == null)
            {
                _markupRoot = new GameObject("ChromaGLS Ferrofluid Settings", typeof(RectTransform));
                _markupRoot.transform.SetParent(anchor, false);
                ParseModal();
            }

            if (_parserParams == null)
                return;

            _previewAnchor = anchor;
            if (modalKind == ModalKind.Physics)
                OpenPhysicsSession(() => _parserParams.EmitEvent("show-physics"));
            else if (modalKind == ModalKind.Performance)
                OpenPerformanceSession(() => _parserParams.EmitEvent("show-performance"));
            else
                OpenSession(() => _parserParams.EmitEvent("show-ferro"));
            ChromaGlsRequirementEffect.CreatePreview(anchor);
        }

        internal void OpenSession(Action showModal) => OpenSessionWith(showModal, ModalKind.Tuning);

        internal void OpenPhysicsSession(Action showModal) => OpenSessionWith(showModal, ModalKind.Physics);

        internal void OpenPerformanceSession(Action showModal) => OpenSessionWith(showModal, ModalKind.Performance);

        private void OpenSessionWith(Action showModal, ModalKind modalKind)
        {
            // The first native ModalView.Show briefly disables the modal (SetupView),
            // which fires CloseWithoutSaving; the show must precede the editing snapshot.
            showModal();
            _activeModal = modalKind;
            if (modalKind == ModalKind.Physics)
                _session.OpenPhysics();
            else if (modalKind == ModalKind.Performance)
                _session.OpenPerformance();
            else
                _session.OpenTuning();
            RefreshControls();
        }

        internal void CloseWithoutSaving()
        {
            if (!_session.IsEditing)
                return;

            _session.Cancel();
            HideModal();
        }

        internal void CloseForGameplay()
        {
            _session.Cancel();
            HideModal();
            TeardownModal();
        }

        public void Dispose()
        {
            CloseWithoutSaving();
            TeardownModal();
        }

        private void TeardownModal()
        {
            DestroyModal(ref _modalObject);
            DestroyModal(ref _physicsModalObject);
            DestroyModal(ref _performanceModalObject);
            _parserParams = null;
            if (_markupRoot != null)
            {
                UnityEngine.Object.Destroy(_markupRoot);
                _markupRoot = null;
            }
        }

        private static void DestroyModal(ref GameObject? modalObject)
        {
            if (modalObject == null)
                return;

            if (modalObject.TryGetComponent(out ModalView modalView))
                modalView.Hide(false);
            UnityEngine.Object.Destroy(modalObject);
            modalObject = null;
        }

        private void ParseModal()
        {
            using Stream? stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ModalResourceName);
            if (stream == null)
            {
                Plugin.Log.Warn("[ChromaGLS Ferro] the tweak view markup is missing; the TWEAK FERRO button will do nothing.");
                return;
            }

            using StreamReader reader = new(stream);
#if PRE_V1_40_8
            _parserParams = BSMLParser.instance.Parse(reader.ReadToEnd(), _markupRoot, this);
#else
            _parserParams = BSMLParser.Instance.Parse(reader.ReadToEnd(), _markupRoot, this);
#endif
            if (_modalObject != null)
                _modalObject.AddComponent<FerrofluidSettingsAnchorLifecycle>().Initialize(this);
            if (_physicsModalObject != null)
                _physicsModalObject.AddComponent<FerrofluidSettingsAnchorLifecycle>().Initialize(this);
            if (_performanceModalObject != null)
                _performanceModalObject.AddComponent<FerrofluidSettingsAnchorLifecycle>().Initialize(this);
        }

        private void HideModal()
        {
            if (_previewAnchor != null)
                ChromaGlsRequirementEffect.RemovePreview(_previewAnchor);

            string hideEvent = _activeModal == ModalKind.Physics
                ? "hide-physics"
                : _activeModal == ModalKind.Performance
                    ? "hide-performance"
                    : "hide-ferro";
            _parserParams?.EmitEvent(hideEvent);
        }

        [UsedImplicitly]
        private string FormatCornerGrip(float value)
            => value.ToString("F5", CultureInfo.InvariantCulture);

        [UsedImplicitly]
        private string FormatDegrees(float value)
            => value.ToString("F2", CultureInfo.InvariantCulture) + "°";

        [UsedImplicitly]
        private string FormatSmoothingDistance(float value)
            => value.ToString("F2", CultureInfo.InvariantCulture) + " m";

        private static int ClampSurfaceCacheSize(float value)
            => Mathf.Clamp(Mathf.RoundToInt(value), FerrofluidGpuSimulation.MinSurfaceCacheSize, FerrofluidGpuSimulation.MaxSurfaceCacheSize);

        private void PreviewSurfaceDistance(float value, float minimum, float maximum, Action<Config, float> update)
        {
            if (_loading)
                return;

            float distance = Mathf.Clamp(value, minimum, maximum);
            _session.Preview(config => update(config, distance));
            if (distance != value)
                RefreshControls();
        }

        private void Preview(Action<Config> update)
        {
            if (!_loading)
                _session.Preview(update);
        }

        private void RefreshControls()
        {
            _loading = true;
            try
            {
                _parserParams?.EmitEvent("refresh-ferro");
            }
            finally
            {
                _loading = false;
            }
        }

        [UsedImplicitly]
        [UIAction("ferro-cancel")]
        private void HandleCancel()
        {
            _session.Cancel();
            HideModal();
        }

        [UsedImplicitly]
        [UIAction("ferro-reset")]
        private void HandleReset()
        {
            _session.Reset();
            RefreshControls();
        }

        [UsedImplicitly]
        [UIAction("ferro-save")]
        private void HandleSave()
        {
            _session.Save();
            HideModal();
        }
    }

    internal sealed class FerrofluidSettingsAnchorLifecycle : MonoBehaviour
    {
        private FerrofluidSettingsUI? _controller;

        internal void Initialize(FerrofluidSettingsUI controller) => _controller = controller;

        private void OnDisable() => _controller?.CloseWithoutSaving();
    }
}
