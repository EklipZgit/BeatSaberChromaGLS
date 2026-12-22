using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using CustomJSONData.CustomBeatmap;
using HarmonyLib;
using NUnit.Framework;
using UnityEngine;

namespace ChromaGLS.Tests;

// Drive the real BeatmapCallbacksController.ManualUpdate boundary and the real native effects while
// replacing only Unity scene/native services that cannot execute in the standalone Mono host.
[TestFixture]
[NonParallelizable]
internal sealed class GlsTweenSameFrameSyncTests
{
    private const string HarmonyId = "com.eklipz.ChromaGLS";
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

    private Harmony harmony = null!;
    private Harmony services = null!;
    private MethodInfo setEnabled = null!;
    private Type pluginType = null!;
    private Type beatmapDataType = null!;
    private Type callbacksControllerType = null!;
    private Type translationEffectType = null!;
    private Type colorEffectType = null!;
    private Type translationEventType = null!;
    private ConstructorInfo colorEventConstructor = null!;
    private Type colorEventEaseType = null!;
    private Type tweenEaseType = null!;
    private Type tweeningManagerType = null!;
    private Type songTimeTweeningManagerType = null!;
    private Type timeTweeningManagerType = null!;
    private MethodInfo manualUpdate = null!;
    private MethodInfo resumeTween = null!;

    [OneTimeSetUp]
    public void SetUp()
    {
        if (Type.GetType("Mono.Runtime") == null)
        {
            Assert.Ignore("Harmony detour verification requires Unity's Mono runtime.");
        }

        harmony = new Harmony(HarmonyId);
        Assembly plugin = Assembly.Load("ChromaGLS");
        foreach (AssemblyName reference in plugin.GetReferencedAssemblies().Where(reference => reference.Name is "Main" or "BeatmapCore" or "DataModels" or "Tweening"))
        {
            Assembly.Load(reference);
        }

        pluginType = plugin.GetType("ChromaGLS.Plugin", true)!;
        object instance = TestHostCompat.GetUninitializedObject(pluginType);
        pluginType.GetField("_harmonyInstance", All)!.SetValue(instance, harmony);
        pluginType.GetField("_patchesApplied", All)!.SetValue(instance, false);
        pluginType.GetField("_instance", All)!.SetValue(null, instance);
        setEnabled = pluginType.GetMethod("SetEnabled", All)!;
        setEnabled.Invoke(null, [true]);

        beatmapDataType = FindType("BeatmapData")!;
        callbacksControllerType = FindType("BeatmapCallbacksController")!;
        translationEffectType = FindType("LightTranslationGroupEffect")!;
        colorEffectType = FindType("LightColorGroupEffect")!;
        translationEventType = FindType("LightTranslationBeatmapEventData")!;
        tweeningManagerType = AccessTools.TypeByName("Tweening.TweeningManager");
        songTimeTweeningManagerType = AccessTools.TypeByName("Tweening.SongTimeTweeningManager") ?? AccessTools.TypeByName("SongTimeTweeningManager");
        timeTweeningManagerType = AccessTools.TypeByName("Tweening.TimeTweeningManager") ?? AccessTools.TypeByName("TimeTweeningManager");
        manualUpdate = callbacksControllerType.GetMethod("ManualUpdate", All)!;
        resumeTween = tweeningManagerType.GetMethod("ResumeTween", All)!;
        Type floatTweenType = AccessTools.TypeByName("Tweening.FloatTween");
        tweenEaseType = floatTweenType.GetConstructors().Single(ctor => ctor.GetParameters().Length == 6).GetParameters()[4].ParameterType;

        Type colorEventType = typeof(CustomData).Assembly.GetType("CustomJSONData.CustomBeatmap.CustomLightColorBeatmapEventData", true)!;
        colorEventConstructor = colorEventType.GetConstructors().Single();
        colorEventEaseType = colorEventConstructor.GetParameters()
            .Single(parameter => parameter.Name is "easeType" or "transitionType").ParameterType;

        services = new Harmony("ChromaGLS.Tests.TweenSameFrameServices");
        Type customBeatmapDataPatchType = typeof(CustomData).Assembly.GetType("CustomJSONData.CustomBeatmap.CustomBeatmapData", true)!;
        services.CreateClassProcessor(customBeatmapDataPatchType).Patch();
        Type customSortedListType = typeof(CustomData).Assembly.GetType("CustomJSONData.CustomBeatmap.CustomBeatmapDataSortedListForTypeAndIds", true)!;
        services.CreateClassProcessor(customSortedListType).Patch();
        MethodInfo addTweenToDataStructures = tweeningManagerType.GetMethod("AddTweenToDataStructures", All)!;
        services.Patch(addTweenToDataStructures, prefix: new HarmonyMethod(typeof(GlsTweenSameFrameSyncTests), nameof(SkipAddTweenToDataStructures)));
        services.Patch(translationEffectType.GetMethod("SetTranslation", All), prefix: new HarmonyMethod(typeof(GlsTweenSameFrameSyncTests), nameof(CaptureTranslation)));
        services.Patch(colorEffectType.GetMethod("GetColor", All), prefix: new HarmonyMethod(typeof(GlsTweenSameFrameSyncTests), nameof(GetOemColor)));
        Type lightManagerType = AccessTools.TypeByName("LightWithIdManager");
        services.Patch(lightManagerType.GetMethod("SetColorForId", All), prefix: new HarmonyMethod(typeof(GlsTweenSameFrameSyncTests), nameof(CaptureColor)));
        Type colorManagerType = AccessTools.TypeByName("ColorManager");
        MethodInfo colorForType = colorManagerType.GetMethods(All).Single(method =>
            method.Name == "ColorForType" && method.GetParameters().Length == 2);
        services.Patch(colorForType, prefix: new HarmonyMethod(typeof(GlsTweenSameFrameSyncTests), nameof(GetColorManagerColor)));
    }

