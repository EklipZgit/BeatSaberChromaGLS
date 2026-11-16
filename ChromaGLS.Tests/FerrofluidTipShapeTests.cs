using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace ChromaGLS.Tests
{
    // Functional regression for the fixed primitive tip profile: after the tip controls were
    // removed the production profile must stay at the captured zero state — primitive AlmostIdentity
    // cap plus smoothstep cone and saturated linear cone, torus legacy blend. References are
    // computed independently of the implementation; rendered position parity is covered by the
    // native TipControl validation.
    [TestFixture]
    public class FerrofluidTipShapeTests
    {
        private static readonly object[] ShapeCases = { new object[] { 1, "cube" }, new object[] { 2, "sphere" } };
        private static readonly float[] Radii = { 0f, 0.01f, 0.04f, 0.1f, 0.2f, 0.25f, 0.35f, 0.5f, 0.8f, 1f };

        private static Type _shapeType = null!;
        private static Type _configType = null!;
        private static MethodInfo _profiles = null!;
        private static MethodInfo _cellMetric = null!;
        private static MethodInfo _spikeShape = null!;
        private static FieldInfo _heightMapScale = null!;
        private static FieldInfo _heightMapSmoothFactor = null!;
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

        private static (float smooth, float sharp) Probe(object shape, float r)
        {
            object config = Activator.CreateInstance(_configType, nonPublic: true)!;
            _configType.GetProperty("FerrofluidSpikeBaseCutoff")!.SetValue(config, 0f);
            Vector4 site = _sites[0];
            float worldRadius = r * site.w / (_spikeFactor * _cellMetricValue * _heightMapScaleValue);
            Vector3 surfacePoint = new(site.x + worldRadius, site.y, site.z);
            object[] arguments = { shape, surfacePoint, _sites, config, 0f, 0f };
            _profiles.Invoke(null, arguments);
            return ((float)arguments[4]!, (float)arguments[5]!);
        }

        [Test]
        public void PrimitiveProfileMatchesTheFixedZeroReference([ValueSource(nameof(ShapeCases))] object[] shapeCase)
        {
            object shape = Enum.ToObject(_shapeType, shapeCase[0]);
            foreach (float r in Radii)
            {
                (float smooth, float sharp) = Probe(shape, r);
                float distance = LegacyAlmostIdentity(ActualRadius(r), 0.12f, 0.02f);
                float coneHeight = 1f - distance;
                coneHeight = coneHeight * coneHeight * (3f - (2f * coneHeight));
                Assert.That(smooth, Is.EqualTo(coneHeight).Within(0.000001f), $"r {r}: primitive smooth profile must stay at the captured zero state");
                Assert.That(sharp, Is.EqualTo(Mathf.Clamp01(1f - distance)).Within(0.000001f), $"r {r}: primitive sharp profile must stay at the captured zero state");
            }
        }

        [Test]
        public void TorusProfileKeepsTheLegacyReference()
        {
            object torus = Enum.ToObject(_shapeType, 0);
            foreach (float r in Radii)
            {
                (float smooth, float sharp) = Probe(torus, r);
                float distance = LegacyAlmostIdentity(ActualRadius(r), 0.3f, 0.05f);
                float coneHeight = 1f - distance;
                coneHeight = coneHeight * coneHeight * (3f - (2f * coneHeight));
                float rounded = Mathf.Sqrt(Mathf.Max(0f, 1f - (distance * distance)));
                Assert.That(smooth, Is.EqualTo(Mathf.Lerp(coneHeight, rounded, 0.2f)).Within(0.000001f), $"r {r}: torus smooth profile must stay legacy");
                Assert.That(sharp, Is.EqualTo(Mathf.Clamp01((1f - distance) / 0.95f)).Within(0.000001f), $"r {r}: torus sharp profile must stay legacy");
            }
        }
    }
}
