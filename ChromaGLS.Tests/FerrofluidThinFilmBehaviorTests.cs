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

namespace ChromaGLS.Tests;

[TestFixture]
internal sealed class FerrofluidThinFilmBehaviorTests
{
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly Assembly Plugin = Assembly.Load("ChromaGLS");
    private static readonly Type ConfigType = RequiredType("Config");
    private static readonly Type QualityType = RequiredType("ReflectionQuality");
    private static readonly Type BehaviorType = RequiredType("FerrofluidThinFilmBehavior");
    private static readonly Type ShapeType = RequiredType("FerrofluidSurfaceShape");
    private static readonly Type SettingsType = RequiredType("FerrofluidThinFilmSettings");

    [Test]
    public void FreshConfigurationDefaultsToMedium()
    {
        object config = NewConfig();
        Assert.That(Get(config, "FerrofluidThinFilmBehavior").ToString(), Is.EqualTo("Medium"));
        Assert.That(Get(config, "ReflectionsQuality").ToString(), Is.EqualTo("High"));
        Assert.That(EvaluateLutOffset(config, "RoundedCube"), Is.EqualTo(0.32f).Within(0.0001f));
        Assert.That(EvaluateAngleRate(config), Is.EqualTo(0.83f).Within(0.0001f));
    }

    [TestCase("Low")]
    [TestCase("Medium")]
    [TestCase("High")]
    public void GeneratedStoreRoundTripsThinFilmBehavior(string choice)
    {
        MethodInfo create = typeof(GeneratedStore).GetMethods(Static)
            .Single(method => method.Name == "Create" && method.IsGenericMethodDefinition && method.GetParameters().Length == 0)
            .MakeGenericMethod(ConfigType);
        object config = create.Invoke(null, null)!;
        Set(config, "FerrofluidThinFilmBehavior", Enum.Parse(BehaviorType, choice));
        FileInfo file = new(Path.Combine(TestContext.CurrentContext.WorkDirectory, $"thin-film-{choice}-{Guid.NewGuid():N}.json"));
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

        Assert.That(Get(restored, "FerrofluidThinFilmBehavior").ToString(), Is.EqualTo(choice));
    }

    [Test]
    public void EffectiveThinFilmDefaultsCoverEveryQualityBehaviorAndShape()
    {
        object config = NewConfig();
        foreach (string quality in new[] { "None", "Low", "High", "Ultra" })
        {
            SetQuality(config, quality);
            foreach (string behavior in new[] { "Low", "Medium", "High" })
            {
                SetBehavior(config, behavior);
                foreach (string shape in new[] { "RoundedCube", "Sphere", "Torus" })
                {
                    float expectedOffset = behavior switch
                    {
                        "Low" => shape == "Torus"
                            ? 0.13f
                            : 0.07f,
                        "Medium" => quality == "None"
                            ? 0.52f
                            : 0.32f,
                        _ => 0.52f,
                    };
                    float expectedRate = behavior == "Low"
                        ? 1f
                        : 0.83f;
                    Assert.That(EvaluateLutOffset(config, shape), Is.EqualTo(expectedOffset).Within(0.0001f), $"{quality}/{behavior}/{shape} offset");
                    Assert.That(EvaluateAngleRate(config), Is.EqualTo(expectedRate).Within(0.0001f), $"{quality}/{behavior}/{shape} angle rate");
                }
            }
        }
    }

    [Test]
    public void DefaultMediumBehaviorTracksReflectionQualityChanges()
    {
        object config = NewConfig();
        SetQuality(config, "High");
        Assert.That(EvaluateLutOffset(config, "RoundedCube"), Is.EqualTo(0.32f).Within(0.0001f));
        Assert.That(EvaluateAngleRate(config), Is.EqualTo(0.83f).Within(0.0001f));

        SetQuality(config, "None");
        Assert.That(EvaluateLutOffset(config, "RoundedCube"), Is.EqualTo(0.52f).Within(0.0001f));
        Assert.That(EvaluateAngleRate(config), Is.EqualTo(0.83f).Within(0.0001f));

        SetQuality(config, "High");
        Assert.That(EvaluateLutOffset(config, "RoundedCube"), Is.EqualTo(0.32f).Within(0.0001f));
        Assert.That(EvaluateAngleRate(config), Is.EqualTo(0.83f).Within(0.0001f));
    }

