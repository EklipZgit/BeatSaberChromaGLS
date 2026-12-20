namespace ChromaGLS.Settings
{
    public enum FerrofluidThinFilmBehavior
    {
        Low,
        Medium,
        High,
    }

    internal static class FerrofluidThinFilmSettings
    {
        internal const float LowPrimitiveLutOffset = 0.07f;
        internal const float LowTorusLutOffset = 0.13f;
        internal const float LowAngleRate = 1f;
        internal const float MediumLutOffset = 0.32f;
        internal const float HighLutOffset = 0.52f;
        internal const float ElevatedAngleRate = 0.83f;

        internal static FerrofluidThinFilmBehavior GetEffectiveBehavior(ReflectionQuality reflectionQuality, FerrofluidThinFilmBehavior configuredBehavior)
        {
            if (configuredBehavior == FerrofluidThinFilmBehavior.Medium && reflectionQuality == ReflectionQuality.None)
                return FerrofluidThinFilmBehavior.High;

            return configuredBehavior;
        }

        internal static float EvaluateLutOffset(Config config, FerrofluidSurfaceShape shape)
        {
            if (config.FerrofluidLutOffsetOverridden)
                return config.FerrofluidLutOffset;

            return GetEffectiveBehavior(config.ReflectionsQuality, config.FerrofluidThinFilmBehavior) switch
            {
                FerrofluidThinFilmBehavior.Medium => MediumLutOffset,
                FerrofluidThinFilmBehavior.High => HighLutOffset,
                _ => shape == FerrofluidSurfaceShape.Torus
                    ? LowTorusLutOffset
                    : LowPrimitiveLutOffset,
            };
        }

        internal static float EvaluateAngleRate(Config config)
        {
            if (config.FerrofluidThinFilmAngleRateOverridden)
                return config.FerrofluidThinFilmAngleRate;

            return GetEffectiveBehavior(config.ReflectionsQuality, config.FerrofluidThinFilmBehavior) switch
            {
                FerrofluidThinFilmBehavior.Medium or FerrofluidThinFilmBehavior.High => ElevatedAngleRate,
                _ => LowAngleRate,
            };
        }
    }
}
