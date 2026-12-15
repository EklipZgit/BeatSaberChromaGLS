using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using CustomJSONData.CustomBeatmap;
using HarmonyLib;
using Newtonsoft.Json;
using NUnit.Framework;

namespace ChromaGLS.Tests;

// Exercise the installed CustomJSONData assembly's real reader/converter/unpack patches instead of
// reimplementing its version-specific constructor substitutions.
[TestFixture]
[NonParallelizable]
internal sealed class CustomJsonDataCompatibilityTests
{
    private const string HarmonyId = "com.eklipz.ChromaGLS";
    private const string CjdHarmonyId = "ChromaGLS.Tests.CjdCompat";
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

    private Harmony harmony = null!;
    private Harmony? cjdHarmony;
    private MethodInfo setEnabled = null!;
    private Type pluginType = null!;
    private Assembly plugin = null!;

    [SetUp]
    public void SetUp()
    {
        if (Type.GetType("Mono.Runtime") == null)
            Assert.Ignore("Harmony detour verification requires Unity's Mono runtime.");

        harmony = new Harmony(HarmonyId);
        plugin = Assembly.Load("ChromaGLS");
        pluginType = plugin.GetType("ChromaGLS.Plugin", true)!;
        object instance = TestHostCompat.GetUninitializedObject(pluginType);
        pluginType.GetField("_harmonyInstance", All)!.SetValue(instance, harmony);
        pluginType.GetField("_patchesApplied", All)!.SetValue(instance, false);
        pluginType.GetField("_instance", All)!.SetValue(null, instance);
        setEnabled = pluginType.GetMethod("SetEnabled", All)!;
        Invoke(setEnabled, null, [true]);
    }

    [TearDown]
    public void TearDown()
    {
        cjdHarmony?.UnpatchSelf();
        cjdHarmony = null;
        if (setEnabled != null)
            Invoke(setEnabled, null, [false]);
        harmony?.UnpatchSelf();
        pluginType?.GetField("_instance", All)!.SetValue(null, null);
    }

    // V4/OST 8 conversion can produce a plain native box with no GLS metadata entry at all.
    // Unpacking that box must remain the unmodified native path.
    [Test]
    public void UnpackPlainNativeBoxSucceedsWithPatchedConverter()
    {
        cjdHarmony = new Harmony(CjdHarmonyId);
        try
        {
            InstallCustomJsonDataPatches(cjdHarmony);
            object box = CreatePlainNativeBox();

            object[] events = UnpackBox(box, elementId: 0);

            Assert.That(events.Length, Is.EqualTo(1));
            Assert.That(events[0], Is.InstanceOf(FindType("LightColorBeatmapEventData")!));
        }
        finally
        {
            cjdHarmony.UnpatchSelf();
            cjdHarmony = null;
        }
    }

