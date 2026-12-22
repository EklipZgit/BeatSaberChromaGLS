using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using CustomJSONData.CustomBeatmap;
using HarmonyLib;
using Newtonsoft.Json;
using NUnit.Framework;
using UnityEngine;

namespace ChromaGLS.Tests;

// Drive the production patches through the game's real V4 serializer, loader, light handler, and FloatTween.
// Scene services are the only replaced pieces; expected values follow Beat Saber 1.46/1.47's native color contract.
[TestFixture]
[NonParallelizable]
internal sealed class GlsV4ColorEasingBackportTests
{
    private const string HarmonyId = "com.eklipz.ChromaGLS";
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    private const float FixtureBpm = 176f;

    private static readonly Color SchemeColor0 = new(0f, 1f, 3f / 255f, 1f);
    private static readonly Color SchemeColor1 = new(139f / 255f, 0f, 1f, 1f);
    private static readonly Color SchemeColor0Boost = new(0f, 246f / 255f, 1f, 1f);
    private static readonly Color SchemeColor1Boost = new(1f, 156f / 255f, 0f, 1f);
    private static readonly float[] FixtureSampleTimes = [0.1f, 0.25f, 0.4f, 0.5f, 0.65f, 0.75f, 0.9f];

    private static readonly object[] NativeColorEasings =
    [
        new object[] { 1, "InQuad" }, new object[] { 2, "OutQuad" }, new object[] { 3, "InOutQuad" },
        new object[] { 4, "InSine" }, new object[] { 5, "OutSine" }, new object[] { 6, "InOutSine" },
        new object[] { 7, "InCubic" }, new object[] { 8, "OutCubic" }, new object[] { 9, "InOutCubic" },
        new object[] { 10, "InQuart" }, new object[] { 11, "OutQuart" }, new object[] { 12, "InOutQuart" },
        new object[] { 13, "InQuint" }, new object[] { 14, "OutQuint" }, new object[] { 15, "InOutQuint" },
        new object[] { 16, "InExpo" }, new object[] { 17, "OutExpo" }, new object[] { 18, "InOutExpo" },
        new object[] { 19, "InCirc" }, new object[] { 20, "OutCirc" }, new object[] { 21, "InOutCirc" },
        new object[] { 22, "InBack" }, new object[] { 23, "OutBack" }, new object[] { 24, "InOutBack" },
        new object[] { 25, "InElastic" }, new object[] { 26, "OutElastic" }, new object[] { 27, "InOutElastic" },
        new object[] { 28, "InBounce" }, new object[] { 29, "OutBounce" }, new object[] { 30, "InOutBounce" },
        new object[] { 100, "BeatSaberInOutBack" }, new object[] { 101, "BeatSaberInOutElastic" }, new object[] { 102, "BeatSaberInOutBounce" },
    ];

    private Harmony harmony = null!;
    private Harmony? services;
    private MethodInfo setEnabled = null!;
    private Type pluginType = null!;
    private Type effectType = null!;
    private Type nativeEventType = null!;
    private ConstructorInfo nativeEventConstructor = null!;
    private ConstructorInfo customEventConstructor = null!;
    private Type runtimeEaseType = null!;
    private Type runtimeColorType = null!;
    private Type tweenEaseType = null!;
    private FieldInfo nextEventField = null!;
    private MethodInfo handler = null!;
    private MethodInfo useBoostColors = null!;
    private bool v4Supported;

    [OneTimeSetUp]
    public void SetUp()
    {
        if (Type.GetType("Mono.Runtime") == null)
        {
            Assert.Ignore("Harmony detour verification requires Unity's Mono runtime.");
        }

        harmony = new Harmony(HarmonyId);
        Assembly plugin = Assembly.Load("ChromaGLS");
        pluginType = plugin.GetType("ChromaGLS.Plugin", true)!;
        object instance = TestHostCompat.GetUninitializedObject(pluginType);
        pluginType.GetField("_harmonyInstance", All)!.SetValue(instance, harmony);
        pluginType.GetField("_patchesApplied", All)!.SetValue(instance, false);
        pluginType.GetField("_instance", All)!.SetValue(null, instance);
        setEnabled = pluginType.GetMethod("SetEnabled", All)!;
        setEnabled.Invoke(null, [true]);

        foreach (string assemblyName in new[] { "BeatmapCore", "DataModels", "Tweening", "Main", "Colors", "HMRendering", "HMLib" })
        {
            try
            {
                Assembly.Load(assemblyName);
            }
            catch (FileNotFoundException)
            {
            }
        }

        nativeEventType = RequireType("LightColorBeatmapEventData");
        nativeEventConstructor = nativeEventType.GetConstructors().Single();
        Type customEventType = typeof(CustomData).Assembly.GetType("CustomJSONData.CustomBeatmap.CustomLightColorBeatmapEventData", true)!;
        customEventConstructor = customEventType.GetConstructors().Single();
        runtimeEaseType = RequireType("EaseType");
        runtimeColorType = RequireType("EnvironmentColorType");
        tweenEaseType = AccessTools.TypeByName("Tweening.FloatTween")
            .GetConstructors().Single(constructor => constructor.GetParameters().Length == 6)
            .GetParameters()[4].ParameterType;
        Type baseEventType = RequireType("BeatmapEventData");
        nextEventField = baseEventType.GetField("<nextSameTypeEventData>k__BackingField", All)
            ?? baseEventType.GetField("nextSameTypeEventData", All)!;
        effectType = RequireType("LightColorGroupEffect");
        handler = effectType.GetMethod("HandleColorChangeBeatmapEvent", All)!;
        useBoostColors = effectType.GetMethod("UseBoostColors", All)!;
        v4Supported = FindType("BeatmapDataLoaderVersion4.BeatmapDataLoader") != null;

        services = new Harmony("ChromaGLS.Tests.V4ColorServices");
        Type managerType = RequireType("LightWithIdManager");
        Type nativeTweenManager = RequireType("Tweening.TweeningManager");
        services.Patch(managerType.GetMethod("SetColorForId", All), prefix: new HarmonyMethod(typeof(GlsV4ColorEasingBackportTests), nameof(CaptureColor)));
        services.Patch(nativeTweenManager.GetMethod("ResumeTween", All), prefix: new HarmonyMethod(typeof(GlsV4ColorEasingBackportTests), nameof(SkipResume)));
        services.Patch(nativeTweenManager.GetMethod("KillAllTweens", All), prefix: new HarmonyMethod(typeof(GlsV4ColorEasingBackportTests), nameof(SkipResume)));
    }