    [OneTimeTearDown]
    public void TearDown()
    {
        services?.UnpatchSelf();
        setEnabled?.Invoke(null, [false]);
        harmony?.UnpatchSelf();
        pluginType?.GetField("_instance", All)!.SetValue(null, null);
    }

    [SetUp]
    public void ResetCaptures()
    {
        capturedTranslation = Vector3.zero;
        capturedColor = default;
    }

    [Test]
    public void SameBeatTranslationAxes_EasedAxisAppliesDuringSameManualUpdate()
    {
        object x = CreateTranslationEvent(4f, "X", 0f);
        object y = CreateTranslationEvent(4f, "Y", 0.5f);
        object z = CreateTranslationEvent(4f, "Z", -11.8f);
        object zNext = CreateTranslationEvent(6.5f, "Z", -3.4f, "OutQuad");
        LinkNext(z, zNext);
        TranslationContext context = CreateTranslationFixture(x, y, z, zNext);

        InvokeManualUpdate(context.Controller, 4f);

        AssertVector3(capturedTranslation, 0f, 5f, -118f, "The eased Z axis must sample its starting value in the same ManualUpdate.");
    }

    [Test]
    public void SameBeatTranslationAxes_MidFrameLandingUsesEasedProgressDuringSameManualUpdate()
    {
        object z = CreateTranslationEvent(4f, "Z", -11.8f);
        object zNext = CreateTranslationEvent(6.5f, "Z", -3.4f, "OutQuad");
        LinkNext(z, zNext);
        TranslationContext context = CreateTranslationFixture(z, zNext);

        InvokeManualUpdate(context.Controller, 4.25f);

        Assert.That(capturedTranslation.z, Is.GreaterThan(-118f).And.LessThan(-34f),
            "A mid-frame ManualUpdate must evaluate the eased Z progress rather than leaving the constructor zero in place.");
        Assert.That(capturedTranslation.z, Is.Not.EqualTo(0f).Within(0.001f));
    }

    [Test]
    public void SameBeatTranslationAxes_StaleProgressFromPriorInstantEventDoesNotLeak()
    {
        object priorX = CreateTranslationEvent(1f, "X", 0f);
        object x = CreateTranslationEvent(4f, "X", 1f);
        object xNext = CreateTranslationEvent(8f, "X", 9f, "Linear");
        object y = CreateTranslationEvent(4f, "Y", 0.5f);
        LinkNext(x, xNext);
        TranslationContext context = CreateTranslationFixture(priorX, x, y, xNext);

        InvokeManualUpdate(context.Controller, 1f);
        InvokeManualUpdate(context.Controller, 4f);

        Assert.That(capturedTranslation.x, Is.EqualTo(10f).Within(0.001f),
            "The newly resumed X tween must overwrite stale progress before another axis samples the combined translation.");
        Assert.That(capturedTranslation.y, Is.EqualTo(5f).Within(0.001f));
    }