    // The full pipeline must work both with CustomJSONData 2.7.1's versioned event constructor
    // and with older versions whose custom event constructor has no Version parameter.
    [Test]
    public void V3DeserializeConvertUnpackWorksWithLoadedCustomJsonData()
    {
        cjdHarmony = new Harmony(CjdHarmonyId);
        try
        {
            InstallCustomJsonDataPatches(cjdHarmony);
            const string json = "[{\"b\":0,\"g\":1,\"e\":["
                + "{\"f\":{\"f\":1,\"p\":0,\"t\":0},\"d\":1,\"t\":1,\"e\":["
                + "{\"b\":0,\"i\":0,\"c\":0,\"s\":1,\"customData\":{\"color\":[1,0,0,1],\"easing\":7}},"
                + "{\"b\":1,\"i\":0,\"c\":0,\"s\":1,\"customData\":{\"easing\":7}},"
                + "{\"b\":2,\"i\":1,\"c\":1,\"s\":1,\"customData\":{\"color\":[0,1,0,1],\"easing\":7}},"
                + "{\"b\":3,\"i\":2,\"c\":1,\"s\":1,\"customData\":{\"easing\":4}},"
                + "{\"b\":4,\"i\":1,\"c\":0,\"s\":1,\"customData\":{\"color\":[0,0,1,1]}}]},"
                + "{\"f\":{\"f\":1,\"p\":0,\"t\":0},\"d\":1,\"t\":1,\"customData\":{\"colorDistributions\":[\"h,60,L,l\"]},\"e\":["
                + "{\"b\":0,\"i\":1,\"c\":0,\"s\":1,\"customData\":{\"color\":[1,0,0,1],\"easing\":7}}]}]}]";
            object[] saveBoxes = DeserializeLightColorBoxes(json);
            Assert.That(saveBoxes.Length, Is.EqualTo(2));

            object[] box0Events = ConvertAndUnpack(saveBoxes[0], elementId: 0);
            object[] box1Events = ConvertAndUnpack(saveBoxes[1], elementId: 0);
            Assert.That(box0Events.Length, Is.EqualTo(5));
            Assert.That(box1Events.Length, Is.EqualTo(1));

            Assert.That(box0Events[0], Is.InstanceOf<ICustomData>());
            CustomData instantData = ((ICustomData)box0Events[0]).customData;
            Assert.That(instantData.ContainsKey("color"), Is.True);
            Assert.That(instantData.ContainsKey("easing"), Is.False, "Instant nodes own no interval easing.");
            if (box0Events[1] is ICustomData instantOnlyEasing)
                Assert.That(instantOnlyEasing.customData.ContainsKey("easing"), Is.False);

            Assert.That(box0Events[2], Is.InstanceOf<CustomLightColorBeatmapEventData>());
            CustomData interpolateData = ((ICustomData)box0Events[2]).customData;
            AssertColor(interpolateData, 0f, 1f, 0f, 1f);
            Assert.That(interpolateData.Get<object>("easing"), Is.EqualTo(7L));
            AssertModernEase(box0Events[2], "InCubic");
            AssertVersion(box0Events[2], new Version(3, 0, 0));

            Invoke(
                FindType("LightColorBeatmapEventData")!.GetMethod("CopyColorDataFrom", All)!,
                box0Events[3],
                [box0Events[2]]);
            Assert.That(box0Events[3], Is.InstanceOf<ICustomData>());
            CustomData extendData = ((ICustomData)box0Events[3]).customData;
            Assert.That(extendData.Get<object>("easing"), Is.EqualTo(4L));
            AssertColor(extendData, 0f, 1f, 0f, 1f);

            Assert.That(box0Events[4], Is.InstanceOf<CustomLightColorBeatmapEventData>());
            CustomData colorOnlyData = ((ICustomData)box0Events[4]).customData;
            AssertColor(colorOnlyData, 0f, 0f, 1f, 1f);
            AssertVersion(box0Events[4], new Version(3, 0, 0));

            object?[] distributionArgs = [box1Events[0], null];
            MethodInfo distributionLookup = plugin
                .GetType("ChromaGLS.HarmonyPatches.GlsConverterPatches", true)!
                .GetMethod("TryGetColorDistributionContext", All)!;
            Assert.That(Invoke(distributionLookup, null, distributionArgs), Is.True);
            Assert.That(distributionArgs[1], Is.Not.Null);
            Assert.That(box1Events[0], Is.InstanceOf<ICustomData>());
            CustomData distributedData = ((ICustomData)box1Events[0]).customData;
            AssertColor(distributedData, 1f, 0f, 0f, 1f);
            Assert.That(distributedData.Get<object>("easing"), Is.EqualTo(7L));
            AssertModernEase(box1Events[0], "InCubic");

            foreach (object original in box0Events.Concat(box1Events))
            {
                object copy = Invoke(original.GetType().GetMethod("GetCopy", All)!, original, null)!;
                Assert.That(copy, Is.Not.Null);
                AssertCopyPreservesCustomData(original, copy);
            }
        }
        finally
        {
            cjdHarmony.UnpatchSelf();
            cjdHarmony = null;
        }
    }

