using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Xml.Linq;
using IPA.Config;
using IPA.Config.Stores;
using NUnit.Framework;
using UnityEngine;

namespace ChromaGLS.Tests;

[TestFixture]
public class ReflectionQualityTests
{
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static Assembly Plugin => Assembly.Load("ChromaGLS");

    [Test]
    public void FreshConfigurationDefaultsToHighBeforeFirstRunDetection()
    {
        object config = NewConfig();
        Assert.That(Get(config, "ReflectionsQuality").ToString(), Is.EqualTo("High"));
        Assert.That(Get(config, "ReflectionsQualityInitialized"), Is.EqualTo(false));
    }

    [TestCase(0, "Low")]
    [TestCase(512, "Low")]
    [TestCase(2048, "Low")]
    [TestCase(3072, "Low")]
    [TestCase(3073, "High")]
    [TestCase(4096, "High")]
    [TestCase(8192, "High")]
    [TestCase(8193, "Ultra")]
    [TestCase(12288, "Ultra")]
    public void FirstRunUsesStrictGraphicsMemoryBoundaries(int megabytes, string expected)
    {
        object config = NewConfig();
        int scans = 0;
        Initialize(config, () =>
        {
            scans++;
            return megabytes;
        });
        Assert.That(Get(config, "ReflectionsQuality").ToString(), Is.EqualTo(expected));
        Assert.That(Get(config, "ReflectionsQualityInitialized"), Is.EqualTo(true));
        Assert.That(scans, Is.EqualTo(1), "Only the first initialization may query the GPU.");
    }

    [TestCase("None")]
    [TestCase("Low")]
    [TestCase("High")]
    [TestCase("Ultra")]
    public void InitializedChoiceNeverRescansOrChangesTheSavedSetting(string choice)
    {
        object config = NewConfig();
        SetQuality(config, choice);
        Set(config, "ReflectionsQualityInitialized", true);
        Initialize(config, () => throw new AssertionException("A saved choice must not trigger another graphics-memory scan."));
        Assert.That(Get(config, "ReflectionsQuality").ToString(), Is.EqualTo(choice));
    }

    [Test]
    public void AutomaticSelectionRunsOnlyOnceAndLaterManualChoiceWins()
    {
        object config = NewConfig();
        Initialize(config, () => 512);
        Assert.That(Get(config, "ReflectionsQuality").ToString(), Is.EqualTo("Low"));
        SetQuality(config, "High");
        Initialize(config, () => throw new AssertionException("Restart must retain the user's override, even on the same small GPU."));
        Assert.That(Get(config, "ReflectionsQuality").ToString(), Is.EqualTo("High"));
    }

    [TestCase("None", 0)]
    [TestCase("Low", 512)]
    [TestCase("High", 512)]
    [TestCase("Ultra", 512)]
    public void MenuCacheResolutionMatchesTheSelectedTier(string choice, int expected)
    {
        object quality = Enum.Parse(RequiredType("ReflectionQuality"), choice);
        MethodInfo? resolution = RequiredType("ReflectionQualitySettings").GetMethod("GetResolution", Static);
        Assert.That(resolution, Is.Not.Null, "The renderer and bake must share the tier's resolution policy.");
        Assert.That(resolution!.Invoke(null, new[] { quality }), Is.EqualTo(expected));
    }

    [TestCase("None", true, 0)]
    [TestCase("None", false, 0)]
    [TestCase("Low", true, 2048)]
    [TestCase("Low", false, 1024)]
    [TestCase("High", true, 4096)]
    [TestCase("High", false, 2048)]
    [TestCase("Ultra", true, 5020)]
    [TestCase("Ultra", false, 4096)]
    public void ProceduralLightResolutionMatchesTheSelectedTierAndPlayerProximity(string choice, bool closeToPlayer, int expected)
    {
        object quality = Enum.Parse(RequiredType("ReflectionQuality"), choice);
        MethodInfo? resolution = RequiredType("ReflectionQualitySettings").GetMethod("GetMenuLightResolution", Static);
        Assert.That(resolution, Is.Not.Null, "Procedural lights must select their resolution independently of captured feet.");
        Assert.That(resolution!.Invoke(null, new object[] { quality, closeToPlayer }), Is.EqualTo(expected));
    }

    [TestCase("None", 0)]
    [TestCase("Low", 512)]
    [TestCase("High", 1024)]
    [TestCase("Ultra", 2048)]
    public void RoomFaceResolutionMatchesTheSelectedTier(string choice, int expected)
    {
        object quality = Enum.Parse(RequiredType("ReflectionQuality"), choice);
        MethodInfo? resolution = RequiredType("ReflectionQualitySettings").GetMethod("GetRoomResolution", Static);
        Assert.That(resolution, Is.Not.Null, "Baked room maps must have an explicit tier resolution.");
        Assert.That(resolution!.Invoke(null, new[] { quality }), Is.EqualTo(expected));
    }