    [Test]
    public void EasedColorEvent_AppliesChromaColorDuringSameManualUpdate()
    {
        object current = CreateColorEvent(
            4f,
            new CustomData { ["color"] = new List<object> { 1f, 0f, 0f } });
        object next = CreateColorEvent(
            5f,
            new CustomData { ["color"] = new List<object> { 0f, 0f, 1f } });
        LinkNext(current, next);
        ColorContext context = CreateColorFixture(current, next);

        InvokeManualUpdate(context.Controller, 4f);

        Assert.That(capturedColor.r, Is.EqualTo(1f).Within(0.001f), "The custom starting color must render in the same ManualUpdate.");
        Assert.That(capturedColor.g, Is.EqualTo(0f).Within(0.001f));
        Assert.That(capturedColor.b, Is.EqualTo(0f).Within(0.001f));
    }

    [Test]
    public void KilledTweenDuringSameManualUpdate_IsNotOverwrittenByFlush()
    {
        object eased = CreateTranslationEvent(4f, "Z", -11.8f);
        object easedNext = CreateTranslationEvent(6.5f, "Z", -3.4f, "OutQuad");
        object instant = CreateTranslationEvent(4.1f, "Z", 2f);
        TranslationContext context = CreateTranslationFixture(eased, instant, easedNext);
        LinkNext(eased, easedNext);
        LinkNext(instant, null);

        InvokeManualUpdate(context.Controller, 4.2f);

        Assert.That(capturedTranslation.z, Is.EqualTo(20f).Within(0.001f),
            "The instant event kills the earlier tween in the same update, so the flush must not resurrect it.");
    }

    [Test]
    public void TimeTweeningManagerTween_IsNotFlushedWithSongTime()
    {
        object trigger = CreateTranslationEvent(4f, "X", 0f);
        object beatmapData = CreateBeatmapData([trigger]);
        object controller = CreateCallbacksController(beatmapData);
        object timeManager = TestHostCompat.GetUninitializedObject(timeTweeningManagerType);
        int updates = 0;
        object tween = CreateFloatTween(_ => updates++);
        AddTranslationCallback(controller, _ => ResumeTween(timeManager, tween));

        InvokeManualUpdate(controller, 4f);

        Assert.That(updates, Is.EqualTo(0), "Only SongTimeTweeningManager tweens belong to the song-time same-frame flush.");
    }

    [Test]
    public void ExceptionDuringManualUpdate_CleansUpSyncState()
    {
        object z = CreateTranslationEvent(4f, "Z", -11.8f);
        object zNext = CreateTranslationEvent(6.5f, "Z", -3.4f, "OutQuad");
        LinkNext(z, zNext);
        object trigger = CreateTranslationEvent(1f, "X", 0f);
        TranslationContext context = CreateTranslationFixture(trigger, z, zNext);
        object songTimeManager = TestHostCompat.GetUninitializedObject(songTimeTweeningManagerType);
        int abortedUpdates = 0;
        object abortedTween = CreateFloatTween(_ => abortedUpdates++);
        bool probeActive = true;
        AddTranslationCallback(context.Controller, _ =>
        {
            if (!probeActive)
            {
                return;
            }

            probeActive = false;
            ResumeTween(songTimeManager, abortedTween);
            throw new InvalidOperationException("Abort ManualUpdate after recording a tween.");
        });

        try
        {
            InvokeManualUpdate(context.Controller, 1f);
            Assert.Fail("The test callback should abort the first ManualUpdate.");
        }
        catch (TargetInvocationException error) when (error.InnerException is InvalidOperationException)
        {
        }

        Assert.That(abortedUpdates, Is.EqualTo(0), "An aborted ManualUpdate must discard rather than flush its pending tween.");
        InvokeManualUpdate(context.Controller, 4f);
        AssertVector3(capturedTranslation, 0f, 0f, -118f, "The next successful ManualUpdate must flush normally after the exception cleanup.");
    }

    private static Vector3 capturedTranslation;
    private static Color capturedColor;

    private static bool SkipAddTweenToDataStructures() => false;

    private static bool CaptureTranslation(object __instance)
    {
        Type type = __instance.GetType();
        object xTween = type.GetField("_xTranslationTween", All)!.GetValue(__instance)!;
        object yTween = type.GetField("_yTranslationTween", All)!.GetValue(__instance)!;
        object zTween = type.GetField("_zTranslationTween", All)!.GetValue(__instance)!;
        capturedTranslation = new Vector3(GetTweenValue(xTween), GetTweenValue(yTween), GetTweenValue(zTween));
        return false;
    }

    private static float GetTweenValue(object tween)
    {
        object progress = tween.GetType().GetProperty("progress", All)!.GetValue(tween)!;
        return (float)tween.GetType().GetMethod("GetValue", All)!.Invoke(tween, [progress])!;
    }

    private static bool GetOemColor(float brightness, ref Color __result)
    {
        __result = new Color(brightness, brightness, brightness, brightness);
        return false;
    }