    private void InstallCustomJsonDataPatches(Harmony cjdHarmony)
    {
        Assembly cjd = typeof(CustomData).Assembly;
        Type? unpackPatch = cjd.GetType("CustomJSONData.HarmonyPatches.EventDataBoxUnpackCustomify", false);
        if (unpackPatch == null)
            return;

        cjdHarmony.CreateClassProcessor(unpackPatch).Patch();
        Type? baseDataPatch = cjd.GetType("CustomJSONData.HarmonyPatches.BaseData1_34_2AndEarlierCustomify", false);
        if (baseDataPatch != null)
        {
            cjdHarmony.CreateClassProcessor(baseDataPatch).Patch();
            return;
        }

        MethodInfo? transpiler = cjd
            .GetType("CustomJSONData.HarmonyPatches.ConvertersCustomify", false)
            ?.GetMethod("LightColorBaseDataConvertV3", All);
        Type? loader = FindType("BeatmapDataLoaderVersion3.BeatmapDataLoader") ?? FindType("BeatmapDataLoader");
        Type? converter = loader?.GetNestedTypes(All).FirstOrDefault(type =>
            type.Name is "LightColoBaseDataConvertor" or "LightColorBaseDataConvertor");
        MethodInfo? convert = converter?.GetMethods(All | BindingFlags.DeclaredOnly)
            .FirstOrDefault(method => method.Name == "Convert" && method.GetParameters().Length == 1);
        if (transpiler != null && convert != null)
            cjdHarmony.Patch(convert, transpiler: new HarmonyMethod(transpiler));
    }

    private static object[] DeserializeLightColorBoxes(string json)
    {
        Assembly cjd = typeof(CustomData).Assembly;
        Type saveDataType = cjd.GetType("CustomJSONData.CustomBeatmap.Version3CustomBeatmapSaveData", false)
            ?? cjd.GetType("CustomJSONData.CustomBeatmap.CustomBeatmapSaveData", true)!;
        MethodInfo deserialize = saveDataType.GetMethod("DeserializeLightColorEventBoxGroupArray", All)!;
        IList groups = (IList)Activator.CreateInstance(deserialize.GetParameters()[1].ParameterType)!;
        using JsonTextReader reader = new(new StringReader(json));
        Invoke(deserialize, null, [reader, groups]);
        Assert.That(groups.Count, Is.EqualTo(1));
        object group = groups[0]!;
        return ((IEnumerable)group.GetType().GetProperty("eventBoxes", All)!.GetValue(group)!).Cast<object>().ToArray();
    }

    private object[] ConvertAndUnpack(object saveBox, int elementId)
    {
        Type loader = FindType("BeatmapDataLoaderVersion3.BeatmapDataLoader") ?? FindType("BeatmapDataLoader")!;
        Type nativeConverter = loader.GetNestedTypes(All).Single(type =>
            type.Name.StartsWith("LightColorEventBoxConvert", StringComparison.Ordinal));
        MethodInfo convert = nativeConverter.GetMethods(All | BindingFlags.DeclaredOnly).Single(method =>
            method.Name == "Convert"
            && method.GetParameters().Length == 2
            && method.GetParameters()[0].ParameterType.IsInstanceOfType(saveBox));
        Type lightGroupType = convert.GetParameters()[1].ParameterType;
        object lightGroup = lightGroupType.IsInterface
            ? TestHostCompat.CreateProxy(lightGroupType, typeof(LightGroupProxy))
            : TestHostCompat.GetUninitializedObject(lightGroupType);
        if (!lightGroupType.IsInterface)
            lightGroupType.GetField("_numberOfElements", All)!.SetValue(lightGroup, 2);

        object box = Invoke(
            convert,
            convert.IsStatic ? null : TestHostCompat.GetUninitializedObject(nativeConverter),
            [saveBox, lightGroup])!;
        Assert.That(box, Is.Not.Null);
        return UnpackBox(box, elementId);
    }