    [OneTimeTearDown]
    public void TearDown()
    {
        services?.UnpatchSelf();
        services = null;
        setEnabled?.Invoke(null, [false]);
        harmony?.UnpatchSelf();
        pluginType?.GetField("_instance", All)!.SetValue(null, null);
    }

    [TestCaseSource(nameof(NativeColorEasings))]
    public void NativeV4ColorEasingSupportsAllBeatSaberEaseTypes(int saveId, string runtimeName)
    {
        IgnoreWithoutV4();
        object saveEvent = CreateSaveLightColorEvent(saveId, 2, 1f);
        object baseData = ConvertSaveLightColorEvent(1f, saveEvent);
        object runtimeEase = GetMemberValue(baseData, "easeType")!;
        object colorType = GetMemberValue(baseData, "colorType")!;
        Assert.That(runtimeEase.ToString(), Is.EqualTo(runtimeName), $"The real V4 converter must preserve save easing {saveId}.");

        object color0 = Enum.Parse(runtimeColorType, "Color0");
        object current = CreateNativeEvent(0f, 0.25f, 0, 0f, false, color0, RuntimeEase("Linear"));
        object next = CreateNativeEvent(1f, 1f, 0, 0f, false, colorType, runtimeEase);
        nextEventField.SetValue(current, next);

        WithColorEffect(60f, (effect, tween) =>
        {
            handler.Invoke(effect, [current]);
            bool overshootSeen = false;
            bool unclampedComponentSeen = false;
            foreach (float t in new[] { 0.25f, 0.5f, 0.75f })
            {
                Sample(tween, t);
                float eased = Interpolate(t, runtimeEase);
                Color expected = ExpectedNativeColor(current, next, false, t, 1f);
                AssertColor(capturedColor, expected, $"saveId={saveId} {runtimeName} t={t}");
                overshootSeen |= eased < 0f || eased > 1f;
                Color from = EndpointColor(current, false);
                Color to = EndpointColor(next, false);
                unclampedComponentSeen |= OvershootsEndpoint(expected.r, from.r, to.r)
                    || OvershootsEndpoint(expected.g, from.g, to.g)
                    || OvershootsEndpoint(expected.b, from.b, to.b)
                    || OvershootsEndpoint(expected.a, from.a, to.a);
            }

            if (runtimeName is "OutElastic" or "InBack" or "BeatSaberInOutBack")
            {
                Assert.That(overshootSeen, Is.True, runtimeName + " must exercise an overshooting interpolation input.");
                Assert.That(unclampedComponentSeen, Is.True,
                    runtimeName + " must preserve Color.LerpUnclamped overshoot instead of clamping it away.");
            }
        });
    }
    [Test]
    public void V4LightshowFixtureMatches147ColorAndLinearStrobeSemantics()
    {
        IgnoreWithoutV4();
        object[] colorEvents = LoadFixtureColorEvents();
        Assert.That(colorEvents, Has.Length.EqualTo(9), "The fixture must unpack exactly one color event at each group-0 beat.");
        foreach (object colorEvent in colorEvents)
        {
            Assert.That(colorEvent, Is.Not.TypeOf<ICustomData>(), "The native V4 fixture must remain outside the V3 custom-data path.");
        }

        float[] beats = [0f, 5f, 8f, 11f, 14f, 17f, 20f, 23f, 29f];
        WithColorEffect(FixtureBpm, (effect, tween) =>
        {
            bool boost = false;
            for (int index = 0; index < colorEvents.Length; index++)
            {
                if (beats[index] is 11f or 23f)
                {
                    boost = true;
                    useBoostColors.Invoke(effect, [true]);
                }
                else if (beats[index] == 20f)
                {
                    boost = false;
                    useBoostColors.Invoke(effect, [false]);
                }

                object current = colorEvents[index];
                handler.Invoke(effect, [current]);
                if (index + 1 >= colorEvents.Length)
                {
                    continue;
                }

                object next = colorEvents[index + 1];
                object? linkedNext = GetMemberValue(current, "nextSameTypeEventData");
                Assert.That(linkedNext, Is.SameAs(next), $"Beat {beats[index]} must link to the next element-1 color event.");
                object nextEase = GetMemberValue(next, "easeType")!;
                if (nextEase.ToString() == "None")
                {
                    continue;
                }

                float oneBeatDuration = 60f / FixtureBpm;
                foreach (float t in FixtureSampleTimes)
                {
                    Sample(tween, t);
                    Color expected = ExpectedNativeColor(current, next, boost, t, oneBeatDuration);
                    string message = $"beat {beats[index]}->{beats[index + 1]} boost={boost} t={t}";
                    AssertColor(capturedColor, expected, message);

                    if (index == 1 && Mathf.Approximately(t, 0.75f))
                    {
                        float phase = NativePhase(current, next, t, oneBeatDuration);
                        Assert.That(phase, Is.GreaterThan(0.5f), "The beat 5->8 hard-strobe sample must land on the strobe half-cycle.");
                        Assert.That(capturedColor.a, Is.EqualTo(0f).Within(0.0005f),
                            "Beat 5->8 hard strobe must hit alpha 0 immediately; fromStrobeBrightness must not collapse to the normal alpha.");
                    }

                    if (index == 6 && Mathf.Approximately(t, 0.5f))
                    {
                        float eased = Interpolate(t, nextEase);
                        Assert.That(eased, Is.GreaterThan(1f), "Beat 20->23 must exercise OutElastic overshoot.");
                        Color overshootFrom = EndpointColor(current, boost);
                        Color overshootTo = EndpointColor(next, boost);
                        bool overshoots = OvershootsEndpoint(capturedColor.r, overshootFrom.r, overshootTo.r)
                            || OvershootsEndpoint(capturedColor.g, overshootFrom.g, overshootTo.g)
                            || OvershootsEndpoint(capturedColor.b, overshootFrom.b, overshootTo.b);
                        Assert.That(overshoots, Is.True,
                            "Beat 20->23 OutElastic must preserve unclamped color overshoot.");
                    }

                    if (index == 7 && Mathf.Approximately(t, 0.25f))
                    {
                        float linearBrightness = Mathf.LerpUnclamped(0f, 0.5f, t);
                        float easedBrightness = Mathf.LerpUnclamped(0f, 0.5f, Interpolate(t, nextEase));
                        Assert.That(linearBrightness, Is.Not.EqualTo(easedBrightness).Within(0.01f),
                            "Beat 23->29 must distinguish linear strobe brightness from the InOutQuad color interval.");
                        Color easedStrobeHypothetical = ExpectedNativeColor(current, next, boost, t, oneBeatDuration, linearStrobeBrightness: false);
                        Assert.That(capturedColor.a, Is.Not.EqualTo(easedStrobeHypothetical.a).Within(0.0005f),
                            "Beat 23->29 must blend toward the linearly interpolated strobe brightness while color uses InOutQuad.");
                    }
                }
            }
        });
    }
    [Test]
    public void V4LightshowFixtureLoadsWithoutCrashingWhenCustomJsonDataUnpackPatchIsActive()
    {
        IgnoreWithoutV4();
        Type? unpackCustomify = typeof(CustomData).Assembly.GetType("CustomJSONData.HarmonyPatches.EventDataBoxUnpackCustomify");
        Harmony? cjdHarmony = null;
        bool renderingDisabled = false;
        try
        {
            if (unpackCustomify != null)
            {
                cjdHarmony = new Harmony("ChromaGLS.Tests.CustomJsonDataUnpack");
                cjdHarmony.CreateClassProcessor(unpackCustomify).Patch();
            }

            object[] colorEvents = LoadFixtureColorEvents();
            AssertPlainFixtureEvents(colorEvents);
            AssertFixtureNativeStrobeSemantics(colorEvents);

            setEnabled.Invoke(null, [false]);
            renderingDisabled = true;
            object[] disabledColorEvents = LoadFixtureColorEvents();
            AssertPlainFixtureEvents(disabledColorEvents);
            setEnabled.Invoke(null, [true]);
            renderingDisabled = false;

            if (unpackCustomify != null)
            {
                AssertNonV4LightColorBoxUnpackStillProducesCustomEvents();
            }
        }
        finally
        {
            if (renderingDisabled)
            {
                setEnabled.Invoke(null, [true]);
            }

            cjdHarmony?.UnpatchSelf();
        }
    }