    private static bool CaptureColor(Color __1)
    {
        capturedColor = __1;
        return false;
    }

    private static bool GetColorManagerColor(ref Color __result)
    {
        __result = Color.white;
        return false;
    }

    private void InvokeManualUpdate(object controller, float time)
    {
        manualUpdate.Invoke(controller, [time]);
    }

    private void ResumeTween(object manager, object tween)
    {
        object?[] args = resumeTween.GetParameters().Length == 2
            ? [tween, manager]
            : [tween, manager, false];
        resumeTween.Invoke(manager, args);
    }

    private object CreateBeatmapData(object[] events, bool useCustomBeatmapData = false)
    {
        object beatmapData = useCustomBeatmapData
            ? CreateCustomBeatmapData()
            : Activator.CreateInstance(beatmapDataType, [4])!;
        MethodInfo insert = beatmapDataType.GetMethod("InsertBeatmapEventDataInOrder", All)!;
        foreach (object beatmapEvent in events)
        {
            insert.Invoke(beatmapData, [beatmapEvent]);
        }

        return beatmapData;
    }

    private static object CreateCustomBeatmapData()
    {
        Type customBeatmapDataType = typeof(CustomData).Assembly.GetType("CustomJSONData.CustomBeatmap.CustomBeatmapData", true)!;
        ConstructorInfo constructor = customBeatmapDataType.GetConstructors().Single();
        object?[] args = constructor.GetParameters().Select(parameter => parameter.Name switch
        {
            "numberOfLines" => (object?)4,
            "version2_6_0AndEarlier" => false,
            "customData" => new CustomData(),
            "beatmapCustomData" => new CustomData(),
            "levelCustomData" => new CustomData(),
            "version" => new Version(3, 0, 0),
            _ => parameter.ParameterType.IsValueType ? Activator.CreateInstance(parameter.ParameterType) : null,
        }).ToArray();
        return constructor.Invoke(args);
    }

    private object CreateCallbacksController(object beatmapData)
    {
        Type initDataType = callbacksControllerType.GetNestedType("InitData", All)!;
        object initData = initDataType.GetConstructors().Single().Invoke([beatmapData, 0f, false]);
        return callbacksControllerType.GetConstructors().Single().Invoke([initData]);
    }

    private TranslationContext CreateTranslationFixture(params object[] events)
    {
        object beatmapData = CreateBeatmapData(events);
        object controller = CreateCallbacksController(beatmapData);
        object tweeningManager = TestHostCompat.GetUninitializedObject(songTimeTweeningManagerType);
        Type initDataType = translationEffectType.GetNestedType("InitData", All)!;
        Vector2 limits = new(-10f, 10f);
        object initData = initDataType.GetConstructors().Single().Invoke(
        [
            1,
            0,
            false,
            false,
            false,
            null,
            null,
            null,
            limits,
            limits,
            limits,
            limits,
            limits,
            limits,
        ]);
        object effect = translationEffectType.GetConstructors().Single().Invoke([initData, tweeningManager, controller]);
        capturedTranslation = Vector3.zero;
        return new TranslationContext(controller, effect);
    }

    private ColorContext CreateColorFixture(params object[] events)
    {
        object beatmapData = CreateBeatmapData(events, useCustomBeatmapData: true);
        object controller = CreateCallbacksController(beatmapData);
        object tweeningManager = TestHostCompat.GetUninitializedObject(songTimeTweeningManagerType);
        Type lightManagerType = AccessTools.TypeByName("LightWithIdManager");
        object lightManager = TestHostCompat.GetUninitializedObject(lightManagerType);
        FieldInfo? lights = lightManagerType.GetField("_lights", All);
        if (lights != null)
        {
            lights.SetValue(lightManager, Array.CreateInstance(lights.FieldType.GetElementType()!, 0));
        }

        object colorManager = Activator.CreateInstance(AccessTools.TypeByName("ColorManager"))!;
        Type initDataType = colorEffectType.GetNestedType("InitData", All)!;
        object initData = initDataType.GetConstructors().Single().Invoke([1, 0, 0]);
        Type bpmType = colorEffectType.GetField("_bpmController", All)!.FieldType;
        object bpmController = TestHostCompat.CreateProxy(bpmType, typeof(BpmProxy));
        object effect = colorEffectType.GetConstructors().Single().Invoke([initData, lightManager, tweeningManager, colorManager, controller, bpmController]);
        capturedColor = new Color(0f, 0f, 0f, 0f);
        return new ColorContext(controller, effect);
    }