    private static object CreatePlainNativeBox()
    {
        Type boxType = FindType("LightColorBeatmapEventDataBox")!;
        ConstructorInfo boxConstructor = boxType.GetConstructors(All).Single();
        Type filterType = boxConstructor.GetParameters()[0].ParameterType;
        object filter = CreateIndexFilter(filterType);
        Type baseDataType = FindType("LightColorBaseData")!;
        object baseData = CreateNativeBaseData(baseDataType);
        Array baseDataList = Array.CreateInstance(baseDataType, 1);
        baseDataList.SetValue(baseData, 0);
        object?[] args = boxConstructor.GetParameters().Select(parameter =>
        {
            if (parameter.ParameterType.IsInstanceOfType(filter))
                return filter;
            if (parameter.ParameterType.IsInstanceOfType(baseDataList))
                return baseDataList;
            if (parameter.ParameterType.IsEnum)
                return Enum.GetValues(parameter.ParameterType).GetValue(0);
            if (parameter.ParameterType == typeof(float))
                return 1f;
            if (parameter.ParameterType == typeof(bool))
                return false;
            return parameter.ParameterType.IsValueType ? Activator.CreateInstance(parameter.ParameterType) : null;
        }).ToArray();
        return boxConstructor.Invoke(args);
    }

    private static object CreateIndexFilter(Type filterType)
    {
        ConstructorInfo constructor = filterType.GetConstructors(All).Single(ctor => ctor.GetParameters().Length == 9);
        object[] args = [0, 2, 2, 8, 0, 0, 2, 0f, 0];
        for (int index = 0; index < args.Length; index++)
        {
            Type parameterType = constructor.GetParameters()[index].ParameterType;
            if (parameterType.IsEnum)
                args[index] = Enum.ToObject(parameterType, args[index]);
        }

        return constructor.Invoke(args);
    }

    private static object CreateNativeBaseData(Type baseDataType)
    {
        ConstructorInfo constructor = baseDataType.GetConstructors(All).Single();
        object?[] args = constructor.GetParameters().Select((parameter, index) =>
        {
            if (index == 0)
                return 0f;
            if (parameter.ParameterType.IsEnum)
                return Enum.GetValues(parameter.ParameterType).GetValue(0);
            if (parameter.ParameterType == typeof(float))
                return 1f;
            if (parameter.ParameterType == typeof(int))
                return 0;
            if (parameter.ParameterType == typeof(bool))
                return false;
            return parameter.ParameterType.IsValueType ? Activator.CreateInstance(parameter.ParameterType) : null;
        }).ToArray();
        return constructor.Invoke(args);
    }

    private static object[] UnpackBox(object box, int elementId)
    {
        MethodInfo unpack = box.GetType().GetMethod("Unpack", All)!;
        IList? output = null;
        object?[] args = unpack.GetParameters().Select(parameter =>
        {
            if (parameter.ParameterType.IsGenericType && parameter.ParameterType.GetGenericTypeDefinition() == typeof(List<>))
            {
                output = (IList)Activator.CreateInstance(parameter.ParameterType)!;
                return output;
            }

            if (parameter.ParameterType.IsInterface && parameter.ParameterType.Name.Contains("BeatToTime"))
                return TestHostCompat.CreateProxy(parameter.ParameterType, typeof(BeatTimeProxy));
            if (parameter.ParameterType.Name == "IBeatmapLightEventConverter")
                return CreateLightEventConverter();
            return parameter.Name switch
            {
                "groupBoxBeat" => 0f,
                "groupId" => 1,
                "elementId" => elementId,
                "maxBeat" => float.MaxValue,
                _ => parameter.ParameterType.IsValueType ? Activator.CreateInstance(parameter.ParameterType) : null,
            };
        }).ToArray();
        object? unpacked = Invoke(unpack, box, args);
        if (unpacked is IEnumerable enumerable)
        {
            Type listType = typeof(List<>).MakeGenericType(FindType("BeatmapEventData")!);
            output = (IList)Activator.CreateInstance(listType)!;
            foreach (object evt in enumerable)
                output.Add(evt);
        }