    [Test]
    public void OpeningTweaksOnNoneDisplaysEffectiveValuesWithoutOverridingThem()
    {
        object config = NewConfig();
        SetQuality(config, "None");
        object ui = CreateSettingsUi(config, out object session);
        try
        {
            Invoke(session, "OpenTuning");
            Assert.That((float)FindBinding(ui.GetType(), "ferrofluid-lut-offset").GetValue(ui)!, Is.EqualTo(0.52f).Within(0.0001f));
            Assert.That((float)FindBinding(ui.GetType(), "ferrofluid-thin-film-angle-rate").GetValue(ui)!, Is.EqualTo(0.83f).Within(0.0001f));
            Invoke(session, "Save");
            Assert.That(Get(config, "FerrofluidLutOffsetOverridden"), Is.EqualTo(false));
            Assert.That(Get(config, "FerrofluidThinFilmAngleRateOverridden"), Is.EqualTo(false));

            SetQuality(config, "High");
            Assert.That(EvaluateLutOffset(config, "RoundedCube"), Is.EqualTo(0.32f).Within(0.0001f));
            Assert.That(EvaluateAngleRate(config), Is.EqualTo(0.83f).Within(0.0001f));
        }
        finally
        {
            ((IDisposable)ui).Dispose();
        }
    }

    [Test]
    public void LutOffsetOverridePinsOnlyTheOffsetThroughCancelSaveAndReset()
    {
        object config = NewConfig();
        SetQuality(config, "None");
        object ui = CreateSettingsUi(config, out object session);
        PropertyInfo offsetBinding = FindBinding(ui.GetType(), "ferrofluid-lut-offset");
        try
        {
            Invoke(session, "OpenTuning");
            offsetBinding.SetValue(ui, 0.07f);
            Assert.That(Get(config, "FerrofluidLutOffsetOverridden"), Is.EqualTo(true));
            Assert.That(EvaluateLutOffset(config, "RoundedCube"), Is.EqualTo(0.07f).Within(0.0001f));
            Assert.That(EvaluateAngleRate(config), Is.EqualTo(0.83f).Within(0.0001f));

            Invoke(session, "Cancel");
            Assert.That(Get(config, "FerrofluidLutOffsetOverridden"), Is.EqualTo(false));
            Assert.That(EvaluateLutOffset(config, "RoundedCube"), Is.EqualTo(0.52f).Within(0.0001f));

            Invoke(session, "OpenTuning");
            offsetBinding.SetValue(ui, 0.07f);
            Invoke(session, "Save");
            SetQuality(config, "Low");
            Assert.That(EvaluateLutOffset(config, "RoundedCube"), Is.EqualTo(0.07f).Within(0.0001f));
            Assert.That(EvaluateAngleRate(config), Is.EqualTo(0.83f).Within(0.0001f));

            SetBehavior(config, "Low");
            Assert.That(EvaluateLutOffset(config, "RoundedCube"), Is.EqualTo(0.07f).Within(0.0001f));
            Assert.That(EvaluateAngleRate(config), Is.EqualTo(1f).Within(0.0001f));

            SetBehavior(config, "Medium");
            Assert.That(EvaluateLutOffset(config, "RoundedCube"), Is.EqualTo(0.07f).Within(0.0001f));
            Assert.That(EvaluateAngleRate(config), Is.EqualTo(0.83f).Within(0.0001f));

            Invoke(session, "OpenTuning");
            Invoke(session, "Reset");
            Assert.That(Get(config, "FerrofluidLutOffsetOverridden"), Is.EqualTo(false));
            Assert.That(EvaluateLutOffset(config, "RoundedCube"), Is.EqualTo(0.32f).Within(0.0001f));
            Assert.That(EvaluateAngleRate(config), Is.EqualTo(0.83f).Within(0.0001f));
        }
        finally
        {
            ((IDisposable)ui).Dispose();
        }
    }