    [Test]
    public void FloorLightIntersectingSpawnCubeIsCloseToPlayer()
    {
        object light = NewMenuLight("Floor");
        Assert.That(IsCloseToPlayer(CreateMenuMeshes(light)), Is.True);
    }

    [Test]
    public void LightOutsideHorizontalProximityCubeIsNotCloseToPlayer()
    {
        object light = NewMenuLight("Cube");
        Set(light, "PositionX", 2.1f);
        Assert.That(IsCloseToPlayer(CreateMenuMeshes(light)), Is.False);
    }

    [Test]
    public void LightAboveProximityCubeIsNotCloseToPlayer()
    {
        object light = NewMenuLight("Cube");
        Set(light, "Height", 3.1f);
        Assert.That(IsCloseToPlayer(CreateMenuMeshes(light)), Is.False);
    }

    [Test]
    public void LightStraddlingProximityCubeTopIsCloseToPlayer()
    {
        object light = NewMenuLight("Cube");
        Set(light, "Height", 2.5f);
        Assert.That(IsCloseToPlayer(CreateMenuMeshes(light)), Is.True);
    }

    [Test]
    public void HollowRingAroundPlayerIsNotCloseToPlayer()
    {
        object light = NewMenuLight("Square");
        Set(light, "Size", 4f);
        Assert.That(IsCloseToPlayer(CreateMenuMeshes(light)), Is.False, "the exact triangle test must not treat the hollow interior as light geometry");
    }

    [Test]
    public void LongEdgePiercingProximityCubeIsCloseWithEveryVertexOutside()
    {
        Vector3[] vertices =
        {
            new(-2f, 0f, -0.1f), new(2f, 0f, -0.1f), new(2f, 0f, 0.1f), new(-2f, 0f, 0.1f),
        };
        int[] triangles = { 0, 1, 2, 0, 2, 3 };
        object core = NewMeshData(vertices, triangles);
        object light = NewMenuLight("Square");
        foreach (Vector3 vertex in vertices)
            Assert.That(Mathf.Abs(vertex.x) > 1.5f || Mathf.Abs(vertex.y) > 1.5f || Mathf.Abs(vertex.z) > 1.5f, Is.True, "the fixture must keep every vertex outside the cube");
        Assert.That(Intersects(light, core, new Vector3(0f, 1.5f, 0f), Quaternion.identity, Vector3.forward), Is.True);
    }

    [TestCase("Cube")]
    [TestCase("Sphere")]
    public void HugeSolidEnclosingProximityCubeIsCloseToPlayer(string type)
    {
        object light = NewMenuLight(type);
        Set(light, "Size", 10f);
        Set(light, "Height", 0f);
        if (type == "Cube")
            Set(light, "Depth", 4f);

        object meshes = CreateMenuMeshes(light);
        object core = Field<object>(meshes, "Core");
        Vector3 position = type == "Sphere" ? new Vector3(0f, -4f, 0f) : Vector3.zero;
        Assert.That(Intersects(light, core, position, Quaternion.identity, Vector3.forward), Is.True, "a solid body containing the cube center must count even when none of its triangles enter the cube");
    }

    [Test]
    public void ProximityCubeRotatesWithPlayerForward()
    {
        object light = NewMenuLight("Cube");
        Set(light, "Size", 0.1f);
        Set(light, "Depth", 0.01f);
        object meshes = CreateMenuMeshes(light);
        object core = Field<object>(meshes, "Core");
        Vector3 position = new(1.4f, 0f, -1.4f);
        Assert.That(Intersects(light, core, position, Quaternion.identity, Vector3.forward), Is.True, "the axis-aligned control must overlap the cube");
        Assert.That(Intersects(light, core, position, Quaternion.identity, new Vector3(1f, 0f, 1f)), Is.False, "the 3m cube must rotate with the player's horizontal forward");
    }

