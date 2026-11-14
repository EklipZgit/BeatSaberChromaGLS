using System;
using System.Reflection;
using NUnit.Framework;

namespace ChromaGLS.Tests
{
    // Covers the short/wide tip correction: the pure aspect-sharpening formula shared between the
    // GPU site-deformation cache and the CPU displaced-position seam, plus the slider's config
    // default and tweak-session copy. Rendered width coverage lives in the native
    // TipControl validation.
    [TestFixture]
    public class FerrofluidTipAspectTests
    {
        private static MethodInfo _helper = null!;
        private static Type _configType = null!;
        private static PropertyInfo _aspectSetting = null!;

        [OneTimeSetUp]
        public void SetUpReflection()
        {
            Assembly pluginAssembly = Assembly.Load("ChromaGLS");
            Type deformation = pluginAssembly.GetType("ChromaGLS.Settings.FerrofluidPrimitiveDeformation", throwOnError: true)!;
            _configType = pluginAssembly.GetType("ChromaGLS.Settings.Config", throwOnError: true)!;
            _helper = deformation.GetMethod("EvaluateTipAspectSharpening", BindingFlags.Static | BindingFlags.NonPublic)!;
            _aspectSetting = _configType.GetProperty("FerrofluidPrimitiveTipAspectCorrection", BindingFlags.Instance | BindingFlags.Public)!;
            Assert.That(_helper, Is.Not.Null, "the CPU seam must mirror the GPU aspect formula");
            Assert.That(_aspectSetting, Is.Not.Null, "the correction needs a session-only config knob");
        }

        private static float Aspect(float legacy, float actualHeight, float footprintRadius, float correction)
        {
            return (float)_helper.Invoke(null, new object[] { legacy, actualHeight, footprintRadius, correction })!;
        }

        [Test]
        public void ZeroCorrectionKeepsTheLegacySharpening()
        {
            Assert.That(Aspect(0f, 0.03f, 0.04f, 0f), Is.EqualTo(0f).Within(0.000001f));
            Assert.That(Aspect(0.35f, 0.03f, 0.04f, 0f), Is.EqualTo(0.35f).Within(0.000001f));
        }

        [Test]
        public void ShortWideTipSharpenFully()
        {
            // height .03 on a .04 footprint is well below half the diameter, so a resting spike
            // must take the fully sharpened profile at full correction.
            Assert.That(Aspect(0f, 0.03f, 0.04f, 1f), Is.EqualTo(1f).Within(0.000001f));
            Assert.That(Aspect(0.2f, 0.03f, 0.04f, 1f), Is.EqualTo(1f).Within(0.000001f));
        }

        [Test]
        public void TallSlenderTipKeepsTheLegacySharpening()
        {
            // height .12 exceeds the .08 diameter, so magnet-centre spikes keep their own profile.
            Assert.That(Aspect(0f, 0.12f, 0.04f, 1f), Is.EqualTo(0f).Within(0.000001f));
            Assert.That(Aspect(0.35f, 0.12f, 0.04f, 1f), Is.EqualTo(0.35f).Within(0.000001f));
        }

        [Test]
        public void MidHeightBlendsAndNeverWeakensTheMagnet()
        {
            // height .06 is 75% of the .08 diameter, halfway through the .5..1 falloff window.
            Assert.That(Aspect(0f, 0.06f, 0.04f, 1f), Is.EqualTo(0.5f).Within(0.0001f));
            Assert.That(Aspect(0.8f, 0.06f, 0.04f, 1f), Is.EqualTo(0.8f).Within(0.000001f), "the magnet's own sharpening must win");
        }

        [Test]
        public void StrengthFourExtendsBeyondTheOldClamp()
        {
            // The correction is a strength, not a bounded weight: 4 must reach the composed
            // sharpening untouched instead of clamping at 1.
            Assert.That(Aspect(0f, 0.03f, 0.04f, 4f), Is.EqualTo(4f).Within(0.000001f));
            Assert.That(Aspect(0f, 0.06f, 0.04f, 4f), Is.EqualTo(2f).Within(0.0001f), "mid-height must scale the strength, not clamp it");
            Assert.That(Aspect(0.8f, 0.12f, 0.04f, 4f), Is.EqualTo(0.8f).Within(0.000001f), "a slender spike keeps the legacy sharpening even at strength 4");
            Assert.That(Aspect(0.2f, 0.6f, 0.4f, 4f), Is.EqualTo(Aspect(0.2f, 0.06f, 0.04f, 4f)).Within(0.000001f), "strength 4 stays scale invariant");
        }

        [Test]
        public void AspectWeightIsScaleInvariant()
        {
            Assert.That(Aspect(0.2f, 0.6f, 0.4f, 1f), Is.EqualTo(Aspect(0.2f, 0.06f, 0.04f, 1f)).Within(0.000001f), "height-to-diameter ratio, not absolute size, drives the correction");
        }

        [Test]
        public void MissingFootprintKeepsTheLegacySharpening()
        {
            Assert.That(Aspect(0.25f, 0.06f, 0f, 1f), Is.EqualTo(0.25f).Within(0.000001f));
        }

        [Test]
        public void CorrectionKnobDefaultsAndCopies()
        {
            object defaults = Activator.CreateInstance(_configType, nonPublic: true)!;
            Assert.That(_aspectSetting.GetValue(defaults), Is.EqualTo(1f).Within(0.0001f), "default must enable the correction");
            Type ignoreType = typeof(IPA.Config.Stores.GeneratedStore).Assembly.GetType("IPA.Config.Stores.Attributes.IgnoreAttribute", true)!;
            Assert.That(_aspectSetting.IsDefined(ignoreType, true), Is.True, "the correction must stay session-only like the other tweaks");

            Type tweakSettings = Assembly.Load("ChromaGLS").GetType("ChromaGLS.Settings.FerrofluidTweakSettings", true)!;
            MethodInfo copy = tweakSettings.GetMethod("Copy", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)!;
            object source = Activator.CreateInstance(_configType, nonPublic: true)!;
            object target = Activator.CreateInstance(_configType, nonPublic: true)!;
            _aspectSetting.SetValue(source, 0.35f);
            copy.Invoke(null, new[] { source, target });
            Assert.That(_aspectSetting.GetValue(target), Is.EqualTo(0.35f).Within(0.000001f), "the tweak copy must carry the correction through open/cancel/save");
        }
    }
}