    [Test]
    public void AngleRateOverridePinsOnlyTheAngleRateThroughCancelSaveAndReset()
    {
        object config = NewConfig();
        SetQuality(config, "None");
        object ui = CreateSettingsUi(config, out object session);
        PropertyInfo rateBinding = FindBinding(ui.GetType(), "ferrofluid-thin-film-angle-rate");
        try
        {
            Invoke(session, "OpenTuning");
            rateBinding.SetValue(ui, 1f);
            Assert.That(Get(config, "FerrofluidThinFilmAngleRateOverridden"), Is.EqualTo(true));
            Assert.That(EvaluateAngleRate(config), Is.EqualTo(1f).Within(0.0001f));
            Assert.That(EvaluateLutOffset(config, "RoundedCube"), Is.EqualTo(0.52f).Within(0.0001f));

            Invoke(session, "Cancel");
            Assert.That(Get(config, "FerrofluidThinFilmAngleRateOverridden"), Is.EqualTo(false));
            Assert.That(EvaluateAngleRate(config), Is.EqualTo(0.83f).Within(0.0001f));

            Invoke(session, "OpenTuning");
            rateBinding.SetValue(ui, 1f);
            Invoke(session, "Save");
            SetQuality(config, "High");
            SetBehavior(config, "Medium");
            Assert.That(EvaluateAngleRate(config), Is.EqualTo(1f).Within(0.0001f));
            Assert.That(EvaluateLutOffset(config, "RoundedCube"), Is.EqualTo(0.32f).Within(0.0001f));

            Invoke(session, "OpenTuning");
            Invoke(session, "Reset");
            Assert.That(Get(config, "FerrofluidThinFilmAngleRateOverridden"), Is.EqualTo(false));
            Assert.That(EvaluateAngleRate(config), Is.EqualTo(0.83f).Within(0.0001f));
            Assert.That(EvaluateLutOffset(config, "RoundedCube"), Is.EqualTo(0.32f).Within(0.0001f));
        }
        finally
        {
            ((IDisposable)ui).Dispose();
        }
    }

    [Test]
    public void TorusBaselinePreservesThinFilmQualityBehaviorAndOverrideFlags()
    {
        object live = NewConfig();
        MethodInfo baselineMethod = RequiredType("FerrofluidGpuSimulation").GetMethod("EvaluateTorusBaseline", Static)!;
        foreach ((string quality, string behavior, float expectedOffset, float expectedRate) in new[]
        {
            ("None", "Low", 0.13f, 1f),
            ("High", "Medium", 0.32f, 0.83f),
            ("None", "Medium", 0.52f, 0.83f),
            ("Low", "High", 0.52f, 0.83f),
        })
        {
            SetQuality(live, quality);
            SetBehavior(live, behavior);
            object baseline = baselineMethod.Invoke(null, new[] { live })!;
            Assert.That(Get(baseline, "ReflectionsQuality").ToString(), Is.EqualTo(quality));
            Assert.That(Get(baseline, "FerrofluidThinFilmBehavior").ToString(), Is.EqualTo(behavior));
            Assert.That(Get(baseline, "FerrofluidLutOffsetOverridden"), Is.EqualTo(false));
            Assert.That(Get(baseline, "FerrofluidThinFilmAngleRateOverridden"), Is.EqualTo(false));
            Assert.That(EvaluateLutOffset(baseline, "Torus"), Is.EqualTo(expectedOffset).Within(0.0001f), $"{quality}/{behavior} torus offset");
            Assert.That(EvaluateAngleRate(baseline), Is.EqualTo(expectedRate).Within(0.0001f), $"{quality}/{behavior} torus angle rate");
        }

        Set(live, "FerrofluidLutOffset", 0.21f);
        Set(live, "FerrofluidThinFilmAngleRate", 0.37f);
        object overriddenBaseline = baselineMethod.Invoke(null, new[] { live })!;
        Assert.That(Get(overriddenBaseline, "FerrofluidLutOffsetOverridden"), Is.EqualTo(true));
        Assert.That(Get(overriddenBaseline, "FerrofluidThinFilmAngleRateOverridden"), Is.EqualTo(true));
        Assert.That(EvaluateLutOffset(overriddenBaseline, "Torus"), Is.EqualTo(0.21f).Within(0.0001f));
        Assert.That(EvaluateAngleRate(overriddenBaseline), Is.EqualTo(0.37f).Within(0.0001f));
    }