    [Test]
    public void QualityDropdownLivesInFidgetToysSectionAndBindsThePersistentChoice()
    {
        using Stream menuMarkup = Plugin.GetManifestResourceStream("ChromaGLS.Settings.menu-lights.bsml")!;
        XElement menuDocument = XElement.Load(menuMarkup);
        Assert.That(menuDocument.Descendants("dropdown-list-setting").Any(), Is.False, "Menu Lights must not own quality or thin-film dropdowns.");
        XElement scroll = menuDocument.Descendants("scroll-view").Single();
        Assert.That((string?)scroll.Attribute("preferred-height"), Is.EqualTo("54"));
        Assert.That((string?)scroll.Attribute("min-height"), Is.EqualTo("54"));

        foreach (string resource in new[] { "ChromaGLS.Settings.modifiers.bsml", "ChromaGLS.Settings.modifiers-minimal.bsml" })
        {
            using Stream markup = Plugin.GetManifestResourceStream(resource)!;
            XElement document = XElement.Load(markup);
            XElement container = document.Descendants("settings-container").Single();
            List<XElement> children = container.Elements().ToList();
            int qualityIndex = children.FindIndex(element => (string?)element.Attribute("id") == "reflection-quality-dropdown");
            Assert.That(qualityIndex, Is.GreaterThan(0), resource + " must expose Reflection Quality.");
            XElement quality = children[qualityIndex];
            Assert.That((string?)quality.Attribute("text"), Is.EqualTo("Reflection Quality"));
            Assert.That((string?)quality.Attribute("value"), Is.EqualTo("reflection-quality"));
            Assert.That((string?)quality.Attribute("choices"), Is.EqualTo("reflection-quality-options"));
            Assert.That((string?)quality.Attribute("apply-on-change"), Is.EqualTo("true"));
            int sphereRow = children.FindIndex(element => element.DescendantsAndSelf().Any(child => (string?)child.Attribute("value") == "fluid-sphere-enabled"));
            Assert.That(qualityIndex, Is.GreaterThan(sphereRow), "Reflection Quality must sit below the fidget switches.");
            Assert.That((string?)children[qualityIndex + 1].Attribute("id"), Is.EqualTo("thin-film-behavior-dropdown"), "Thin Film must directly follow Reflection Quality.");
        }

        object config = NewConfig();
        Type ownerType = RequiredType("ParabolicFloorLight");
        object owner = Activator.CreateInstance(ownerType, Instance, null, new[] { config }, null)!;
        Type settingsType = RequiredType("ChromaGLSSettingsUI");
        object settings = FormatterServices.GetUninitializedObject(settingsType);
        settingsType.GetField("_config", Instance)!.SetValue(settings, config);
        settingsType.GetField("_parabolicFloorLight", Instance)!.SetValue(settings, owner);
        PropertyInfo choices = FindBinding(settingsType, "reflection-quality-options");
        string[] names = ((IEnumerable)choices.GetValue(settings)!).Cast<object>().Select(value => value.ToString()!).ToArray();
        Assert.That(names, Is.EqualTo(new[] { "None", "Low", "High", "Ultra" }));
        PropertyInfo selection = FindBinding(settingsType, "reflection-quality");
        Assert.That(selection.GetValue(settings)!.ToString(), Is.EqualTo("High"));
        SetQuality(config, "Low");
        Assert.That(selection.GetValue(settings)!.ToString(), Is.EqualTo("Low"), "The visible selection must read the persisted config, not a separate UI copy.");
    }

    [TestCase("None")]
    [TestCase("Low")]
    [TestCase("High")]
    [TestCase("Ultra")]
    public void GeneratedStoreRoundTripsChoiceAndInitializationMarker(string choice)
    {
        Type configType = RequiredType("Config");
        MethodInfo create = typeof(GeneratedStore).GetMethods(Static)
            .Single(method => method.Name == "Create" && method.IsGenericMethodDefinition && method.GetParameters().Length == 0)
            .MakeGenericMethod(configType);
        object config = create.Invoke(null, null)!;
        SetQuality(config, choice);
        Set(config, "ReflectionsQualityInitialized", true);
        FileInfo file = new(Path.Combine(TestContext.CurrentContext.WorkDirectory, $"reflection-quality-{choice}-{Guid.NewGuid():N}.json"));
        Type jsonProvider = typeof(ConfigProvider).Assembly.GetType("IPA.Config.Providers.JsonConfigProvider", true)!;
        ConstructorInfo constructor = typeof(ConfigProvider).GetConstructor(Instance, null, new[] { typeof(FileInfo), typeof(IConfigProvider) }, null)!;
        ConfigProvider provider = (ConfigProvider)constructor.Invoke(new[] { (object)file, Activator.CreateInstance(jsonProvider, true)! });
        IConfigStore store = (IConfigStore)config;
        store.WriteSyncObject.EnterReadLock();
        try
        {
            store.WriteTo(provider);
        }
        finally
        {
            store.WriteSyncObject.ExitReadLock();
        }

        object restored = create.Invoke(null, null)!;
        IConfigStore freshStore = (IConfigStore)restored;
        freshStore.WriteSyncObject.EnterWriteLock();
        try
        {
            freshStore.ReadFrom(provider);
        }
        finally
        {
            freshStore.WriteSyncObject.ExitWriteLock();
        }

        Assert.That(Get(restored, "ReflectionsQuality").ToString(), Is.EqualTo(choice));
        Assert.That(Get(restored, "ReflectionsQualityInitialized"), Is.EqualTo(true));
        Initialize(restored, () => throw new AssertionException("Loading persisted settings must not re-run hardware detection."));
    }

