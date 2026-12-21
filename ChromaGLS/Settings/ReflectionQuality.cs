using System;

namespace ChromaGLS.Settings
{
    public enum ReflectionQuality
    {
        None,
        Low,
        High,
        Ultra,
    }

    internal static class ReflectionQualitySettings
    {
        internal static void Initialize(Config config, Func<int> readGraphicsMemoryMb)
        {
            if (config.ReflectionsQualityInitialized)
                return;

            config.ReflectionsQuality = GetInitialQuality(readGraphicsMemoryMb());
            config.ReflectionsQualityInitialized = true;
        }

        internal static ReflectionQuality GetInitialQuality(int graphicsMemoryMb)
        {
            if (graphicsMemoryMb > 8192)
                return ReflectionQuality.Ultra;

            return graphicsMemoryMb > 3072 ? ReflectionQuality.High : ReflectionQuality.Low;
        }

        internal static int GetResolution(ReflectionQuality quality)
            => quality switch
            {
                ReflectionQuality.None => 0,
                ReflectionQuality.Low or ReflectionQuality.High or ReflectionQuality.Ultra => 512,
                _ => throw new ArgumentOutOfRangeException(nameof(quality)),
            };

        internal static int GetMenuLightResolution(ReflectionQuality quality, bool closeToPlayer)
            => quality switch
            {
                ReflectionQuality.None => 0,
                ReflectionQuality.Low => closeToPlayer ? 2048 : 1024,
                ReflectionQuality.High => closeToPlayer ? 4096 : 2048,
                ReflectionQuality.Ultra => closeToPlayer ? 5020 : 4096,
                _ => throw new ArgumentOutOfRangeException(nameof(quality)),
            };

        internal static int GetRoomResolution(ReflectionQuality quality)
            => quality switch
            {
                ReflectionQuality.None => 0,
                ReflectionQuality.Low => 512,
                ReflectionQuality.High => 1024,
                ReflectionQuality.Ultra => 2048,
                _ => throw new ArgumentOutOfRangeException(nameof(quality)),
            };
    }
}