    [Test]
    public void NativeV4StrobeBrightnessInterpolatesLinearlyWhileColorEases()
    {
        object color0 = Enum.Parse(runtimeColorType, "Color0");
        object color1 = Enum.Parse(runtimeColorType, "Color1");
        if (v4Supported)
        {
            foreach (string easeName in new[] { "InQuad", "OutCubic" })
            {
                object ease = RuntimeEase(easeName);
                object current = CreateNativeEvent(0f, 1f, 4, 0f, false, color0, RuntimeEase("Linear"));
                object next = CreateNativeEvent(1f, 0f, 4, 0.8f, false, color1, ease);
                nextEventField.SetValue(current, next);
                WithColorEffect(60f, (effect, tween) =>
                {
                    handler.Invoke(effect, [current]);
                    Sample(tween, 0.2f);
                    Color strobeSample = capturedColor;
                    Color strobeExpected = ExpectedNativeColor(current, next, false, 0.2f, 1f);
                    AssertColor(strobeSample, strobeExpected, $"native {easeName} strobe half-cycle");
                    Assert.That(strobeSample.a, Is.EqualTo(Mathf.LerpUnclamped(0f, 0.8f, 0.2f)).Within(0.0005f),
                        $"native {easeName} strobe alpha must use linear t, not eased interval progress");

                    Sample(tween, 0.3f);
                    Color normalExpected = ExpectedNativeColor(current, next, false, 0.3f, 1f);
                    AssertColor(capturedColor, normalExpected, $"native {easeName} normal half-cycle");
                });
            }
        }

        object inQuad = RuntimeEase("InQuad");
        bool legacyStrobeFields = customEventConstructor.GetParameters().All(parameter => parameter.Name != "strobeBrightness");
        CustomData currentData = new();
        CustomData nextData = new() { ["easing"] = 1 };
        if (legacyStrobeFields)
        {
            currentData["cg_sb"] = 0f;
            currentData["cg_sf"] = false;
            nextData["cg_sb"] = 0.8f;
            nextData["cg_sf"] = false;
        }

        object customCurrent = CreateCustomEvent(0f, 1f, 4, 0f, false, color0, RuntimeEase("Linear"), currentData);
        object customNext = CreateCustomEvent(1f, 0f, 4, 0.8f, false, color1, inQuad, nextData);
        nextEventField.SetValue(customCurrent, customNext);
        WithColorEffect(60f, (effect, tween) =>
        {
            handler.Invoke(effect, [customCurrent]);
            Sample(tween, 0.2f);
            float easedT = Interpolate(0.2f, inQuad);
            Color expectedColor = Color.LerpUnclamped(EndpointColor(customCurrent, false), EndpointColor(customNext, false), easedT);
            expectedColor = WithAlpha(expectedColor, Mathf.LerpUnclamped(0f, 0.8f, easedT));
            AssertColor(capturedColor, expectedColor, "V3 custom easing strobe half-cycle");
            Assert.That(capturedColor.a, Is.EqualTo(Mathf.LerpUnclamped(0f, 0.8f, easedT)).Within(0.0005f),
                "The existing V3 ICustomData contract must continue easing strobeBrightness with intervalT.");
        });
    }