    [Test]
    public void MenuThinFilmDropdownIsDirectlyBelowQualityAndBoundToTheConfig()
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
            Assert.That((string?)children[qualityIndex + 1].Attribute("id"), Is.EqualTo("thin-film-behavior-dropdown"), "Thin Film must directly follow Reflection Quality.");
            XElement dropdown = children[qualityIndex + 1];
            Assert.That((string?)dropdown.Attribute("text"), Is.EqualTo("Thin Film Interference Effect"));
            Assert.That((string?)dropdown.Attribute("hover-hint"), Is.EqualTo("How prominent the thin film interference effect (think 'soap bubble' or 'oily road in the rain') will be on the fidget toys."));
            Assert.That((string?)dropdown.Attribute("value"), Is.EqualTo("thin-film-behavior"));
            Assert.That((string?)dropdown.Attribute("choices"), Is.EqualTo("thin-film-behavior-options"));
            Assert.That((string?)dropdown.Attribute("apply-on-change"), Is.EqualTo("true"));
            Assert.That(dropdown.Attribute("formatter"), Is.Null);
        }

        object config = NewConfig();
        Type ownerType = RequiredType("ParabolicFloorLight");
        object owner = Activator.CreateInstance(ownerType, Instance, null, new[] { config }, null)!;
        Type settingsType = RequiredType("ChromaGLSSettingsUI");
        object settings = FormatterServices.GetUninitializedObject(settingsType);
        settingsType.GetField("_config", Instance)!.SetValue(settings, config);
        settingsType.GetField("_parabolicFloorLight", Instance)!.SetValue(settings, owner);
        PropertyInfo choices = FindBinding(settingsType, "thin-film-behavior-options");
        string[] names = ((IEnumerable)choices.GetValue(settings)!).Cast<object>().Select(value => value.ToString()!).ToArray();
        Assert.That(names, Is.EqualTo(new[] { "Low", "Medium", "High" }));

        Type environmentType = RequiredType("FerrofluidEnvironmentObjects");
        Type effectType = RequiredType("ChromaGlsRequirementEffect");
        FieldInfo environmentConfig = environmentType.GetField("_config", Static)!;
        FieldInfo effectConfig = effectType.GetField("_configuration", Static)!;
        object? previousEnvironmentConfig = environmentConfig.GetValue(null);
        object? previousEffectConfig = effectConfig.GetValue(null);
        try
        {
            PropertyInfo selection = FindBinding(settingsType, "thin-film-behavior");
            selection.SetValue(settings, Enum.Parse(BehaviorType, "High"));
            Assert.That(Get(config, "FerrofluidThinFilmBehavior").ToString(), Is.EqualTo("High"));
            Assert.That(environmentConfig.GetValue(null), Is.SameAs(config));
            Assert.That(effectConfig.GetValue(null), Is.SameAs(config));
        }
        finally
        {
            environmentConfig.SetValue(null, previousEnvironmentConfig);
            effectConfig.SetValue(null, previousEffectConfig);
        }
    }

    [Test]
    public void SetReflectionQualityPushesUpdatedConfigToFerrofluidEffects()
    {
        object config = NewConfig();
        Type ownerType = RequiredType("ParabolicFloorLight");
        object owner = Activator.CreateInstance(ownerType, Instance, null, new[] { config }, null)!;
        Type environmentType = RequiredType("FerrofluidEnvironmentObjects");
        Type effectType = RequiredType("ChromaGlsRequirementEffect");
        Type roomType = RequiredType("FerrofluidRoomReflections");
        FieldInfo environmentConfig = environmentType.GetField("_config", Static)!;
        FieldInfo effectConfig = effectType.GetField("_configuration", Static)!;
        FieldInfo selectedQuality = roomType.GetField("_selectedQuality", Static)!;
        object? previousEnvironmentConfig = environmentConfig.GetValue(null);
        object? previousEffectConfig = effectConfig.GetValue(null);
        object? previousSelectedQuality = selectedQuality.GetValue(null);
        try
        {
            ownerType.GetMethod("SetReflectionQuality", Instance)!.Invoke(owner, new[] { Enum.Parse(QualityType, "None") });
            Assert.That(Get(config, "ReflectionsQuality").ToString(), Is.EqualTo("None"));
            Assert.That(environmentConfig.GetValue(null), Is.SameAs(config));
            Assert.That(effectConfig.GetValue(null), Is.SameAs(config));
        }
        finally
        {
            environmentConfig.SetValue(null, previousEnvironmentConfig);
            effectConfig.SetValue(null, previousEffectConfig);
            selectedQuality.SetValue(null, previousSelectedQuality);
        }
    }

    private static Type RequiredType(string name) => Plugin.GetType($"ChromaGLS.Settings.{name}", true)!;

    private static object NewConfig() => Activator.CreateInstance(ConfigType, nonPublic: true)!;

    private static object Get(object target, string property) => target.GetType().GetProperty(property, Instance)!.GetValue(target)!;

    private static void Set(object target, string property, object value) => target.GetType().GetProperty(property, Instance)!.SetValue(target, value);

    private static void SetQuality(object config, string choice) => Set(config, "ReflectionsQuality", Enum.Parse(QualityType, choice));

    private static void SetBehavior(object config, string choice) => Set(config, "FerrofluidThinFilmBehavior", Enum.Parse(BehaviorType, choice));

    private static float EvaluateLutOffset(object config, string shape)
        => (float)SettingsType.GetMethod("EvaluateLutOffset", Static)!.Invoke(null, new[] { config, Enum.Parse(ShapeType, shape) })!;

    private static float EvaluateAngleRate(object config)
        => (float)SettingsType.GetMethod("EvaluateAngleRate", Static)!.Invoke(null, new[] { config })!;

    private static object CreateSettingsUi(object config, out object session)
    {
        Type uiType = RequiredType("FerrofluidSettingsUI");
        object apply = CreateTypedCallback(ConfigType, _ => { });
        object ui = Activator.CreateInstance(uiType, Instance, null, new[] { config, apply }, null)!;
        session = uiType.GetField("_session", Instance)!.GetValue(ui)!;
        return ui;
    }

    private static object CreateTypedCallback(Type configType, Action<object> body)
    {
        var parameter = System.Linq.Expressions.Expression.Parameter(configType, "config");
        var call = System.Linq.Expressions.Expression.Call(
            System.Linq.Expressions.Expression.Constant(body.Target),
            body.Method,
            System.Linq.Expressions.Expression.Convert(parameter, typeof(object)));
        return System.Linq.Expressions.Expression
            .Lambda(typeof(Action<>).MakeGenericType(configType), call, parameter)
            .Compile();
    }

    private static PropertyInfo FindBinding(Type host, string binding)
    {
        return (PropertyInfo)host.GetMembers(Instance)
            .First(member => member.GetCustomAttributes(false).Any(attribute =>
            {
                Type type = attribute.GetType();
                if (type.Name != "UIValue")
                    return false;

                object? value = type.GetProperty("Id")?.GetValue(attribute)
                    ?? type.GetProperty("Name")?.GetValue(attribute)
                    ?? type.GetField("Id")?.GetValue(attribute)
                    ?? type.GetField("Name")?.GetValue(attribute)
                    ?? type.GetField("id")?.GetValue(attribute);
                return Equals(value, binding);
            }));
    }

    private static void Invoke(object target, string name, params object[] arguments)
        => target.GetType().GetMethod(name, Instance)!.Invoke(target, arguments);
}
