using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ChromaGLS.Settings
{
    // Runs the native bloom chain without the display compositor: bloom lands in a bounded
    // temporary and the composite pass adds it to the unclamped source in linear HDR. The
    // native prefilter only samples a few source texels around each tap, so a 16K source
    // would skip most pixels before the fixed 2K pyramid; the input is box-reduced first.
    internal sealed class MenuLightReflectionBloom : IDisposable
    {
        private const int MaximumBloomWidth = 2048;
        private static readonly int BloomTextureId = Shader.PropertyToID("_ReflectionBloom");
        private static readonly int BloomStrengthId = Shader.PropertyToID("_ReflectionBloomStrength");
        private readonly Material _material;
        private readonly int _compositePass;

        internal MenuLightReflectionBloom(Shader shader)
        {
            _material = new Material(shader) { name = "ChromaGLS Reflection Bloom Composite", hideFlags = HideFlags.DontSave };
            _compositePass = _material.FindPass("REFLECTION_BLOOM_COMPOSITE");
            if (_compositePass < 0)
            {
                Object.Destroy(_material);
                throw new NotSupportedException("The parabolic floor reflection shader does not expose the REFLECTION_BLOOM_COMPOSITE pass.");
            }
        }

        public void Dispose()
        {
            Object.Destroy(_material);
        }

        internal void Render(MainEffectSO effect, RenderTexture source, RenderTexture destination)
        {
            if (!effect.hasPostProcessEffect)
            {
                Graphics.Blit(source, destination);
                return;
            }

            if (effect is PyramidBloomMainEffectSO pyramid)
            {
                RenderTexture bloom = GetBloomTemporary(source);
                RenderTexture filtered = source;
                try
                {
                    filtered = ReduceBloomInput(source, bloom);
                    pyramid._bloomRenderer.RenderBloom(
                        filtered,
                        bloom,
                        pyramid._bloomRadius,
                        pyramid._bloomIntensity,
                        pyramid._bloomFog.autoExposureLimit,
                        pyramid._downBloomIntensityOffset,
                        false,
                        false,
                        pyramid._pyramidWeightsParam,
                        pyramid._alphaWeights,
                        1f,
                        1f,
                        pyramid._preFilterPass,
                        pyramid._downsamplePass,
                        pyramid._upsamplePass,
#if V1_29_1
                        pyramid._finalUpsamplePass);
#else
                        pyramid._finalUpsamplePass,
                        pyramid._bloomFog.legacyAutoExposureEnabled,
                        true);
#endif
                    Composite(source, bloom, destination, pyramid._bloomBlendFactor);
                }
                finally
                {
                    if (!ReferenceEquals(filtered, source))
                        RenderTexture.ReleaseTemporary(filtered);

                    RenderTexture.ReleaseTemporary(bloom);
                }

                return;
            }

            if (effect is KawaseBloomMainEffectSO kawase)
            {
                RenderTexture bloom = GetBloomTemporary(source);
                RenderTexture filtered = source;
                try
                {
                    filtered = ReduceBloomInput(source, bloom);
                    kawase._kawaseBlurRenderer.Bloom(
                        filtered,
                        bloom,
                        0,
                        kawase._bloomIterations,
                        kawase._bloomBoost,
                        kawase._bloomAlphaWeights,
                        KawaseBlurRendererSO.WeightsType.AlphaWeights,
                        null);
                    Composite(source, bloom, destination, kawase._bloomIntensity);
                }
                finally
                {
                    if (!ReferenceEquals(filtered, source))
                        RenderTexture.ReleaseTemporary(filtered);

                    RenderTexture.ReleaseTemporary(bloom);
                }

                return;
            }

            effect.Render(source, destination, 1f);
        }

        // Bilinear-filtered 2x steps are exact 2x2 box averages on premultiplied HDR, so the
        // downsampled bloom input keeps radiance the native prefilter would have skipped.
        private static RenderTexture ReduceBloomInput(RenderTexture source, RenderTexture bloom)
        {
            RenderTexture current = source;
            try
            {
                while (current.width > bloom.width * 2 || current.height > bloom.height * 2)
                {
                    RenderTexture next = RenderTexture.GetTemporary(Math.Max(1, current.width / 2), Math.Max(1, current.height / 2), 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
                    try
                    {
                        next.filterMode = FilterMode.Bilinear;
                        next.wrapMode = TextureWrapMode.Clamp;
                        bool srgbWrite = GL.sRGBWrite;
                        try
                        {
                            GL.sRGBWrite = false;
                            Graphics.Blit(current, next);
                        }
                        finally
                        {
                            GL.sRGBWrite = srgbWrite;
                        }
                    }
                    catch
                    {
                        RenderTexture.ReleaseTemporary(next);
                        throw;
                    }

                    if (!ReferenceEquals(current, source))
                        RenderTexture.ReleaseTemporary(current);

                    current = next;
                }

                return current;
            }
            catch
            {
                if (!ReferenceEquals(current, source))
                    RenderTexture.ReleaseTemporary(current);

                throw;
            }
        }

        private static RenderTexture GetBloomTemporary(RenderTexture source)
        {
            int width = Math.Min(source.width, MaximumBloomWidth);
            int height = Math.Max(1, Mathf.RoundToInt((float)source.height * width / source.width));
            return RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.RGB111110Float, RenderTextureReadWrite.Linear);
        }

        private void Composite(RenderTexture source, RenderTexture bloom, RenderTexture destination, float strength)
        {
            _material.SetTexture(BloomTextureId, bloom);
            _material.SetFloat(BloomStrengthId, strength);
            Graphics.Blit(source, destination, _material, _compositePass);
        }
    }
}