    [TestCase("InQuad")]
    [TestCase("Linear")]
    public void NativeV4FadeInStrobeDoesNotCollapseOrShiftPhase(string easeName)
    {
        IgnoreWithoutV4();
        object color0 = Enum.Parse(runtimeColorType, "Color0");
        object color1 = Enum.Parse(runtimeColorType, "Color1");
        object ease = RuntimeEase(easeName);
        object current = CreateNativeEvent(0f, 1f, 0, 0f, true, color0, RuntimeEase("Linear"));
        object next = CreateNativeEvent(5f, 1f, 1, 0f, true, color1, ease);
        nextEventField.SetValue(current, next);

        WithColorEffect(60f, (effect, tween) =>
        {
            handler.Invoke(effect, [current]);
            foreach (float t in new[] { 0.2f, 0.5f, 0.8f })
            {
                Sample(tween, t);
                float phase = NativePhase(current, next, t, 1f);
                Assert.That(phase, Is.EqualTo((2.5f * t * t) % 1f).Within(0.0005f),
                    $"{easeName} t={t}: the native fade-in phase must not be shifted to the destination phase.");
                Color expected = ExpectedNativeColor(current, next, false, t, 1f);
                AssertColor(capturedColor, expected, $"{easeName} uncollapsed fade-in strobe t={t}");
                Assert.That(GetSingle(next, "strobeBrightness"), Is.EqualTo(0f).Within(0.000001f));
            }
        });
    }

    private void IgnoreWithoutV4()
    {
        if (!v4Supported)
        {
            Assert.Ignore("Beat Saber versions before 1.37.1 do not expose the V4 lightshow loader.");
        }
    }
    private object CreateSaveLightColorEvent(int easeId, int colorType, float brightness, int strobeFrequency = 0, float strobeBrightness = 0f, bool strobeFade = false)
    {
        Type saveEventType = RequireType("BeatmapSaveDataVersion4.LightColorEvent");
        object saveEvent = Activator.CreateInstance(saveEventType)!;
        SetEnumField(saveEvent, "e", easeId);
        SetEnumField(saveEvent, "c", colorType);
        SetField(saveEvent, "b", brightness);
        SetField(saveEvent, "f", strobeFrequency);
        SetField(saveEvent, "sb", strobeBrightness);
        SetField(saveEvent, "sf", strobeFade ? 1 : 0);
        return saveEvent;
    }

    private static void SetEnumField(object instance, string name, int value)
    {
        FieldInfo field = instance.GetType().GetField(name, All)!;
        field.SetValue(instance, Enum.ToObject(field.FieldType, value));
    }

    private static void SetField(object instance, string name, object value)
    {
        FieldInfo field = instance.GetType().GetField(name, All)!;
        field.SetValue(instance, Convert.ChangeType(value, field.FieldType));
    }

    private object ConvertSaveLightColorEvent(float beat, object saveEvent)
    {
        Type converterType = RequireType("BeatmapDataLoaderVersion4.LightColorBaseDataConverter");
        MethodInfo convert = converterType.GetMethod("Convert", All)!;
        return convert.Invoke(null, [beat, saveEvent])!;
    }

    private object CreateNativeEvent(
        float time,
        float brightness,
        int strobeFrequency,
        float strobeBrightness,
        bool strobeFade,
        object colorType,
        object easeType)
    {
        return CreateEvent(nativeEventConstructor, time, brightness, strobeFrequency, strobeBrightness, strobeFade, colorType, easeType, null);
    }

    private object CreateCustomEvent(
        float time,
        float brightness,
        int strobeFrequency,
        float strobeBrightness,
        bool strobeFade,
        object colorType,
        object easeType,
        CustomData customData)
    {
        return CreateEvent(customEventConstructor, time, brightness, strobeFrequency, strobeBrightness, strobeFade, colorType, easeType, customData);
    }

    private object CreateEvent(
        ConstructorInfo constructor,
        float time,
        float brightness,
        int strobeFrequency,
        float strobeBrightness,
        bool strobeFade,
        object colorType,
        object easeType,
        CustomData? customData)
    {
        ParameterInfo[] parameters = constructor.GetParameters();
        object?[] args = new object?[parameters.Length];
        for (int index = 0; index < parameters.Length; index++)
        {
            ParameterInfo parameter = parameters[index];
            object? value = parameter.Name switch
            {
                "time" => time,
                "brightness" => brightness,
                "easeType" => easeType,
                "transitionType" => Enum.Parse(parameter.ParameterType, "Interpolate"),
                "colorType" => colorType,
                "strobeBeatFrequency" => strobeFrequency,
                "strobeBrightness" => strobeBrightness,
                "strobeFade" => strobeFade,
                "customData" => customData ?? new CustomData(),
                "usePreviousValue" => false,
                _ => null,
            };
            if (value != null && parameter.ParameterType.IsValueType && !parameter.ParameterType.IsInstanceOfType(value))
            {
                value = Convert.ChangeType(value, parameter.ParameterType);
            }

            args[index] = value ?? (parameter.ParameterType.IsValueType ? Activator.CreateInstance(parameter.ParameterType) : null);
        }

        return constructor.Invoke(args);
    }

    private object RuntimeEase(string name) => Enum.Parse(runtimeEaseType, name);