    private object CreateTranslationEvent(float time, string axis, float translation, string nextEase = "None")
    {
        ConstructorInfo constructor = translationEventType.GetConstructors().Single(ctor => !ctor.IsStatic);
        object?[] args = constructor.GetParameters().Select(parameter => parameter.Name switch
        {
            "time" => (object?)time,
            "groupId" => 1,
            "elementId" => 0,
            "usePreviousEventValue" => false,
            "easeType" => Enum.Parse(parameter.ParameterType, nextEase),
            "axis" => Enum.Parse(parameter.ParameterType, axis),
            "translation" => translation,
            "distribution" => 0f,
            _ => parameter.ParameterType.IsValueType ? Activator.CreateInstance(parameter.ParameterType) : null,
        }).ToArray();
        return constructor.Invoke(args);
    }

    private object CreateColorEvent(float time, CustomData customData)
    {
        object?[] args = colorEventConstructor.GetParameters().Select(parameter => parameter.Name switch
        {
            "time" => (object?)time,
            "groupId" => 1,
            "elementId" => 0,
            "usePreviousValue" => false,
            "brightness" => 1f,
            "easeType" => Enum.Parse(colorEventEaseType, "Linear"),
            "transitionType" => Enum.Parse(colorEventEaseType, "Interpolate"),
            "strobeBeatFrequency" => 0,
            "strobeBrightness" => 1f,
            "strobeFade" => false,
            "customData" => customData,
            _ => parameter.ParameterType.IsValueType ? Activator.CreateInstance(parameter.ParameterType) : null,
        }).ToArray();
        return colorEventConstructor.Invoke(args);
    }

    private void LinkNext(object current, object? next)
    {
        FindType("BeatmapEventData")!.GetField("<nextSameTypeEventData>k__BackingField", All)!.SetValue(current, next);
    }

    private object CreateFloatTween(Action<float> update)
    {
        Type floatTweenType = AccessTools.TypeByName("Tweening.FloatTween");
        return floatTweenType.GetConstructors().Single(ctor => ctor.GetParameters().Length == 6)
            .Invoke([0f, 1f, update, 1f, Enum.Parse(tweenEaseType, "Linear"), 0f]);
    }

    private void AddTranslationCallback(object controller, Action<object> callback)
    {
        Type callbackType = FindType("BeatmapDataCallback`1")!.MakeGenericType(translationEventType);
        ParameterExpression parameter = Expression.Parameter(translationEventType, "eventData");
        object beatmapCallback = Expression.Lambda(
                callbackType,
                Expression.Call(
                    Expression.Constant(callback),
                    typeof(Action<object>).GetMethod(nameof(Action<object>.Invoke))!,
                    Expression.Convert(parameter, typeof(object))),
                parameter)
            .Compile();
        MethodInfo addCallback = callbacksControllerType.GetMethods(All).Single(method =>
        {
            ParameterInfo[] parameters = method.GetParameters();
            return method.Name == "AddBeatmapCallback"
                && method.IsGenericMethodDefinition
                && parameters.Length == 2
                && parameters[0].ParameterType == typeof(float)
                && parameters[1].ParameterType.IsGenericType;
        });
        addCallback.MakeGenericMethod(translationEventType).Invoke(controller, [0f, beatmapCallback]);
    }

    private static void AssertVector3(Vector3 actual, float x, float y, float z, string message)
    {
        Assert.That(actual.x, Is.EqualTo(x).Within(0.001f), message + " (x)");
        Assert.That(actual.y, Is.EqualTo(y).Within(0.001f), message + " (y)");
        Assert.That(actual.z, Is.EqualTo(z).Within(0.001f), message + " (z)");
    }

    private static Type? FindType(string name) =>
        AppDomain.CurrentDomain.GetAssemblies().Select(assembly => assembly.GetType(name)).FirstOrDefault(type => type != null);

    private sealed class TranslationContext
    {
        internal TranslationContext(object controller, object effect)
        {
            Controller = controller;
            Effect = effect;
        }

        internal object Controller { get; }

        internal object Effect { get; }
    }

    private sealed class ColorContext
    {
        internal ColorContext(object controller, object effect)
        {
            Controller = controller;
            Effect = effect;
        }

        internal object Controller { get; }

        internal object Effect { get; }
    }

    public class BpmProxy : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            return targetMethod?.Name switch
            {
                "get_oneBeatDuration" => 1f,
                "get_currentBpm" => 60f,
                _ => targetMethod?.ReturnType is { IsValueType: true } returnType
                    ? Activator.CreateInstance(returnType)
                    : null,
            };
        }
    }
}