    private static object NewMenuLight(string name)
    {
        object config = Activator.CreateInstance(RequiredType("Config"), true)!;
        Set(config, "MenuLightsJson", "[]");
        object store = Activator.CreateInstance(RequiredType("MenuLightStore"), Instance, null, new[] { config }, null)!;
        return Invoke(store, "CreateDefault", Enum.Parse(RequiredType("MenuLightType"), name));
    }

    private static object CreateMenuMeshes(object light)
    {
        object enclosure = NewEnclosure(Vector3.zero, 0f);
        object?[] arguments = { enclosure, Vector3.zero, Vector3.forward, light, null };
        bool created = (bool)RequiredType("MenuLightGeometry").GetMethod("TryCreate", Static)!.Invoke(null, arguments)!;
        Assert.That(created, Is.True, "the proximity test light must generate geometry");
        return arguments[4]!;
    }

    private static bool Intersects(object light, object core, Vector3 position, Quaternion rotation, Vector3 forward)
    {
        object enclosure = NewEnclosure(Vector3.zero, 0f);
        object[] arguments = { enclosure, Vector3.zero, forward, light, core, position, rotation };
        return (bool)RequiredType("MenuLightGeometry").GetMethod("IntersectsPlayerProximityCube", Static)!.Invoke(null, arguments)!;
    }

    private static object NewMeshData(Vector3[] vertices, int[] triangles)
    {
        Color[] colors = new Color[vertices.Length];
        Vector2[] uv = new Vector2[vertices.Length];
        return Activator.CreateInstance(RequiredType("ParabolicFloorLightMeshData"), Instance, null, new object[] { vertices, triangles, colors, uv }, null)!;
    }

    private static object NewEnclosure(Vector3 center, float floor)
    {
        object enclosure = Activator.CreateInstance(RequiredType("FerrofluidGrabEnclosure"), true)!;
        enclosure.GetType().GetField("Radius", Instance)!.SetValue(enclosure, 3f);
        enclosure.GetType().GetField("FloorY", Instance)!.SetValue(enclosure, floor);
        enclosure.GetType().GetField("Center", Instance)!.SetValue(enclosure, center);
        return enclosure;
    }

    private static bool IsCloseToPlayer(object meshes)
        => Field<bool>(meshes, "IsCloseToPlayer");

    private static object Invoke(object instance, string method, params object[] arguments)
        => instance.GetType().GetMethod(method, Instance)!.Invoke(instance, arguments)!;

    private static T Field<T>(object instance, string field)
        => (T)instance.GetType().GetField(field, Instance)!.GetValue(instance)!;

    private static Type RequiredType(string name)
    {
        Type? type = Plugin.GetType("ChromaGLS.Settings." + name);
        Assert.That(type, Is.Not.Null, "Reflection quality must expose the compiled " + name + " behavior.");
        return type!;
    }

    private static object NewConfig() => Activator.CreateInstance(RequiredType("Config"), true)!;

    private static object Get(object config, string name)
    {
        PropertyInfo? property = config.GetType().GetProperty(name, Instance);
        Assert.That(property, Is.Not.Null, name + " must be a real persisted config property.");
        return property!.GetValue(config)!;
    }

    private static void Set(object config, string name, object value)
    {
        Get(config, name);
        config.GetType().GetProperty(name, Instance)!.SetValue(config, value);
    }

    private static void SetQuality(object config, string choice)
        => Set(config, "ReflectionsQuality", Enum.Parse(RequiredType("ReflectionQuality"), choice));

    private static void Initialize(object config, Func<int> scan)
    {
        MethodInfo? method = RequiredType("ReflectionQualitySettings").GetMethod("Initialize", Static);
        Assert.That(method, Is.Not.Null, "First-run initialization must own the one-time hardware scan.");
        method!.Invoke(null, new object[] { config, scan });
    }

    private static PropertyInfo FindBinding(Type type, string value)
    {
        PropertyInfo? result = type.GetProperties(Instance).SingleOrDefault(property => property.GetCustomAttributes(true)
            .Any(attribute => attribute.GetType().Name == "UIValue" && (string?)(attribute.GetType().GetProperty("Id")?.GetValue(attribute) ?? attribute.GetType().GetField("id")?.GetValue(attribute)) == value));
        Assert.That(result, Is.Not.Null, "The dropdown must bind the compiled UI property " + value + ".");
        return result!;
    }
}