    private void AssertPlainFixtureEvents(object[] colorEvents)
    {
        Assert.That(colorEvents, Has.Length.EqualTo(9), "The fixture must unpack exactly one color event at each group-0 beat.");
        foreach (object colorEvent in colorEvents)
        {
            Assert.That(colorEvent, Is.Not.InstanceOf<ICustomData>(), "V4 events must remain plain native events even while CustomJSONData's unpack transpiler is active.");
        }
    }

    private void AssertFixtureNativeStrobeSemantics(object[] colorEvents)
    {
        float oneBeatDuration = 60f / FixtureBpm;
        WithColorEffect(FixtureBpm, (effect, tween) =>
        {
            object current = colorEvents[1];
            object next = colorEvents[2];
            handler.Invoke(effect, [current]);
            Sample(tween, 0.75f);
            float phase = NativePhase(current, next, 0.75f, oneBeatDuration);
            Assert.That(phase, Is.GreaterThan(0.5f), "The beat 5->8 hard-strobe sample must land on the strobe half-cycle.");
            AssertColor(capturedColor, ExpectedNativeColor(current, next, false, 0.75f, oneBeatDuration), "beat 5->8 hard strobe");
            Assert.That(capturedColor.a, Is.EqualTo(0f).Within(0.0005f),
                "Beat 5->8 hard strobe must hit alpha 0, proving the interval remains native rather than collapsed.");
        });

        WithColorEffect(FixtureBpm, (effect, tween) =>
        {
            useBoostColors.Invoke(effect, [true]);
            object current = colorEvents[7];
            object next = colorEvents[8];
            handler.Invoke(effect, [current]);
            Sample(tween, 0.25f);
            Color expected = ExpectedNativeColor(current, next, true, 0.25f, oneBeatDuration);
            AssertColor(capturedColor, expected, "beat 23->29 linear strobe brightness");
            Color easedStrobeHypothetical = ExpectedNativeColor(current, next, true, 0.25f, oneBeatDuration, linearStrobeBrightness: false);
            Assert.That(capturedColor.a, Is.Not.EqualTo(easedStrobeHypothetical.a).Within(0.0005f),
                "Beat 23->29 must keep linear strobe brightness while color uses InOutQuad.");
        });
    }

    private void AssertNonV4LightColorBoxUnpackStillProducesCustomEvents()
    {
        Type boxType = RequireType("LightColorBeatmapEventDataBox");
        MethodInfo unpack = boxType.GetMethod("Unpack", All)!;
        ParameterInfo? outputParameter = unpack.GetParameters()
            .FirstOrDefault(parameter => parameter.ParameterType.IsGenericType
                && parameter.ParameterType.GetGenericTypeDefinition() == typeof(List<>));
        if (outputParameter == null)
        {
            return;
        }

        object box = CreateNonV4LightColorBox(boxType);
        object output = Activator.CreateInstance(outputParameter.ParameterType)!;
        object? lightEventConverter = CreateNoConvertLightEventConverter();
        ParameterInfo[] parameters = unpack.GetParameters();
        object?[] args = new object?[parameters.Length];
        for (int index = 0; index < parameters.Length; index++)
        {
            ParameterInfo parameter = parameters[index];
            if (parameter.ParameterType == outputParameter.ParameterType)
            {
                args[index] = output;
            }
            else if (parameter.ParameterType.Name == "IBeatToTimeConverter")
            {
                args[index] = TestHostCompat.CreateProxy(parameter.ParameterType, typeof(BpmProxy));
            }
            else if (lightEventConverter != null && parameter.ParameterType.IsInstanceOfType(lightEventConverter))
            {
                args[index] = lightEventConverter;
            }
            else if (parameter.Name == "maxBeat")
            {
                args[index] = float.MaxValue;
            }
            else
            {
                args[index] = parameter.ParameterType.IsValueType ? Activator.CreateInstance(parameter.ParameterType) : null;
            }
        }

        unpack.Invoke(box, args);
        IList outputList = (IList)output;
        Assert.That(outputList.Count, Is.GreaterThan(0), "The non-V4 probe box must emit at least one light color event.");
        Assert.That(outputList[0], Is.InstanceOf<ICustomData>(),
            "CustomJSONData's unpack transpiler must remain active for non-V4 boxes so V3 behavior is untouched.");
        Assert.That(outputList[0]!.GetType().Name, Is.EqualTo("CustomLightColorBeatmapEventData"));
    }

    private object CreateNonV4LightColorBox(Type boxType)
    {
        ConstructorInfo boxConstructor = boxType.GetConstructors(All).Single();
        ParameterInfo[] parameters = boxConstructor.GetParameters();
        object filter = CreateRuntimeIndexFilter(parameters[0].ParameterType);
        Type baseDataType = parameters[parameters.Length - 1].ParameterType.GetElementType()
            ?? parameters[parameters.Length - 1].ParameterType.GetGenericArguments()[0];
        object baseData = CreateNonV4LightColorBaseData(baseDataType);
        Array baseDataList = Array.CreateInstance(baseDataType, 1);
        baseDataList.SetValue(baseData, 0);
        object?[] args = new object?[parameters.Length];
        for (int index = 0; index < parameters.Length; index++)
        {
            ParameterInfo parameter = parameters[index];
            if (parameter.ParameterType.IsInstanceOfType(filter))
            {
                args[index] = filter;
            }
            else if (parameter.ParameterType.IsInstanceOfType(baseDataList))
            {
                args[index] = baseDataList;
            }
            else if (parameter.ParameterType.IsEnum)
            {
                args[index] = Enum.GetValues(parameter.ParameterType).GetValue(0);
            }
            else if (parameter.ParameterType == typeof(float))
            {
                args[index] = 1f;
            }
            else
            {
                args[index] = parameter.ParameterType.IsValueType ? Activator.CreateInstance(parameter.ParameterType) : null;
            }
        }

        return boxConstructor.Invoke(args);
    }