        Assert.That(output, Is.Not.Null);
        return output!.Cast<object>().ToArray();
    }

    private static object CreateLightEventConverter()
    {
        ConstructorInfo constructor = FindType("BeatmapLightEventConverterNoConvert")!.GetConstructors(All).Single();
        return constructor.Invoke(constructor.GetParameters().Select(parameter =>
            parameter.HasDefaultValue
                ? parameter.DefaultValue
                : parameter.ParameterType.IsValueType ? Activator.CreateInstance(parameter.ParameterType) : null).ToArray());
    }

    private static void AssertModernEase(object evt, string expected)
    {
        object? easeType = GetMemberValue(evt, "easeType");
        if (easeType != null)
            Assert.That(easeType.ToString(), Is.EqualTo(expected));
    }

    private static object? GetMemberValue(object instance, string name)
    {
        Type type = instance.GetType();
        return type.GetProperty(name, All)?.GetValue(instance)
            ?? type.GetField(name, All)?.GetValue(instance);
    }

    private static void AssertVersion(object evt, Version expected)
    {
        Type? versionable = typeof(CustomData).Assembly.GetType("CustomJSONData.CustomBeatmap.IVersionable", false);
        if (versionable == null || !versionable.IsInstanceOfType(evt))
            return;

        Assert.That(GetVersion(evt), Is.EqualTo(expected));
    }

    private static Version? GetVersion(object evt)
    {
        Type? versionable = typeof(CustomData).Assembly.GetType("CustomJSONData.CustomBeatmap.IVersionable", false);
        if (versionable == null || !versionable.IsInstanceOfType(evt))
            return null;

        return evt.GetType().GetProperty("version", All)?.GetValue(evt) as Version
            ?? versionable.GetProperty("version", All)?.GetValue(evt) as Version;
    }

    private static void AssertColor(CustomData data, float red, float green, float blue, float alpha)
    {
        object? raw = data.Get<object>("color");
        Assert.That(raw, Is.InstanceOf<IEnumerable>());
        float[] actual = ((IEnumerable)raw!).Cast<object>().Select(Convert.ToSingle).ToArray();
        Assert.That(actual.Length, Is.EqualTo(4));
        Assert.That(actual[0], Is.EqualTo(red).Within(0.0001f));
        Assert.That(actual[1], Is.EqualTo(green).Within(0.0001f));
        Assert.That(actual[2], Is.EqualTo(blue).Within(0.0001f));
        Assert.That(actual[3], Is.EqualTo(alpha).Within(0.0001f));
    }

    private static void AssertCopyPreservesCustomData(object original, object copy)
    {
        if (original is not ICustomData originalCustom)
            return;

        Assert.That(copy, Is.InstanceOf<ICustomData>());
        CustomData copyData = ((ICustomData)copy).customData;
        Assert.That(copyData, Is.Not.SameAs(originalCustom.customData));
        Assert.That(copyData.Keys, Is.EquivalentTo(originalCustom.customData.Keys));
        foreach (string key in originalCustom.customData.Keys)
            Assert.That(copyData.Get<object>(key), Is.EqualTo(originalCustom.customData.Get<object>(key)), key);

        Version? originalVersion = GetVersion(original);
        if (originalVersion != null)
            Assert.That(GetVersion(copy), Is.EqualTo(originalVersion));
    }

    private static object? Invoke(MethodInfo method, object? target, object?[]? args)
    {
        try
        {
            return method.Invoke(target, args);
        }
        catch (TargetInvocationException exception) when (exception.InnerException != null)
        {
            ExceptionDispatchInfo.Capture(exception.InnerException).Throw();
            throw;
        }
    }

    private static Type? FindType(string name)
    {
        return AppDomain.CurrentDomain.GetAssemblies()
            .Select(assembly => assembly.GetType(name))
            .FirstOrDefault(type => type != null);
    }

    public class LightGroupProxy : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => 2;
    }

    public class BeatTimeProxy : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => args![0];
    }
}
