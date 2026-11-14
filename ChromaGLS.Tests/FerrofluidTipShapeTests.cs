using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace ChromaGLS.Tests
{
    // Functional regression for the revised tip controls: negative roundness clamps to the
    // neutral profile, the sharpening slider steepens the upper half through one bounded
    // monotone warp, and positive roundness blends toward the dome. Rendered apex steepness
    // is covered by the native TipControl validation.
    [TestFixture]
    public class FerrofluidTipShapeTests
    {
        private static readonly object[] ShapeCases = { new object[] { 1, "cube" }, new object[] { 2, "sphere" } };

        private static Type _shapeType = null!;
        private static Type _configType = null!;
        private static MethodInfo _profiles = null!;
        private static MethodInfo _cellMetric = null!;
        private static MethodInfo _spikeShape = null!;
        private static FieldInfo _heightMapScale = null!;
        private static FieldInfo _heightMapSmoothFactor = null!;
        private static PropertyInfo _tipSetting = null!;
        private static PropertyInfo _capSetting = null!;
        private static float _spikeFactor;
        private static float _cellMetricValue;
        private static float _heightMapScaleValue;
        private static float _smoothFactorValue;
        private static Vector4[] _sites = null!;

        [OneTimeSetUp]
        public void SetUpReflection()
        {
            Assembly pluginAssembly = Assembly.Load("ChromaGLS");
            Type environmentType = pluginAssembly.GetType("ChromaGLS.Settings.FerrofluidEnvironmentObjects", throwOnError: true)!;
            Type simulationType = pluginAssembly.GetType("ChromaGLS.Settings.FerrofluidGpuSimulation", throwOnError: true)!;
            _shapeType = pluginAssembly.GetType("ChromaGLS.Settings.FerrofluidSurfaceShape", throwOnError: true)!;
            _configType = pluginAssembly.GetType("ChromaGLS.Settings.Config", throwOnError: true)!;
            _profiles = environmentType.GetMethod("EvaluatePrimitiveConeProfiles", BindingFlags.Static | BindingFlags.NonPublic)!;
            _cellMetric = simulationType.GetMethod("EvaluatePrimitiveCellMetric", BindingFlags.Static | BindingFlags.NonPublic)!;
            _spikeShape = simulationType.GetMethod("EvaluateSpikeShape", BindingFlags.Static | BindingFlags.NonPublic)!;
            _heightMapScale = simulationType.GetField("HeightMapScaleFactor", BindingFlags.Static | BindingFlags.NonPublic)!;
            _heightMapSmoothFactor = simulationType.GetField("HeightMapSmoothFactor", BindingFlags.Static | BindingFlags.NonPublic)!;
            _tipSetting = _configType.GetProperty("FerrofluidPrimitiveTipRoundness", BindingFlags.Instance | BindingFlags.Public)!;
            _capSetting = _configType.GetProperty("FerrofluidPrimitiveTipCapRounding", BindingFlags.Instance | BindingFlags.Public)!;
            object defaults = Activator.CreateInstance(_configType, nonPublic: true)!;
            _spikeFactor = ((Vector2)_spikeShape.Invoke(
                null,
                new[]
                {
                    _configType.GetProperty("FerrofluidSpikeBaseSize")!.GetValue(defaults),
                    _configType.GetProperty("FerrofluidSpikeHeightScale")!.GetValue(defaults),
                })!).x;
            _cellMetricValue = (float)_cellMetric.Invoke(null, new[] { _configType.GetProperty("FerrofluidPrimitiveSpikeSize")!.GetValue(defaults) })!;
            _heightMapScaleValue = (float)_heightMapScale.GetValue(null)!;
            _smoothFactorValue = (float)_heightMapSmoothFactor.GetValue(null)!;
            _sites = new[] { new Vector4(0f, 0.5f, 0f, 0.04f) };
        }

        private static float LegacyAlmostIdentity(float x, float m, float n)
        {
            if (x > m)
                return x;
            float a = (2f * n) - m;
            float b = (2f * m) - (3f * n);
            float t = x / m;
            return (((a * t) + b) * t * t) + n;
        }

        // Replicates the single-site smooth-min so references see the same normalized radius
        // the shader computes (it drifts slightly below 1 near the cell edge).
        private static float ActualRadius(float r)
        {
            float d = r / _spikeFactor;
            float blendT = Mathf.Clamp01((((1f - d) / _smoothFactorValue) + 1f) * 0.5f);
            float blend = blendT * blendT * (3f - (2f * blendT));
            float smoothed = Mathf.Lerp(1f, d, blend)
                - (blend * (1f - blend) * (_smoothFactorValue / (1f + (3f * _smoothFactorValue))));
            return Mathf.Clamp01(smoothed * _spikeFactor);
        }

        private static (float smooth, float sharp) Probe(object shape, float tipShape, float capRounding, float r)
        {
            object config = Activator.CreateInstance(_configType, nonPublic: true)!;
            _configType.GetProperty("FerrofluidSpikeBaseCutoff")!.SetValue(config, 0f);
            _tipSetting.SetValue(config, tipShape);
            _capSetting.SetValue(config, capRounding);
            Vector4 site = _sites[0];
            float worldRadius = r * site.w / (_spikeFactor * _cellMetricValue * _heightMapScaleValue);
            Vector3 surfacePoint = new(site.x + worldRadius, site.y, site.z);
            object[] arguments = { shape, surfacePoint, _sites, config, 0f, 0f };
            _profiles.Invoke(null, arguments);
            return ((float)arguments[4]!, (float)arguments[5]!);
        }

        [Test]
        public void NegativeTipRoundnessClampsToTheNeutralProfile([ValueSource(nameof(ShapeCases))] object[] shapeCase)
        {
            object shape = Enum.ToObject(_shapeType, shapeCase[0]);
            foreach (float cap in new[] { 0f, 0.5f, 1f })
            {
                foreach (float r in new[] { 0f, 0.01f, 0.04f, 0.1f, 0.2f, 0.25f, 0.35f, 0.5f, 0.8f, 1f })
                {
                    (float smoothNeg, float sharpNeg) = Probe(shape, -1f, cap, r);
                    (float smoothZero, float sharpZero) = Probe(shape, 0f, cap, r);
                    Assert.That(smoothNeg, Is.EqualTo(smoothZero).Within(0.0001f), $"cap {cap} r {r}: negative roundness must clamp to the neutral smooth profile");
                    Assert.That(sharpNeg, Is.EqualTo(sharpZero).Within(0.0001f), $"cap {cap} r {r}: negative roundness must clamp to the neutral sharp profile");
                }
            }
        }

        [Test]
        public void TipSharpeningSteepensOnlyTheUpperHalf([ValueSource(nameof(ShapeCases))] object[] shapeCase)
        {
            object shape = Enum.ToObject(_shapeType, shapeCase[0]);
            bool sawSteepening = false;
            foreach (float r in new[] { 0f, 0.01f, 0.04f, 0.1f, 0.2f, 0.25f, 0.35f, 0.5f, 0.8f, 1f })
            {
                (float smoothSoft, _) = Probe(shape, 0f, 0f, r);
                (float smoothSharp, _) = Probe(shape, 0f, 1f, r);
                // Outside the cap-transform region only the sharpening warp differs, so the
                // ordering is strict wherever the softer cap still sits in the upper half.
                if (r >= 0.2f && smoothSoft > 0.5f)
                    Assert.That(smoothSharp, Is.LessThan(smoothSoft - 0.005f), $"r {r}: sharpening 1 must pull the upper tip below sharpening 0");
                if (smoothSoft <= 0.5f)
                    Assert.That(smoothSharp, Is.EqualTo(smoothSoft).Within(0.0001f), $"r {r}: sharpening must keep the lower half identical");
                sawSteepening |= smoothSharp < smoothSoft - 0.005f;
            }
            Assert.That(sawSteepening, Is.True, "sharpening 1 must visibly steepen the upper tip");
        }

        [Test]
        public void FullTipRangeStaysFiniteBoundedAndMonotonic([ValueSource(nameof(ShapeCases))] object[] shapeCase)
        {
            object shape = Enum.ToObject(_shapeType, shapeCase[0]);
            foreach (float tipShape in new[] { 0f, 0.5f, 1f })
            {
                foreach (float cap in new[] { 0f, 0.5f, 1f })
                {
                    float previousSmooth = float.MaxValue;
                    float previousSharp = float.MaxValue;
                    foreach (float r in new[] { 0f, 0.01f, 0.04f, 0.1f, 0.2f, 0.25f, 0.35f, 0.5f, 0.8f, 1f })
                    {
                        (float smooth, float sharp) = Probe(shape, tipShape, cap, r);
                        Assert.That(!float.IsNaN(smooth) && !float.IsInfinity(smooth) && !float.IsNaN(sharp) && !float.IsInfinity(sharp), $"tip {tipShape} cap {cap} r {r}: profiles must stay finite");
                        Assert.That(smooth, Is.InRange(-0.0001f, 1.0001f), $"tip {tipShape} cap {cap} r {r}: smooth height bounds");
                        Assert.That(sharp, Is.InRange(-0.0001f, 1.0001f), $"tip {tipShape} cap {cap} r {r}: sharp height bounds");
                        Assert.That(smooth, Is.LessThanOrEqualTo(previousSmooth + 0.0001f), $"tip {tipShape} cap {cap} r {r}: smooth height must be radially nonincreasing");
                        Assert.That(sharp, Is.LessThanOrEqualTo(previousSharp + 0.0001f), $"tip {tipShape} cap {cap} r {r}: sharp height must be radially nonincreasing");
                        previousSmooth = smooth;
                        previousSharp = sharp;
                    }
                }
            }
        }

        [Test]
        public void PositiveTipRoundnessRaisesTheDomeProfile([ValueSource(nameof(ShapeCases))] object[] shapeCase)
        {
            object shape = Enum.ToObject(_shapeType, shapeCase[0]);
            bool sawRaise = false;
            foreach (float cap in new[] { 0f, 0.5f, 1f })
            {
                foreach (float r in new[] { 0f, 0.01f, 0.04f, 0.1f, 0.2f, 0.25f, 0.35f, 0.5f, 0.8f, 1f })
                {
                    (float smoothCone, _) = Probe(shape, 0f, cap, r);
                    (float smoothDome, _) = Probe(shape, 1f, cap, r);
                    Assert.That(smoothDome, Is.GreaterThanOrEqualTo(smoothCone - 0.0001f), $"cap {cap} r {r}: roundness must not lower the profile");
                    sawRaise |= smoothDome > smoothCone + 0.005f;
                }
            }
            Assert.That(sawRaise, Is.True, "roundness 1 must visibly raise the profile toward the dome");
        }

        [Test]
        public void TorusKeepsTheLegacyProfile()
        {
            object torus = Enum.ToObject(_shapeType, 0);
            foreach (float cap in new[] { 0f, 0.5f, 1f })
            {
                foreach (float r in new[] { 0f, 0.01f, 0.04f, 0.1f, 0.2f, 0.25f, 0.35f, 0.5f, 0.8f, 1f })
                {
                    (float smooth, float sharp) = Probe(torus, 0.5f, cap, r);
                    float distance = LegacyAlmostIdentity(ActualRadius(r), 0.3f, 0.05f);
                    float coneHeight = 1f - distance;
                    coneHeight = coneHeight * coneHeight * (3f - (2f * coneHeight));
                    float rounded = Mathf.Sqrt(Mathf.Max(0f, 1f - (distance * distance)));
                    Assert.That(smooth, Is.EqualTo(Mathf.Lerp(coneHeight, rounded, 0.2f)).Within(0.000001f), $"cap {cap} r {r}: torus smooth profile must stay legacy");
                    Assert.That(sharp, Is.EqualTo(Mathf.Clamp01((1f - distance) / 0.95f)).Within(0.000001f), $"cap {cap} r {r}: torus sharp profile must stay legacy");
                }
            }
        }
    }
}