    private static object CreateRuntimeIndexFilter(Type filterType)
    {
        ConstructorInfo constructor = filterType.GetConstructors(All)
            .OrderByDescending(candidate => candidate.GetParameters().Length)
            .First();
        ParameterInfo[] parameters = constructor.GetParameters();
        object?[] args = new object?[parameters.Length];
        for (int index = 0; index < parameters.Length; index++)
        {
            ParameterInfo parameter = parameters[index];
            object? value = parameter.Name switch
            {
                "start" => 0,
                "step" => 1,
                "count" => 1,
                "groupSize" => 1,
                "end" => 1,
                "seed" => 0,
                "chunkSize" => 1,
                "chunks" => 1,
                "limit" => 1f,
                _ => null,
            };
            if (value == null && parameter.ParameterType.IsEnum)
            {
                value = Enum.GetValues(parameter.ParameterType).GetValue(0);
            }

            args[index] = value ?? (parameter.ParameterType.IsValueType ? Activator.CreateInstance(parameter.ParameterType) : null);
        }

        return constructor.Invoke(args);
    }

    private object CreateNonV4LightColorBaseData(Type baseDataType)
    {
        Type? customBaseDataType = typeof(CustomData).Assembly.GetType("CustomJSONData.CustomBeatmap.BaseData.CustomLightColorBaseData");
        Type createdType = customBaseDataType != null && baseDataType.IsAssignableFrom(customBaseDataType)
            ? customBaseDataType
            : baseDataType;
        ConstructorInfo constructor = createdType.GetConstructors(All)
            .OrderByDescending(candidate => candidate.GetParameters().Length)
            .First();
        ParameterInfo[] parameters = constructor.GetParameters();
        object?[] args = new object?[parameters.Length];
        for (int index = 0; index < parameters.Length; index++)
        {
            ParameterInfo parameter = parameters[index];
            object? value = parameter.Name switch
            {
                "beat" => 0f,
                "usePreviousValue" => false,
                "easeType" => RuntimeEase("Linear"),
                "colorType" => Enum.Parse(runtimeColorType, "Color0"),
                "brightness" => 1f,
                "strobeBeatFrequency" => 0,
                "strobeBrightness" => 0f,
                "strobeFade" => false,
                "customData" => new CustomData(),
                "version" => new Version(3, 0, 0),
                _ => null,
            };
            if (value == null && parameter.ParameterType.IsEnum)
            {
                value = Enum.GetValues(parameter.ParameterType).GetValue(0);
            }

            args[index] = value ?? (parameter.ParameterType.IsValueType ? Activator.CreateInstance(parameter.ParameterType) : null);
        }

        return constructor.Invoke(args);
    }

    private object[] LoadFixtureColorEvents()
    {
        string path = Path.Combine(TestContext.CurrentContext.TestDirectory, "Fixtures", "v4-color-easings-1-47.lightshow.json");
        Type lightshowType = RequireType("BeatmapSaveDataVersion4.LightshowSaveData");
        object lightshow = JsonConvert.DeserializeObject(File.ReadAllText(path), lightshowType)!;
        Assert.That(lightshow, Is.Not.Null, "Newtonsoft must deserialize the fixture into the real V4 lightshow type.");

        Type beatmapDataType = RequireType("BeatmapData");
        object beatmapData = Activator.CreateInstance(beatmapDataType, 4)!;
        object bpmTimeProcessor = CreateBpmTimeProcessor();
        object environmentKeywords = Activator.CreateInstance(RequireType("EnvironmentKeywords"), new object[] { new string[0] })!;
        object environmentLightGroups = TestHostCompat.CreateProxy(RequireType("IEnvironmentLightGroups"), typeof(EnvironmentLightGroupsProxy));
        object? lightEventConverter = CreateNoConvertLightEventConverter();

        Type loaderType = RequireType("BeatmapDataLoaderVersion4.BeatmapDataLoader");
        MethodInfo loadLightshow = loaderType.GetMethod("LoadLightshow", All)!;
        object?[] args = loadLightshow.GetParameters().Select(parameter =>
        {
            if (parameter.ParameterType == beatmapDataType)
            {
                return beatmapData;
            }

            if (parameter.ParameterType == lightshowType)
            {
                return lightshow;
            }

            if (parameter.ParameterType == bpmTimeProcessor.GetType())
            {
                return bpmTimeProcessor;
            }

            if (parameter.ParameterType == environmentKeywords.GetType())
            {
                return environmentKeywords;
            }

            if (parameter.ParameterType.IsInstanceOfType(environmentLightGroups))
            {
                return environmentLightGroups;
            }

            if (lightEventConverter != null && parameter.ParameterType.IsInstanceOfType(lightEventConverter))
            {
                return lightEventConverter;
            }

            return parameter.ParameterType.IsValueType ? Activator.CreateInstance(parameter.ParameterType) : null;
        }).ToArray();
        loadLightshow.Invoke(null, args);
        beatmapDataType.GetMethod("ProcessRemainingData", All)!.Invoke(beatmapData, null);
        beatmapDataType.GetMethod("ProcessAndSortBeatmapData", All)!.Invoke(beatmapData, null);

        IEnumerable allItems = (IEnumerable)beatmapDataType.GetProperty("allBeatmapDataItems", All)!.GetValue(beatmapData)!;
        List<object> events = new();
        foreach (object item in allItems)
        {
            if (nativeEventType.IsInstanceOfType(item))
            {
                events.Add(item);
            }
        }

        return events.OrderBy(item => GetSingle(item, "time")).ToArray();
    }

    private object CreateBpmTimeProcessor()
    {
        Type processorType = RequireType("BpmTimeProcessor");
        ConstructorInfo constructor = processorType.GetConstructors()
            .First(candidate => candidate.GetParameters().Length == 2 && candidate.GetParameters()[0].ParameterType == typeof(float));
        Type elementType = constructor.GetParameters()[1].ParameterType.GetGenericArguments()[0];
        Array empty = Array.CreateInstance(elementType, 0);
        return constructor.Invoke([FixtureBpm, empty]);
    }

    private static object? CreateNoConvertLightEventConverter()
    {
        Type? converterType = FindType("BeatmapLightEventConverterNoConvert");
        if (converterType == null)
        {
            return null;
        }

        ConstructorInfo constructor = converterType.GetConstructors().OrderByDescending(candidate => candidate.GetParameters().Length).First();
        object?[] args = constructor.GetParameters()
            .Select(parameter => parameter.ParameterType.IsValueType ? Activator.CreateInstance(parameter.ParameterType) : null)
            .ToArray();
        return constructor.Invoke(args);
    }
    private Color ExpectedNativeColor(object current, object next, bool boost, float t, float oneBeatDuration, bool linearStrobeBrightness = true)
    {
        object nextEase = GetMemberValue(next, "easeType")!;
        float easedT = Interpolate(t, nextEase);
        Color color = Color.LerpUnclamped(EndpointColor(current, boost), EndpointColor(next, boost), easedT);
        int fromBeatFrequency = GetInt(current, "strobeBeatFrequency");
        int toBeatFrequency = GetInt(next, "strobeBeatFrequency");
        if (fromBeatFrequency <= 0 && toBeatFrequency <= 0)
        {
            return color;
        }

        float alpha = Mathf.LerpUnclamped(
            GetSingle(current, "strobeBrightness"),
            GetSingle(next, "strobeBrightness"),
            linearStrobeBrightness ? t : easedT);
        float phase = NativePhase(current, next, t, oneBeatDuration);
        if (GetBool(current, "strobeFade"))
        {
            float fade = InOutCubic(1f - Mathf.Abs((phase * 2f) - 1f));
            return Color.LerpUnclamped(color, WithAlpha(color, alpha), fade);
        }

        return phase > 0.5f ? WithAlpha(color, alpha) : color;
    }

    private static float NativePhase(object current, object next, float t, float oneBeatDuration)
    {
        float duration = GetSingle(next, "time") - GetSingle(current, "time");
        float fromFrequency = GetInt(current, "strobeBeatFrequency") / oneBeatDuration;
        float toFrequency = GetInt(next, "strobeBeatFrequency") / oneBeatDuration;
        float elapsed = t * duration;
        float elapsedHalf = duration > 0f
            ? elapsed * elapsed / (2f * duration)
            : 0f;
        return ((-fromFrequency * elapsedHalf) + (fromFrequency * elapsed) + (toFrequency * elapsedHalf)) % 1f;
    }

    private Color EndpointColor(object eventData, bool boost)
    {
        object colorType = GetMemberValue(eventData, "colorType")!;
        float brightness = GetSingle(eventData, "brightness");
        Color scheme = colorType.ToString() switch
        {
            "Color0" => boost ? SchemeColor0Boost : SchemeColor0,
            "Color1" => boost ? SchemeColor1Boost : SchemeColor1,
            "ColorW" or "ColorWhite" => Color.white,
            _ => Color.black,
        };
        return new Color(scheme.r, scheme.g, scheme.b, scheme.a * brightness);
    }

    private static bool OvershootsEndpoint(float value, float from, float to) =>
        value > Mathf.Max(from, to) + 0.0005f || value < Mathf.Min(from, to) - 0.0005f;

    private float Interpolate(float t, object easeType)
    {
        MethodInfo interpolate = RequireType("Interpolation").GetMethod("Interpolate", All)!;
        return (float)interpolate.Invoke(null, [t, easeType])!;
    }

    private static float InOutCubic(float t)
    {
        MethodInfo method = RequireType("Easing").GetMethod("InOutCubic", All)!;
        return (float)method.Invoke(null, [t])!;
    }

    private static Color WithAlpha(Color color, float alpha) => new(color.r, color.g, color.b, alpha);

    private static void AssertColor(Color actual, Color expected, string message)
    {
        Assert.That(actual.r, Is.EqualTo(expected.r).Within(0.0005f), message + " red");
        Assert.That(actual.g, Is.EqualTo(expected.g).Within(0.0005f), message + " green");
        Assert.That(actual.b, Is.EqualTo(expected.b).Within(0.0005f), message + " blue");
        Assert.That(actual.a, Is.EqualTo(expected.a).Within(0.0005f), message + " alpha");
    }

    private static object? GetMemberValue(object instance, string name)
    {
        Type type = instance.GetType();
        PropertyInfo? property = type.GetProperties(All)
            .Where(candidate => candidate.Name == name)
            .OrderByDescending(candidate => InheritanceDepth(candidate.DeclaringType))
            .FirstOrDefault();
        if (property != null)
        {
            return property.GetValue(instance);
        }

        FieldInfo? field = type.GetField(name, All);
        if (field != null)
        {
            return field.GetValue(instance);
        }

        throw new MissingMemberException(type.FullName, name);
    }

    private static int InheritanceDepth(Type? type)
    {
        int depth = 0;
        while (type != null)
        {
            depth++;
            type = type.BaseType;
        }

        return depth;
    }

    private static float GetSingle(object instance, string name) => Convert.ToSingle(GetMemberValue(instance, name));

    private static int GetInt(object instance, string name) => Convert.ToInt32(GetMemberValue(instance, name));

    private static bool GetBool(object instance, string name) => Convert.ToBoolean(GetMemberValue(instance, name));

    private void Sample(object tween, float t)
    {
        tween.GetType().GetMethod("Sample", All)!.Invoke(tween, [t]);
    }
    // Replace only scene services. The production handler, color patches, native strobe math, and FloatTween all execute.
    private void WithColorEffect(float bpm, Action<object, object> run)
    {
        Type managerType = RequireType("LightWithIdManager");
        Type tweenManagerType = RequireType("SongTimeTweeningManager");
        object effect = TestHostCompat.GetUninitializedObject(effectType);
        try
        {
            capturedColor = default;
            object lightManager = TestHostCompat.GetUninitializedObject(managerType);
            FieldInfo? lights = managerType.GetField("_lights", All);
            if (lights != null)
            {
                lights.SetValue(lightManager, Array.CreateInstance(lights.FieldType.GetElementType()!, 0));
            }

            effectType.GetField("_lightManager", All)!.SetValue(effect, lightManager);
            effectType.GetField("_tweeningManager", All)!.SetValue(effect, TestHostCompat.GetUninitializedObject(tweenManagerType));
            FieldInfo? colorManagerField = effectType.GetField("_colorManager", All);
            if (colorManagerField != null)
            {
                colorManagerField.SetValue(effect, CreateColorManager());
            }

            Type bpmType = effectType.GetField("_bpmController", All)!.FieldType;
            BpmProxy.OneBeatDuration = 60f / bpm;
            effectType.GetField("_bpmController", All)!.SetValue(effect, TestHostCompat.CreateProxy(bpmType, typeof(BpmProxy)));
            MethodInfo setColor = effectType.GetMethod("SetColor", All)!;
            Type tweenType = RequireType("Tweening.FloatTween");
            object tween = tweenType.GetConstructors().Single(constructor => constructor.GetParameters().Length == 6)
                .Invoke([0f, 1f, setColor.CreateDelegate(typeof(Action<float>), effect), 1f, Enum.Parse(tweenEaseType, "Linear"), 0f]);
            effectType.GetField("_floatTween", All)!.SetValue(effect, tween);
            run(effect, tween);
        }
        finally
        {
            try
            {
                effectType.GetMethod("Cleanup", All)!.Invoke(effect, null);
            }
            finally
            {
                capturedColor = default;
            }
        }
    }

    private static object CreateColorManager()
    {
        Type schemeType = RequireType("ColorScheme");
        ConstructorInfo constructor = schemeType.GetConstructors()
            .Where(candidate => candidate.GetParameters().Any(parameter => parameter.Name == "colorSchemeId")
                && candidate.GetParameters().Any(parameter => parameter.Name == "environmentColor0Boost"))
            .OrderByDescending(candidate => candidate.GetParameters().Length)
            .First();
        object?[] args = constructor.GetParameters().Select(parameter => parameter.Name switch
        {
            "colorSchemeId" => "v4-color-easings-fixture",
            "colorSchemeNameLocalizationKey" => string.Empty,
            "useNonLocalizedName" => true,
            "nonLocalizedName" => "v4-color-easings-fixture",
            "isEditable" => false,
            "overrideNotes" => true,
            "saberAColor" => SchemeColor0,
            "saberBColor" => SchemeColor1,
            "overrideLights" => true,
            "environmentColor0" => SchemeColor0,
            "environmentColor1" => SchemeColor1,
            "environmentColorW" => Color.white,
            "supportsEnvironmentColorBoost" => true,
            "environmentColor0Boost" => SchemeColor0Boost,
            "environmentColor1Boost" => SchemeColor1Boost,
            "environmentColorWBoost" => Color.white,
            "obstaclesColor" => Color.white,
            _ => parameter.ParameterType.IsValueType ? Activator.CreateInstance(parameter.ParameterType) : null,
        }).ToArray();
        object scheme = constructor.Invoke(args);
        object colorManager = Activator.CreateInstance(RequireType("ColorManager"))!;
        MethodInfo? setColorScheme = colorManager.GetType().GetMethod("SetColorScheme", All);
        if (setColorScheme != null)
        {
            setColorScheme.Invoke(colorManager, [scheme]);
        }
        else
        {
            colorManager.GetType().GetField("_colorScheme", All)!.SetValue(colorManager, scheme);
        }

        return colorManager;
    }

    private static Color capturedColor;

    private static bool CaptureColor(Color __1)
    {
        capturedColor = __1;
        return false;
    }

    private static bool SkipResume() => false;

    private static Type? FindType(string name) => AccessTools.TypeByName(name);

    private static Type RequireType(string name) => FindType(name)
        ?? throw new TypeLoadException("Required game type not loaded: " + name);
    public class BpmProxy : DispatchProxy
    {
        public static float OneBeatDuration { get; set; } = 1f;

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            return targetMethod?.Name switch
            {
                "get_oneBeatDuration" => OneBeatDuration,
                "get_currentBpm" => 60f / OneBeatDuration,
                "ConvertBeatToTime" => Convert.ToSingle(args![0]) * OneBeatDuration,
                _ => targetMethod?.ReturnType is { IsValueType: true } returnType
                    ? Activator.CreateInstance(returnType)
                    : null,
            };
        }
    }

    public class EnvironmentLightGroupsProxy : DispatchProxy
    {
        private static readonly object LightGroup = TestHostCompat.CreateProxy(RequireType("ILightGroup"), typeof(LightGroupProxy));

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod?.Name == "GetDataForGroup")
            {
                return LightGroup;
            }

            if (targetMethod?.Name == "get_lightGroups")
            {
                Type lightGroupType = RequireType("ILightGroup");
                Array lightGroups = Array.CreateInstance(lightGroupType, 1);
                lightGroups.SetValue(LightGroup, 0);
                return lightGroups;
            }

            return targetMethod?.ReturnType is { IsValueType: true } returnType
                ? Activator.CreateInstance(returnType)
                : null;
        }
    }

    public class LightGroupProxy : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            return targetMethod?.Name switch
            {
                "get_groupId" => 0,
                // The fixture's step-1/offset-0 filter spans the group, so one element yields one event chain.
                "get_numberOfElements" => 1,
                "get_groupName" => "fixture-group",
                _ => targetMethod?.ReturnType is { IsValueType: true } returnType
                    ? Activator.CreateInstance(returnType)
                    : null,
            };
        }
    }
}
