using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;
using NUnit.Framework;

namespace ChromaGLS.Tests;

// The TWEAK FERRO modal holds every ferro control behind one button on the tweaks tab;
// the root BSML keeps only the toggles, and the edit session previews without persisting.
[TestFixture]
[NonParallelizable]
internal sealed class FerrofluidTweakModalTests
{
    private static Assembly Plugin => Assembly.Load("ChromaGLS");

    [Test]
    public void TweakRootHasNoFerroSlidersAndModalExists()
    {
        XElement root = LoadBsml("ChromaGLS.Settings.modifiers.bsml");
        List<string> sliders = root.Descendants()
            .Where(e => e.Name.LocalName == "slider-setting")
            .Select(e => (string)e.Attribute("text") ?? "")
            .Where(text => text.StartsWith("FERRO", StringComparison.OrdinalIgnoreCase))
            .ToList();
        Assert.That(sliders, Is.Empty, $"Ferro sliders must live in the modal, not the root view: {string.Join(",", sliders)}");
        Assert.That(
            root.Descendants().Where(e => e.Name.LocalName == "slider-setting"),
            Is.Empty,
            "Every remaining root slider is a ferro control and must live in the modal.");

        using Stream? stream = Plugin.GetManifestResourceStream("ChromaGLS.Settings.ferrofluid-settings.bsml");
        Assert.That(stream, Is.Not.Null, "Embedded ferrofluid-settings.bsml modal missing.");
        XElement modal = XDocument.Load(stream!).Root!;
        List<string> names = modal.Descendants().Select(e => e.Name.LocalName).ToList();
        Assert.That(names, Does.Contain("modal").And.Contain("vertical"), "Modal must wrap a scrollable settings panel.");
        foreach (string action in new[] { "ferro-save", "ferro-cancel", "ferro-reset" })
        {
            Assert.That(
                modal.Descendants().Any(e => e.Attribute("on-click")?.Value == action),
                Is.True,
                $"Modal must expose a {action} button.");
        }

        string[] retained = { "spike", "home", "density", "base", "strength", "saturation", "film" };
        string markup = modal.ToString(SaveOptions.DisableFormatting);
        foreach (string token in retained)
        {
            Assert.That(
                markup,
                Does.Contain(token),
                $"Modal must retain a control binding for '{token}'.");
        }
    }

    [Test]
    public void MinimalViewKeepsSevenTogglesAndNoFerroOpen()
    {
        XElement root = LoadBsml("ChromaGLS.Settings.modifiers-minimal.bsml");
        Assert.That(
            root.Descendants().Any(e => e.Attribute("on-click")?.Value == "ferro-open"),
            Is.False,
            "Minimal view must not expose the TWEAK FERRO button.");
        Assert.That(
            root.Descendants().Count(e => e.Name.LocalName == "bool-setting"),
            Is.EqualTo(7),
            "Minimal view keeps exactly the seven public toggles.");
    }

    [Test]
    public void RoundedCubeChartYawKeepsApprovedOrientation()
    {
        Type configType = Plugin.GetType("ChromaGLS.Settings.Config", throwOnError: true)!;
        object config = Activator.CreateInstance(configType, nonPublic: true)!;
        PropertyInfo? yaw = configType.GetProperty("FerrofluidCubeChartYaw", BindingFlags.Instance | BindingFlags.Public);
        yaw?.SetValue(config, 70f);
        Type shapeType = Plugin.GetType("ChromaGLS.Settings.FerrofluidSurfaceShape", throwOnError: true)!;
        object cube = Enum.Parse(shapeType, "RoundedCube");
        MethodInfo method = Plugin.GetType("ChromaGLS.Settings.FerrofluidEnvironmentObjects", throwOnError: true)!
            .GetMethods(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)
            .FirstOrDefault(m => m.Name == "EvaluateChartYawDegrees")
            ?? throw new Exception("EvaluateChartYawDegrees missing.");
        object result = method.Invoke(null, new[] { cube, config })!;
        Assert.That((float)result, Is.EqualTo(45f), "Rounded cube chart yaw must keep the approved 45-degree orientation.");
    }

    [Test]
    public void CubeFloorPhysicsControlsPreviewLiveAndCancel()
    {
        XElement root = LoadBsml("ChromaGLS.Settings.ferrofluid-settings.bsml");
        XElement? gripGroup = root.Descendants("vertical")
            .FirstOrDefault(section => (string?)section.Elements().FirstOrDefault()?.Attribute("text") == "Contact grip");
        Assert.That(gripGroup, Is.Not.Null, "The Contact grip group must lead the modal.");
        Assert.That(
            gripGroup!.Elements("slider-setting").Select(element => (string?)element.Attribute("value")).ToArray(),
            Is.EqualTo(new[]
            {
                "ferrofluid-cube-floor-friction",
                "ferrofluid-cube-floor-static-friction",
                "ferrofluid-floor-friction",
                "ferrofluid-cube-corner-friction",
            }),
            "the contact grip group must hold the slide, static, floor, and corner grip sliders");

        XElement? spinGroup = root.Descendants("vertical")
            .FirstOrDefault(section => (string?)section.Elements().FirstOrDefault()?.Attribute("text") == "Spin impacts");
        Assert.That(spinGroup, Is.Not.Null, "The Spin impacts group must sit between grip and floor physics.");
        Assert.That(
            spinGroup!.Elements("slider-setting").Select(element => (string?)element.Attribute("value")).ToArray(),
            Is.EqualTo(new[]
            {
                "ferrofluid-cube-impact-rotational-resistance",
                "ferrofluid-cube-impact-maximum-kick-speed",
            }),
            "the spin impacts group must hold the resistance and kick sliders");

        XElement? floorGroup = root.Descendants("vertical")
            .FirstOrDefault(section => (string?)section.Elements().FirstOrDefault()?.Attribute("text") == "Cube floor physics");
        Assert.That(floorGroup, Is.Not.Null, "The Cube floor physics group must stay below the grip controls.");
        Assert.That(
            (string?)floorGroup!.Elements("bool-setting").First().Attribute("value"),
            Is.EqualTo("ferrofluid-floor-assistance-enabled"),
            "the floor assistance toggle must lead the floor physics group");
        Assert.That(
            floorGroup!.Elements("slider-setting").Select(element => (string?)element.Attribute("value")).ToArray(),
            Is.EqualTo(new[]
            {
                "ferrofluid-cube-face-landing-strength",
                "ferrofluid-cube-face-damping-strength",
                "ferrofluid-cube-face-damping-exponent",
                "ferrofluid-cube-face-damping-start-angle",
            }),
            "the floor physics group must hold the landing and damping sliders after the grip controls");
        foreach ((string binding, float minimum, float maximum, float increment) in new[]
        {
            ("ferrofluid-cube-floor-friction", 0f, 2f, 0.01f),
            ("ferrofluid-cube-floor-static-friction", 0f, 2f, 0.01f),
            ("ferrofluid-floor-friction", 0f, 1f, 0.01f),
            ("ferrofluid-cube-corner-friction", 0f, 0.05f, 0.00005f),
            ("ferrofluid-cube-impact-rotational-resistance", 1f, 16f, 0.25f),
            ("ferrofluid-cube-impact-maximum-kick-speed", 0f, 10f, 0.1f),
            ("ferrofluid-cube-face-landing-strength", 0f, 1f, 0.05f),
            ("ferrofluid-cube-face-damping-strength", 0f, 10f, 0.05f),
            ("ferrofluid-cube-face-damping-exponent", 0f, 6f, 0.05f),
            ("ferrofluid-cube-face-damping-start-angle", 0f, 30f, 0.5f),
        })
        {
            XElement? slider = root.Descendants("slider-setting")
                .SingleOrDefault(element => (string?)element.Attribute("value") == binding);
            Assert.That(slider, Is.Not.Null, $"ferrofluid-settings.bsml is missing the {binding} slider");
            Assert.That((float)slider!.Attribute("min")!, Is.EqualTo(minimum));
            Assert.That((float)slider.Attribute("max")!, Is.EqualTo(maximum));
            Assert.That((float)slider.Attribute("increment")!, Is.EqualTo(increment));
        }

        Type configType = Plugin.GetType("ChromaGLS.Settings.Config", true)!;
        Type uiType = Plugin.GetType("ChromaGLS.Settings.FerrofluidSettingsUI", true)!;
        object live = Activator.CreateInstance(configType, nonPublic: true)!;
        int applies = 0;
        object apply = CreateTypedCallback(configType, _ => applies++);
        object ui = Activator.CreateInstance(
            uiType,
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public,
            null,
            new[] { live, apply },
            null)!;
        object session = uiType.GetField("_session", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(ui)!;
        MethodInfo open = session.GetType().GetMethod("Open", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!;
        MethodInfo cancel = session.GetType().GetMethod("Cancel", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!;
        open.Invoke(session, null);

        uiType.GetProperty("FloorAssistanceEnabled")!.SetValue(ui, false);
        foreach ((string property, float value) in new (string, float)[]
        {
            ("CubeFloorFriction", 0.14f),
            ("CubeFloorStaticFriction", 0.31f),
            ("FloorFriction", 0.42f),
            ("CubeCornerFriction", 0.04f),
            ("CubeImpactRotationalResistance", 4f),
            ("CubeImpactMaximumKickSpeed", 3f),
            ("CubeFaceLandingStrength", 0.7f),
            ("CubeFaceDampingStrength", 3f),
            ("CubeFaceDampingExponent", 3f),
            ("CubeFaceDampingStartAngle", 12f),
        })
        {
            PropertyInfo? setter = uiType.GetProperty(property);
            Assert.That(setter, Is.Not.Null, $"UI property {property} must exist");
            setter!.SetValue(ui, value);
        }

        Assert.That(applies, Is.EqualTo(11), "each control writes through the preview callback");
        Assert.That((bool)configType.GetProperty("FerrofluidFloorAssistanceEnabled")!.GetValue(live)!, Is.False);
        Assert.That((float)configType.GetProperty("FerrofluidCubeFloorFriction")!.GetValue(live)!, Is.EqualTo(0.14f));
        Assert.That((float)configType.GetProperty("FerrofluidCubeFloorStaticFriction")!.GetValue(live)!, Is.EqualTo(0.31f));
        Assert.That((float)configType.GetProperty("FerrofluidFloorFriction")!.GetValue(live)!, Is.EqualTo(0.42f));
        Assert.That((float)configType.GetProperty("FerrofluidCubeCornerFriction")!.GetValue(live)!, Is.EqualTo(0.04f));
        Assert.That((float)configType.GetProperty("FerrofluidCubeImpactRotationalResistance")!.GetValue(live)!, Is.EqualTo(4f));
        Assert.That((float)configType.GetProperty("FerrofluidCubeImpactMaximumKickSpeed")!.GetValue(live)!, Is.EqualTo(3f));
        Assert.That((float)configType.GetProperty("FerrofluidCubeFaceLandingStrength")!.GetValue(live)!, Is.EqualTo(0.7f));
        Assert.That((float)configType.GetProperty("FerrofluidCubeFaceDampingStrength")!.GetValue(live)!, Is.EqualTo(3f));
        Assert.That((float)configType.GetProperty("FerrofluidCubeFaceDampingExponent")!.GetValue(live)!, Is.EqualTo(3f));
        Assert.That((float)configType.GetProperty("FerrofluidCubeFaceDampingStartAngle")!.GetValue(live)!, Is.EqualTo(12f));

        cancel.Invoke(session, null);
        Assert.That((bool)configType.GetProperty("FerrofluidFloorAssistanceEnabled")!.GetValue(live)!, Is.True);
        Assert.That((float)configType.GetProperty("FerrofluidCubeFloorFriction")!.GetValue(live)!, Is.EqualTo(0.14f));
        Assert.That((float)configType.GetProperty("FerrofluidCubeFloorStaticFriction")!.GetValue(live)!, Is.EqualTo(0.14f));
        Assert.That((float)configType.GetProperty("FerrofluidFloorFriction")!.GetValue(live)!, Is.EqualTo(0.34f));
        Assert.That((float)configType.GetProperty("FerrofluidCubeCornerFriction")!.GetValue(live)!, Is.EqualTo(.005f));
        Assert.That((float)configType.GetProperty("FerrofluidCubeImpactRotationalResistance")!.GetValue(live)!, Is.EqualTo(1f));
        Assert.That((float)configType.GetProperty("FerrofluidCubeImpactMaximumKickSpeed")!.GetValue(live)!, Is.EqualTo(2f));
        Assert.That((float)configType.GetProperty("FerrofluidCubeFaceLandingStrength")!.GetValue(live)!, Is.EqualTo(0f));
        Assert.That((float)configType.GetProperty("FerrofluidCubeFaceDampingStrength")!.GetValue(live)!, Is.Zero, "cancel restores defaults");
        Assert.That((float)configType.GetProperty("FerrofluidCubeFaceDampingExponent")!.GetValue(live)!, Is.EqualTo(2f));
        Assert.That((float)configType.GetProperty("FerrofluidCubeFaceDampingStartAngle")!.GetValue(live)!, Is.EqualTo(10f));
        Assert.That(applies, Is.EqualTo(12), "cancel must reapply the opening values");

        open.Invoke(session, null);
        uiType.GetProperty("FloorAssistanceEnabled")!.SetValue(ui, false);
        uiType.GetProperty("CubeFloorFriction")!.SetValue(ui, 0.14f);
        uiType.GetProperty("CubeFloorStaticFriction")!.SetValue(ui, 0.31f);
        uiType.GetProperty("FloorFriction")!.SetValue(ui, 0.42f);
        uiType.GetProperty("CubeCornerFriction")!.SetValue(ui, 0.04f);
        uiType.GetProperty("CubeImpactRotationalResistance")!.SetValue(ui, 4f);
        uiType.GetProperty("CubeImpactMaximumKickSpeed")!.SetValue(ui, 3f);
        uiType.GetProperty("CubeFaceLandingStrength")!.SetValue(ui, 0.7f);
        uiType.GetProperty("CubeFaceDampingStrength")!.SetValue(ui, 3f);
        uiType.GetProperty("CubeFaceDampingExponent")!.SetValue(ui, 3f);
        uiType.GetProperty("CubeFaceDampingStartAngle")!.SetValue(ui, 12f);
        Invoke(session, "Save");
        cancel.Invoke(session, null);
        Assert.That((bool)configType.GetProperty("FerrofluidFloorAssistanceEnabled")!.GetValue(live)!, Is.False);
        Assert.That((float)configType.GetProperty("FerrofluidCubeFloorFriction")!.GetValue(live)!, Is.EqualTo(0.14f));
        Assert.That((float)configType.GetProperty("FerrofluidCubeFloorStaticFriction")!.GetValue(live)!, Is.EqualTo(0.31f));
        Assert.That((float)configType.GetProperty("FerrofluidFloorFriction")!.GetValue(live)!, Is.EqualTo(0.42f));
        Assert.That((float)configType.GetProperty("FerrofluidCubeCornerFriction")!.GetValue(live)!, Is.EqualTo(0.04f));
        Assert.That((float)configType.GetProperty("FerrofluidCubeImpactRotationalResistance")!.GetValue(live)!, Is.EqualTo(4f));
        Assert.That((float)configType.GetProperty("FerrofluidCubeImpactMaximumKickSpeed")!.GetValue(live)!, Is.EqualTo(3f));
        Assert.That((float)configType.GetProperty("FerrofluidCubeFaceLandingStrength")!.GetValue(live)!, Is.EqualTo(0.7f));
        Assert.That((float)configType.GetProperty("FerrofluidCubeFaceDampingStrength")!.GetValue(live)!, Is.EqualTo(3f));
        Assert.That((float)configType.GetProperty("FerrofluidCubeFaceDampingExponent")!.GetValue(live)!, Is.EqualTo(3f));
        Assert.That((float)configType.GetProperty("FerrofluidCubeFaceDampingStartAngle")!.GetValue(live)!, Is.EqualTo(12f));
        Assert.That(applies, Is.EqualTo(23), "saving or canceling a closed session must not reapply");

        open.Invoke(session, null);
        Invoke(session, "Reset");
        Assert.That((bool)configType.GetProperty("FerrofluidFloorAssistanceEnabled")!.GetValue(live)!, Is.True);
        Assert.That((float)configType.GetProperty("FerrofluidCubeFloorFriction")!.GetValue(live)!, Is.EqualTo(0.14f));
        Assert.That((float)configType.GetProperty("FerrofluidCubeFloorStaticFriction")!.GetValue(live)!, Is.EqualTo(0.14f));
        Assert.That((float)configType.GetProperty("FerrofluidFloorFriction")!.GetValue(live)!, Is.EqualTo(0.34f));
        Assert.That((float)configType.GetProperty("FerrofluidCubeCornerFriction")!.GetValue(live)!, Is.EqualTo(.005f));
        Assert.That((float)configType.GetProperty("FerrofluidCubeImpactRotationalResistance")!.GetValue(live)!, Is.EqualTo(1f));
        Assert.That((float)configType.GetProperty("FerrofluidCubeImpactMaximumKickSpeed")!.GetValue(live)!, Is.EqualTo(2f));
        Assert.That((float)configType.GetProperty("FerrofluidCubeFaceLandingStrength")!.GetValue(live)!, Is.EqualTo(0f));
        Assert.That((float)configType.GetProperty("FerrofluidCubeFaceDampingStrength")!.GetValue(live)!, Is.Zero);
        Assert.That((float)configType.GetProperty("FerrofluidCubeFaceDampingExponent")!.GetValue(live)!, Is.EqualTo(2f));
        Assert.That((float)configType.GetProperty("FerrofluidCubeFaceDampingStartAngle")!.GetValue(live)!, Is.EqualTo(10f));
        Assert.That(applies, Is.EqualTo(24), "reset must apply all defaults live");
        ((IDisposable)ui).Dispose();

        Type ignoreType = typeof(IPA.Config.Stores.GeneratedStore).Assembly.GetType("IPA.Config.Stores.Attributes.IgnoreAttribute", true)!;
        foreach (string name in new[] { "FerrofluidFloorAssistanceEnabled", "FerrofluidCubeFloorFriction", "FerrofluidCubeFloorStaticFriction", "FerrofluidFloorFriction", "FerrofluidCubeCornerFriction", "FerrofluidCubeImpactRotationalResistance", "FerrofluidCubeImpactMaximumKickSpeed", "FerrofluidCubeFaceLandingStrength", "FerrofluidCubeFaceDampingStrength", "FerrofluidCubeFaceDampingExponent", "FerrofluidCubeFaceDampingStartAngle" })
            Assert.That(configType.GetProperty(name)!.IsDefined(ignoreType, true), Is.True, $"{name} must be session-only");

        Type tweakSettings = Plugin.GetType("ChromaGLS.Settings.FerrofluidTweakSettings", true)!;
        MethodInfo copy = tweakSettings.GetMethod("Copy", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)!;
        object source = Activator.CreateInstance(configType, nonPublic: true)!;
        object target = Activator.CreateInstance(configType, nonPublic: true)!;
        configType.GetProperty("FerrofluidFloorAssistanceEnabled")!.SetValue(source, false);
        configType.GetProperty("FerrofluidCubeFloorFriction")!.SetValue(source, 0.08f);
        configType.GetProperty("FerrofluidCubeFloorStaticFriction")!.SetValue(source, 0.41f);
        configType.GetProperty("FerrofluidFloorFriction")!.SetValue(source, 0.33f);
        configType.GetProperty("FerrofluidCubeCornerFriction")!.SetValue(source, 0.04f);
        configType.GetProperty("FerrofluidCubeImpactRotationalResistance")!.SetValue(source, 5f);
        configType.GetProperty("FerrofluidCubeImpactMaximumKickSpeed")!.SetValue(source, 2f);
        configType.GetProperty("FerrofluidCubeFaceLandingStrength")!.SetValue(source, 0.3f);
        copy.Invoke(null, new[] { source, target });
        Assert.That((bool)configType.GetProperty("FerrofluidFloorAssistanceEnabled")!.GetValue(target)!, Is.False, "the explicit tweak copy must carry floor assistance");
        Assert.That((float)configType.GetProperty("FerrofluidCubeFloorFriction")!.GetValue(target)!, Is.EqualTo(0.08f), "the explicit tweak copy must carry floor friction");
        Assert.That((float)configType.GetProperty("FerrofluidCubeFloorStaticFriction")!.GetValue(target)!, Is.EqualTo(0.41f), "the explicit tweak copy must carry face static grip");
        Assert.That((float)configType.GetProperty("FerrofluidFloorFriction")!.GetValue(target)!, Is.EqualTo(0.33f), "the explicit tweak copy must carry floor friction");
        Assert.That((float)configType.GetProperty("FerrofluidCubeCornerFriction")!.GetValue(target)!, Is.EqualTo(0.04f), "the explicit tweak copy must carry corner friction");
        Assert.That((float)configType.GetProperty("FerrofluidCubeImpactRotationalResistance")!.GetValue(target)!, Is.EqualTo(5f), "the explicit tweak copy must carry impact resistance");
        Assert.That((float)configType.GetProperty("FerrofluidCubeImpactMaximumKickSpeed")!.GetValue(target)!, Is.EqualTo(2f), "the explicit tweak copy must carry the kick limit");
        Assert.That((float)configType.GetProperty("FerrofluidCubeFaceLandingStrength")!.GetValue(target)!, Is.EqualTo(0.3f), "the explicit tweak copy must carry landing strength");
    }

    [Test]
    public void ThinFilmAngleRatePreviewsSavesCancelsAndResets()
    {
        XElement root = LoadBsml("ChromaGLS.Settings.ferrofluid-settings.bsml");
        XElement? filmGroup = root.Descendants("vertical")
            .FirstOrDefault(section => (string?)section.Elements().FirstOrDefault()?.Attribute("text") == "Thin film");
        Assert.That(filmGroup, Is.Not.Null, "The Thin film group must keep its titled section.");
        XElement[] filmSliders = filmGroup!.Elements("slider-setting").ToArray();
        int strengthIndex = Array.FindIndex(
            filmSliders,
            element => (string?)element.Attribute("value") == "ferrofluid-thin-film-strength");
        Assert.That(strengthIndex, Is.GreaterThanOrEqualTo(0), "The film strength slider must stay in the Thin film group.");
        Assert.That(strengthIndex + 1, Is.LessThan(filmSliders.Length), "The angle rate slider must sit directly after strength.");
        XElement rate = filmSliders[strengthIndex + 1];
        Assert.That((string?)rate.Attribute("value"), Is.EqualTo("ferrofluid-thin-film-angle-rate"));
        Assert.That((string?)rate.Attribute("text"), Is.EqualTo("Thin Film LUT angle rate"));
        Assert.That((float)rate.Attribute("min")!, Is.EqualTo(0f));
        Assert.That((float)rate.Attribute("max")!, Is.EqualTo(4f));
        Assert.That((float)rate.Attribute("increment")!, Is.EqualTo(0.01f));
        Assert.That((string?)rate.Attribute("apply-on-change"), Is.EqualTo("true"));
        Assert.That((string?)rate.Attribute("get-event"), Is.EqualTo("refresh-ferro"));

        Type configType = Plugin.GetType("ChromaGLS.Settings.Config", true)!;
        Type uiType = Plugin.GetType("ChromaGLS.Settings.FerrofluidSettingsUI", true)!;
        object live = Activator.CreateInstance(configType, nonPublic: true)!;
        PropertyInfo rateProperty = configType.GetProperty("FerrofluidThinFilmAngleRate")!;
        Assert.That(rateProperty, Is.Not.Null, "The session config must expose the thin-film LUT angle rate.");
        Assert.That((float)rateProperty.GetValue(live)!, Is.EqualTo(1f), "A fresh session must keep the original LUT traversal rate.");
        Type ignoreType = typeof(IPA.Config.Stores.GeneratedStore).Assembly.GetType("IPA.Config.Stores.Attributes.IgnoreAttribute", true)!;
        Assert.That(rateProperty.IsDefined(ignoreType, true), Is.True, "The angle rate must stay session-only.");

        int applies = 0;
        object apply = CreateTypedCallback(configType, _ => applies++);
        object ui = Activator.CreateInstance(
            uiType,
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public,
            null,
            new[] { live, apply },
            null)!;
        object session = uiType.GetField("_session", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(ui)!;
        Invoke(session, "Open");
        ((PropertyInfo)FindBinding(uiType, "UIValue", "ferrofluid-thin-film-angle-rate")!).SetValue(ui, 0.5f);
        Assert.That(applies, Is.EqualTo(1), "the angle-rate slider must preview through the apply callback");
        Assert.That((float)rateProperty.GetValue(live)!, Is.EqualTo(0.5f));

        Invoke(session, "Cancel");
        Assert.That((float)rateProperty.GetValue(live)!, Is.EqualTo(1f), "cancel restores the opening rate");

        Invoke(session, "Open");
        ((PropertyInfo)FindBinding(uiType, "UIValue", "ferrofluid-thin-film-angle-rate")!).SetValue(ui, 0.5f);
        Invoke(session, "Save");
        Invoke(session, "Cancel");
        Assert.That((float)rateProperty.GetValue(live)!, Is.EqualTo(0.5f), "save keeps the previewed rate");

        Invoke(session, "Open");
        Invoke(session, "Reset");
        Assert.That((float)rateProperty.GetValue(live)!, Is.EqualTo(1f), "reset restores the original rate");
        ((IDisposable)ui).Dispose();

        rateProperty.SetValue(live, 2.5f);
        MethodInfo baseline = Plugin.GetType("ChromaGLS.Settings.FerrofluidGpuSimulation", true)!
            .GetMethod("EvaluateTorusBaseline", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)!;
        object clone = baseline.Invoke(null, new[] { live })!;
        Assert.That((float)rateProperty.GetValue(clone)!, Is.EqualTo(2.5f), "the torus baseline clone must carry the live angle rate");
    }

    [Test]
    public void SphereCompressionSliderPreviewsAndCancels()
    {
        const string binding = "ferrofluid-sphere-compression-strength";
        XElement slider = LoadBsml("ChromaGLS.Settings.ferrofluid-settings.bsml")
            .Descendants("slider-setting")
            .Single(element => (string?)element.Attribute("value") == binding);
        Assert.That((float)slider.Attribute("min")!, Is.Zero);
        Assert.That((float)slider.Attribute("max")!, Is.EqualTo(1f));
        Assert.That((string?)slider.Attribute("apply-on-change"), Is.EqualTo("true"));

        Type configType = Plugin.GetType("ChromaGLS.Settings.Config", true)!;
        Type uiType = Plugin.GetType("ChromaGLS.Settings.FerrofluidSettingsUI", true)!;
        object live = Activator.CreateInstance(configType, nonPublic: true)!;
        PropertyInfo strength = configType.GetProperty("FerrofluidSphereCompressionStrength")!;
        List<float> appliedStrengths = new();
        object apply = CreateTypedCallback(configType, config => appliedStrengths.Add((float)strength.GetValue(config)!));
        using var ui = (IDisposable)Activator.CreateInstance(
            uiType, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, new[] { live, apply }, null)!;
        object session = uiType.GetField("_session", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(ui)!;
        Invoke(session, "Open");
        ((PropertyInfo)FindBinding(uiType, "UIValue", binding)!).SetValue(ui, 0.5f);
        Invoke(session, "Cancel");
        Assert.That(appliedStrengths, Is.EqualTo(new[] { 0.5f, 1f }));
    }

    [Test]
    public void TweakSessionPreviewsAndCancelsWithoutPersisting()
    {
        Type? sessionType = Plugin.GetType("ChromaGLS.Settings.FerrofluidTweakEditSession", throwOnError: false);
        Assert.That(sessionType, Is.Not.Null, "Planned feature unavailable: FerrofluidTweakEditSession missing.");
        Type configType = Plugin.GetType("ChromaGLS.Settings.Config", throwOnError: true)!;
        object live = Activator.CreateInstance(configType, nonPublic: true)!;
        int applies = 0;
        object apply = CreateTypedCallback(configType, _ => applies++);
        object session = Activator.CreateInstance(sessionType, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, new[] { live, apply }, null)!;
        PropertyInfo editing = sessionType.GetProperty("IsEditing", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!;
        MethodInfo open = sessionType.GetMethod("Open", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!;
        MethodInfo preview = sessionType.GetMethod("Preview", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!;
        MethodInfo reset = sessionType.GetMethod("Reset", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!;
        MethodInfo save = sessionType.GetMethod("Save", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!;
        MethodInfo cancel = sessionType.GetMethod("Cancel", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!;
        PropertyInfo exposure = configType.GetProperty("FerrofluidExposure")!;

        // Preview while closed must not apply or mutate.
        preview.Invoke(session, new object[] { CreateTypedCallback(configType, c => exposure.SetValue(c, 9f)) });
        Assert.That(applies, Is.EqualTo(0), "Closed preview must not apply.");
        Assert.That((float)exposure.GetValue(live)!, Is.EqualTo(1f), "Closed preview must not mutate.");

        open.Invoke(session, null);
        Assert.That((bool)editing.GetValue(session)!, Is.True);

        preview.Invoke(session, new object[] { CreateTypedCallback(configType, c => exposure.SetValue(c, 0.33f)) });
        Assert.That(applies, Is.EqualTo(1), "Open preview applies once.");
        Assert.That((float)exposure.GetValue(live)!, Is.EqualTo(0.33f));

        // Reset pushes the new defaults into live while staying open.
        reset.Invoke(session, null);
        Assert.That((float)exposure.GetValue(live)!, Is.EqualTo(1f), "Reset restores the new defaults.");
        Assert.That((bool)editing.GetValue(session)!, Is.True, "Reset keeps editing.");

        // Cancel restores the values captured at Open, discarding post-Reset previews.
        preview.Invoke(session, new object[] { CreateTypedCallback(configType, c => exposure.SetValue(c, 0.5f)) });
        cancel.Invoke(session, null);
        Assert.That((float)exposure.GetValue(live)!, Is.EqualTo(1f), "Cancel restores the opening snapshot.");
        Assert.That((bool)editing.GetValue(session)!, Is.False);

        // Save keeps the current values; a later Open captures them as the new snapshot.
        open.Invoke(session, null);
        preview.Invoke(session, new object[] { CreateTypedCallback(configType, c => exposure.SetValue(c, 0.7f)) });
        save.Invoke(session, null);
        Assert.That((bool)editing.GetValue(session)!, Is.False);
        open.Invoke(session, null);
        cancel.Invoke(session, null);
        Assert.That((float)exposure.GetValue(live)!, Is.EqualTo(0.7f), "Save then reopen captures the saved state.");
    }

    [Test]
    public void TweakSessionCancelLeavesPersistedPreferencesAlone()
    {
        Type? sessionType = Plugin.GetType("ChromaGLS.Settings.FerrofluidTweakEditSession", throwOnError: false);
        Assert.That(sessionType, Is.Not.Null, "Planned feature unavailable: FerrofluidTweakEditSession missing.");
        Type configType = Plugin.GetType("ChromaGLS.Settings.Config", throwOnError: true)!;
        object live = Activator.CreateInstance(configType, nonPublic: true)!;
        PropertyInfo cube = configType.GetProperty("FerrofluidCubeEnabled")!;
        PropertyInfo sphere = configType.GetProperty("FerrofluidSphereEnabled")!;
        cube.SetValue(live, true);
        sphere.SetValue(live, true);
        object apply = CreateTypedCallback(configType, _ => { });
        object session = Activator.CreateInstance(sessionType, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, new[] { live, apply }, null)!;
        sessionType.GetMethod("Open", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!.Invoke(session, null);
        sessionType.GetMethod("Preview", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!
            .Invoke(session, new object[] { CreateTypedCallback(configType, c => { cube.SetValue(c, false); sphere.SetValue(c, false); }) });
        sessionType.GetMethod("Cancel", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!.Invoke(session, null);
        Assert.That((bool)cube.GetValue(live)!, Is.False, "Preview mutations to persisted prefs are applied but");
        Assert.That((bool)sphere.GetValue(live)!, Is.False, "Cancel restores only tweak properties — it must not resurrect the persisted toggles the preview changed.");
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

    [Test]
    public void CancelAndResetCoverEverySessionOnlyParameter()
    {
        Type configType = Plugin.GetType("ChromaGLS.Settings.Config", true)!;
        object config = Activator.CreateInstance(configType, true)!;
        object defaults = Activator.CreateInstance(configType, true)!;
        PropertyInfo[] tweaks = configType.GetProperties().Where(property =>
            property.GetCustomAttributes(false).Any(attribute => attribute.GetType().Name == "IgnoreAttribute")).ToArray();
        Assert.That(tweaks.Length, Is.GreaterThan(50), "Exercise the complete tweak set, not just appearance.");
        Dictionary<string, object?> opening = tweaks.ToDictionary(property => property.Name, property => (object?)property.GetValue(config));
        Type sessionType = Plugin.GetType("ChromaGLS.Settings.FerrofluidTweakEditSession", true)!;
        object session = Activator.CreateInstance(
            sessionType,
            BindingFlags.Instance | BindingFlags.NonPublic,
            null,
            new[] { config, CreateTypedCallback(configType, _ => { }) },
            null)!;
        Invoke(session, "Open");
        Invoke(session, "Preview", CreateTypedCallback(configType, ChangedValues));
        Invoke(session, "Cancel");
        foreach (PropertyInfo property in tweaks)
            Assert.That(property.GetValue(config), Is.EqualTo(opening[property.Name]), $"Cancel must restore {property.Name}.");

        ChangedValues(config);
        Dictionary<string, object?> nonDefaults = tweaks.ToDictionary(property => property.Name, property => (object?)property.GetValue(config));
        Invoke(session, "Open");
        Invoke(session, "Reset");
        Assert.That(sessionType.GetProperty("IsEditing", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(session), Is.True);
        foreach (PropertyInfo property in tweaks)
            Assert.That(property.GetValue(config), Is.EqualTo(property.GetValue(defaults)), $"Reset must preview the default {property.Name}.");

        Invoke(session, "Cancel");
        foreach (PropertyInfo property in tweaks)
            Assert.That(property.GetValue(config), Is.EqualTo(nonDefaults[property.Name]), $"Cancel after Reset must restore {property.Name}.");

        void ChangedValues(object target)
        {
            foreach (PropertyInfo property in tweaks)
            {
                object value = property.GetValue(target)!;
                property.SetValue(target, value switch
                {
                    bool flag => !flag,
                    int number => number + 1,
                    float number => number + 0.12345f,
                    _ => throw new InvalidOperationException($"Unsupported tweak type {property.PropertyType}."),
                });
            }
        }
    }

    [Test]
    public void CornerGripFormatterShowsFiveDecimals()
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            Type configType = Plugin.GetType("ChromaGLS.Settings.Config", true)!;
            object config = Activator.CreateInstance(configType, true)!;
            Type host = Plugin.GetType("ChromaGLS.Settings.FerrofluidSettingsUI", true)!;
            MethodInfo? formatter = host.GetMethod("FormatCornerGrip", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(formatter, Is.Not.Null, "the corner grip slider needs a five-decimal formatter");
            object controller = Activator.CreateInstance(
                host,
                BindingFlags.Instance | BindingFlags.NonPublic,
                null,
                new[] { config, CreateTypedCallback(configType, _ => { }) },
                null)!;
            Assert.That(formatter!.Invoke(controller, new object[] { 0.0176f }), Is.EqualTo("0.01760"));
            Assert.That(formatter.Invoke(controller, new object[] { 0.024f }), Is.EqualTo("0.02400"));
            Assert.That(formatter.Invoke(controller, new object[] { 0.02115f }), Is.EqualTo("0.02115"));
            Assert.That(formatter.Invoke(controller, new object[] { 0f }), Is.EqualTo("0.00000"));
            ((IDisposable)controller).Dispose();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Test]
    public void EveryModalControlResolvesOnItsCompiledHost()
    {
        XElement view = LoadBsml("ChromaGLS.Settings.ferrofluid-settings.bsml");
        Type host = Plugin.GetType("ChromaGLS.Settings.FerrofluidSettingsUI", true)!;
        foreach (XElement control in view.Descendants().Where(element =>
            element.Name.LocalName == "slider-setting" || element.Name.LocalName == "bool-setting"))
        {
            string name = (string)control.Attribute("value")!;
            Assert.That(FindBinding(host, "UIValue", name), Is.Not.Null, $"The modal host must bind {name}.");
        }

        foreach (XElement button in view.Descendants().Where(element => element.Attribute("on-click") != null))
        {
            string name = (string)button.Attribute("on-click")!;
            Assert.That(FindBinding(host, "UIAction", name), Is.Not.Null, $"The modal host must handle {name}.");
        }
    }

    [Test]
    public void ClosingTheControllerDiscardsUncommittedPreviews()
    {
        Type configType = Plugin.GetType("ChromaGLS.Settings.Config", true)!;
        object config = Activator.CreateInstance(configType, true)!;
        Type controllerType = Plugin.GetType("ChromaGLS.Settings.FerrofluidSettingsUI", true)!;
        int applies = 0;
        object controller = Activator.CreateInstance(
            controllerType,
            BindingFlags.Instance | BindingFlags.NonPublic,
            null,
            new[] { config, CreateTypedCallback(configType, _ => applies++) },
            null)!;
        object session = controllerType.GetField("_session", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(controller)!;
        Invoke(session, "Open");
        ((PropertyInfo)FindBinding(controllerType, "UIValue", "ferrofluid-exposure")!).SetValue(controller, 0.33f);
        Assert.That(applies, Is.EqualTo(1));
        Invoke(controller, "CloseWithoutSaving");
        Assert.That(configType.GetProperty("FerrofluidExposure")!.GetValue(config), Is.EqualTo(1f));
        Assert.That(applies, Is.EqualTo(2));
        Invoke(controller, "CloseWithoutSaving");
        Assert.That(applies, Is.EqualTo(2), "Repeated disable/dispose callbacks must not reapply a closed session.");
    }

    [Test]
    public void FirstShowSetupViewDisableMustNotCancelTheOpeningSession()
    {
        Type configType = Plugin.GetType("ChromaGLS.Settings.Config", true)!;
        object config = Activator.CreateInstance(configType, true)!;
        Type controllerType = Plugin.GetType("ChromaGLS.Settings.FerrofluidSettingsUI", true)!;
        int applies = 0;
        object controller = Activator.CreateInstance(
            controllerType,
            BindingFlags.Instance | BindingFlags.NonPublic,
            null,
            new[] { config, CreateTypedCallback(configType, _ => applies++) },
            null)!;
        object session = controllerType.GetField("_session", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(controller)!;
        MethodInfo openSession = controllerType.GetMethod("OpenSession", BindingFlags.Instance | BindingFlags.NonPublic)!;
        openSession.Invoke(controller, new object[] { (Action)(() => Invoke(controller, "CloseWithoutSaving")) });
        Assert.That((bool)session.GetType().GetProperty("IsEditing", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(session)!, Is.True, "the show must precede the editing snapshot so SetupView's disable cannot cancel it");
        ((PropertyInfo)FindBinding(controllerType, "UIValue", "ferrofluid-exposure")!).SetValue(controller, 0.33f);
        Assert.That(applies, Is.EqualTo(1), "a slider setter right after first open must preview normally");
        ((PropertyInfo)FindBinding(controllerType, "UIValue", "ferrofluid-spikes-enabled")!).SetValue(controller, false);
        Assert.That(applies, Is.EqualTo(2), "a toggle setter right after first open must preview normally");
        Invoke(controller, "CloseWithoutSaving");
        Assert.That(configType.GetProperty("FerrofluidExposure")!.GetValue(config), Is.EqualTo(1f), "cancel must restore the persisted exposure");
        Assert.That(configType.GetProperty("FerrofluidSpikesEnabled")!.GetValue(config), Is.EqualTo(true), "cancel must restore the persisted toggle");
        Assert.That(applies, Is.EqualTo(3));
        Invoke(controller, "CloseWithoutSaving");
        Assert.That(applies, Is.EqualTo(3), "repeated disable callbacks must not reapply a closed session");
    }

    [Test]
    public void TweakModalGroupsControlsIntoSixteenTitledSections()
    {
        XElement root = LoadBsml("ChromaGLS.Settings.ferrofluid-settings.bsml");
        XElement scroll = root.Descendants().First(element => element.Name.LocalName == "scroll-view");
        XElement[] sections = scroll.Elements().First().Elements().Where(element => element.Name.LocalName == "vertical").ToArray();
        Assert.That(sections.Length, Is.EqualTo(16), "the scroll content must organize controls into sixteen sections");
        foreach (XElement section in sections)
        {
            XElement header = section.Elements().First();
            Assert.That(header.Name.LocalName, Is.EqualTo("text"), "each section must open with a title");
            Assert.That((string?)header.Attribute("font-size"), Is.EqualTo("4.5"));
            Assert.That((string?)header.Attribute("bold"), Is.EqualTo("true"));
        }

        Assert.That((string?)sections[0].Elements().First().Attribute("text"), Is.EqualTo("Contact grip"), "the contact grip group must lead the scroll content");
        Assert.That((string?)sections[1].Elements().First().Attribute("text"), Is.EqualTo("Spin impacts"), "the spin impacts group must follow the grip controls");
        Assert.That((string?)sections[2].Elements().First().Attribute("text"), Is.EqualTo("Cube floor physics"), "the floor physics group must follow the spin controls");

        XElement[] controls = sections.SelectMany(section => section.Elements().Skip(1)).ToArray();
        Assert.That((string?)controls[0].Attribute("value"), Is.EqualTo("ferrofluid-cube-floor-friction"), "the face slide grip must lead the list");
        Assert.That((string?)controls[1].Attribute("value"), Is.EqualTo("ferrofluid-cube-floor-static-friction"));
        Assert.That((string?)controls[2].Attribute("value"), Is.EqualTo("ferrofluid-floor-friction"));
        Assert.That((string?)controls[3].Attribute("value"), Is.EqualTo("ferrofluid-cube-corner-friction"));
        Assert.That((string?)controls[4].Attribute("value"), Is.EqualTo("ferrofluid-cube-impact-rotational-resistance"), "the spin resistance must lead the spin impacts group");
        Assert.That((string?)controls[5].Attribute("value"), Is.EqualTo("ferrofluid-cube-impact-maximum-kick-speed"));
        Assert.That((string?)controls[6].Attribute("value"), Is.EqualTo("ferrofluid-floor-assistance-enabled"), "the floor assistance toggle must lead the floor physics group");
        Assert.That((string?)controls[7].Attribute("value"), Is.EqualTo("ferrofluid-cube-face-landing-strength"));
        Assert.That((string?)controls[11].Attribute("value"), Is.EqualTo("ferrofluid-body-enabled"), "the visibility toggles must follow the floor physics group");
        Assert.That((string?)controls[12].Attribute("value"), Is.EqualTo("ferrofluid-spikes-enabled"));
        Assert.That(controls.Skip(13).All(element => element.Name.LocalName != "bool-setting"), Is.True, "all on/off toggles must precede the remaining sliders");
        Assert.That(controls.Count(element => element.Attribute("value") != null), Is.EqualTo(79), "the tuning modal includes the sphere compression control");
        Assert.That(controls.Select(element => (string?)element.Attribute("value")).Distinct().Count(), Is.EqualTo(controls.Count(element => element.Attribute("value") != null)), "every binding must appear exactly once");
        Assert.That((string?)scroll.Elements().First().Attribute("spacing"), Is.EqualTo("5"), "section spacing must visually separate the groups");
    }

    [Test]
    public void CloseForGameplayCancelsAnOpenSessionAndAllowsReopen()
    {
        Type configType = Plugin.GetType("ChromaGLS.Settings.Config", true)!;
        object config = Activator.CreateInstance(configType, true)!;
        Type controllerType = Plugin.GetType("ChromaGLS.Settings.FerrofluidSettingsUI", true)!;
        int applies = 0;
        object controller = Activator.CreateInstance(
            controllerType,
            BindingFlags.Instance | BindingFlags.NonPublic,
            null,
            new[] { config, CreateTypedCallback(configType, _ => applies++) },
            null)!;
        object session = controllerType.GetField("_session", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(controller)!;
        MethodInfo openSession = controllerType.GetMethod("OpenSession", BindingFlags.Instance | BindingFlags.NonPublic)!;
        PropertyInfo isEditing = session.GetType().GetProperty("IsEditing", BindingFlags.Instance | BindingFlags.NonPublic)!;

        openSession.Invoke(controller, new object[] { (Action)(() => { }) });
        ((PropertyInfo)FindBinding(controllerType, "UIValue", "ferrofluid-exposure")!).SetValue(controller, 0.33f);
        Assert.That(applies, Is.EqualTo(1));

        Invoke(controller, "CloseForGameplay");
        Assert.That((bool)isEditing.GetValue(session)!, Is.False, "gameplay entry must cancel any live preview");
        Assert.That(applies, Is.EqualTo(2), "the cancel must restore the persisted snapshot once");
        Invoke(controller, "CloseForGameplay");
        Assert.That(applies, Is.EqualTo(2), "repeat cleanup must stay a no-op");

        openSession.Invoke(controller, new object[] { (Action)(() => Invoke(controller, "CloseWithoutSaving")) });
        Assert.That((bool)isEditing.GetValue(session)!, Is.True, "a fresh open after gameplay cleanup must still work");
    }

    [Test]
    public void PerformanceModalSplitsLatticeSolverAndResolutionControls()
    {
        XElement root = LoadBsml("ChromaGLS.Settings.modifiers.bsml");
        XElement? tweakButton = root.Descendants()
            .FirstOrDefault(element => element.Attribute("on-click")?.Value == "ferro-open");
        Assert.That(tweakButton, Is.Not.Null, "the tweak root must keep the ferro modal button");
        Assert.That(
            tweakButton!.Parent!.Elements().Any(element => element.Attribute("on-click")?.Value == "performance-open"),
            Is.True,
            "performance-open must sit beside ferro-open under the same parent");
        XElement minimal = LoadBsml("ChromaGLS.Settings.modifiers-minimal.bsml");
        Assert.That(
            minimal.Descendants().Any(element => element.Attribute("on-click")?.Value == "performance-open"),
            Is.False,
            "the minimal view must not expose the performance modal");

        XElement bsml = LoadBsml("ChromaGLS.Settings.ferrofluid-settings.bsml");
        string[] performanceBindings =
        {
            "simulation-steps",
            "ferro-adaptive-mesh-resolution",
            "fluid-mesh-resolution",
            "fluid-mesh-screen-scale",
            "fluid-height-map-size",
            "ferro-mesh-resolution",
            "ferro-height-map-size",
            "surface-smoothing",
            "ferro-cache-close-distance",
            "ferro-cache-medium-distance",
            "ferro-cache-far-distance",
            "ferro-cache-close-size",
            "ferro-cache-medium-size",
            "ferro-cache-far-size",
        };
        XElement? performanceModal = bsml.Descendants()
            .FirstOrDefault(element => element.Attribute("id")?.Value == "ferro-performance-modal");
        Assert.That(performanceModal, Is.Not.Null, "the tweak markup must host the ferro-performance-modal sibling");
        XElement? ferroModal = bsml.Descendants()
            .FirstOrDefault(element => element.Attribute("id")?.Value == "ferro-settings-modal");
        Assert.That(ferroModal, Is.Not.Null, "the tweak markup must keep the ferro-settings-modal");
        foreach (string binding in performanceBindings)
        {
            Assert.That(
                performanceModal!.Descendants().Count(element => element.Attribute("value")?.Value == binding),
                Is.EqualTo(1),
                $"ferro-performance-modal must bind {binding} exactly once");
            Assert.That(
                ferroModal!.Descendants().Any(element => element.Attribute("value")?.Value == binding),
                Is.False,
                $"ferro-settings-modal must not duplicate the performance binding {binding}");
            Assert.That(
                bsml.Descendants().Count(element => element.Attribute("value")?.Value == binding),
                Is.EqualTo(1),
                $"{binding} must appear exactly once across the tweak markup");
        }
        Assert.That(
            performanceModal!.Descendants()
                .Where(element => element.Attribute("on-click") != null)
                .Select(element => element.Attribute("on-click")!.Value)
                .Distinct()
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToArray(),
            Is.EqualTo(new[] { "ferro-cancel", "ferro-reset", "ferro-save" }),
            "the performance modal must reuse the shared session buttons");

        foreach ((string binding, string min, string max, string increment) in new[]
        {
            ("simulation-steps", "1", "7", "1"),
            ("ferrofluid-spike-density", "0.25", "1.5", "0.05"),
            ("ferrofluid-cube-spike-density", "0.5", "3", "0.05"),
            ("ferrofluid-sphere-spike-density", "0.5", "3", "0.05"),
            ("fluid-mesh-resolution", "64", "448", "32"),
            ("fluid-mesh-screen-scale", "0.25", "2", "0.05"),
            ("fluid-height-map-size", "64", "256", "32"),
            ("ferro-mesh-resolution", "64", "448", "32"),
            ("ferro-height-map-size", "64", "256", "32"),
        })
        {
            XElement owner = performanceBindings.Contains(binding) ? performanceModal! : ferroModal!;
            XElement? slider = bsml.Descendants("slider-setting")
                .SingleOrDefault(element => (string?)element.Attribute("value") == binding);
            Assert.That(slider, Is.Not.Null, $"Missing {binding} slider");
            Assert.That(slider!.Ancestors("modal").Single(), Is.SameAs(owner), $"Wrong modal for {binding}");
            Assert.That((string?)slider.Attribute("min"), Is.EqualTo(min));
            Assert.That((string?)slider.Attribute("max"), Is.EqualTo(max));
            Assert.That((string?)slider.Attribute("increment"), Is.EqualTo(increment));
        }

        Type settingsHost = Plugin.GetType("ChromaGLS.Settings.ChromaGLSSettingsUI", throwOnError: true)!;
        Type modalHost = Plugin.GetType("ChromaGLS.Settings.FerrofluidSettingsUI", throwOnError: true)!;
#if FERROFLUID_TWEAKS
        Assert.That(FindBinding(settingsHost, "UIAction", "performance-open"), Is.Not.Null);
        Assert.That(FindBinding(settingsHost, "UIAction", "ferro-open"), Is.Not.Null);
#else
        Assert.That(FindBinding(settingsHost, "UIAction", "performance-open"), Is.Null);
        Assert.That(FindBinding(settingsHost, "UIAction", "ferro-open"), Is.Null);
#endif
        foreach (string action in new[] { "ferro-cancel", "ferro-reset", "ferro-save" })
            Assert.That(FindBinding(modalHost, "UIAction", action), Is.Not.Null, $"the modal host must handle {action}");
    }

    [Test]
    public void PerformanceSessionScopesResetAndCancel()
    {
        Type configType = Plugin.GetType("ChromaGLS.Settings.Config", throwOnError: true)!;
        Type uiType = Plugin.GetType("ChromaGLS.Settings.FerrofluidSettingsUI", throwOnError: true)!;
        PropertyInfo exposure = configType.GetProperty("FerrofluidExposure")!;
        PropertyInfo meshResolution = configType.GetProperty("FluidMeshResolution", BindingFlags.Instance | BindingFlags.Public)
            ?? throw new Exception("FluidMeshResolution missing from the session config.");
        PropertyInfo latticeDensity = configType.GetProperty("FerrofluidSpikeDensity")!;
        PropertyInfo smoothing = configType.GetProperty("FerrofluidSurfaceSmoothing")!;
        PropertyInfo adaptiveSmoothing = configType.GetProperty("FerroAdaptiveSmoothing")!;
        PropertyInfo closeWidth = configType.GetProperty("FerroSmoothingCloseWidth")!;
        PropertyInfo closeDistance = configType.GetProperty("FerroSmoothingCloseDistance")!;
        PropertyInfo mediumDistance = configType.GetProperty("FerroSmoothingMediumDistance")!;
        PropertyInfo farDistance = configType.GetProperty("FerroSmoothingFarDistance")!;
        object live = Activator.CreateInstance(configType, nonPublic: true)!;
        var cacheAndScreenSettings = new (string Name, string Binding, object Default, object Edited)[]
        {
            ("FluidMeshScreenScale", "fluid-mesh-screen-scale", 1f, 0.6f),
            ("FerroCacheCloseDistance", "ferro-cache-close-distance", 0.3f, 0.4f),
            ("FerroCacheMediumDistance", "ferro-cache-medium-distance", 0.9f, 1.1f),
            ("FerroCacheFarDistance", "ferro-cache-far-distance", 2f, 2.5f),
            ("FerroCacheCloseSize", "ferro-cache-close-size", 512, 448),
            ("FerroCacheMediumSize", "ferro-cache-medium-size", 384, 320),
            ("FerroCacheFarSize", "ferro-cache-far-size", 256, 192),
        };
        Type ignoreType = typeof(IPA.Config.Stores.GeneratedStore).Assembly.GetType("IPA.Config.Stores.Attributes.IgnoreAttribute", true)!;
        foreach (var setting in cacheAndScreenSettings)
        {
            PropertyInfo property = configType.GetProperty(setting.Name)!;
            Assert.That(property.IsDefined(ignoreType, true), Is.True, $"{setting.Name} must be session-only");
            Assert.That(property.GetValue(live), Is.EqualTo(setting.Default));
            property.SetValue(live, setting.Edited);
        }
        exposure.SetValue(live, 0.6f);
        meshResolution.SetValue(live, 320);
        latticeDensity.SetValue(live, 0.6f);
        Assert.That((int)smoothing.GetValue(live)!, Is.EqualTo(4), "surface smoothing must default to 4x4 taps");
        smoothing.SetValue(live, 3);
        Assert.That(adaptiveSmoothing.GetValue(live), Is.True);
        adaptiveSmoothing.SetValue(live, false);
        Assert.That(closeWidth.GetValue(live), Is.EqualTo(8));
        closeWidth.SetValue(live, 9);
        closeDistance.SetValue(live, 0.6f);
        mediumDistance.SetValue(live, 1.25f);
        farDistance.SetValue(live, 3f);

        foreach (string name in new[] { "FluidMeshResolution", "FluidHeightMapSize", "FerroMeshResolution", "FerroAdaptiveMeshResolution", "FerroHeightMapSize", "FerrofluidSurfaceSmoothing", "FerroAdaptiveSmoothing", "FerroSmoothingCloseWidth", "FerroSmoothingCloseDistance", "FerroSmoothingMediumDistance", "FerroSmoothingFarDistance" })
            Assert.That(configType.GetProperty(name)!.IsDefined(ignoreType, true), Is.True, $"{name} must be session-only");

        int applies = 0;
        object apply = CreateTypedCallback(configType, _ => applies++);
        object ui = Activator.CreateInstance(
            uiType,
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public,
            null,
            new[] { live, apply },
            null)!;
        object session = uiType.GetField("_session", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(ui)!;
        MethodInfo openPerformance = uiType.GetMethod("OpenPerformanceSession", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new Exception("OpenPerformanceSession missing from the tweak controller.");
        openPerformance.Invoke(ui, new object[] { (Action)(() => { }) });

        PropertyInfo meshBinding = (PropertyInfo)FindBinding(uiType, "UIValue", "fluid-mesh-resolution")!;
        meshBinding.SetValue(ui, 224f);
        Assert.That(applies, Is.EqualTo(1), "the resolution slider must preview through the apply callback");
        Assert.That((int)meshResolution.GetValue(live)!, Is.EqualTo(224));
        Assert.That((float)exposure.GetValue(live)!, Is.EqualTo(0.6f).Within(0.0001f), "performance previews must not touch appearance settings");

        PropertyInfo smoothingBinding = (PropertyInfo)FindBinding(uiType, "UIValue", "fixed-surface-smoothing")!;
        smoothingBinding.SetValue(ui, 1f);
        Assert.That(applies, Is.EqualTo(2), "the smoothing slider must preview through the apply callback");
        Assert.That((int)smoothing.GetValue(live)!, Is.EqualTo(1));
        smoothingBinding.SetValue(ui, 6f);
        Assert.That((int)smoothing.GetValue(live)!, Is.EqualTo(6));
        PropertyInfo adaptiveBinding = (PropertyInfo)FindBinding(uiType, "UIValue", "ferro-adaptive-smoothing")!;
        adaptiveBinding.SetValue(ui, true);
        Assert.That(adaptiveSmoothing.GetValue(live), Is.True);
        adaptiveBinding.SetValue(ui, false);
        ((PropertyInfo)FindBinding(uiType, "UIValue", "surface-smoothing")!).SetValue(ui, 11f);
        Assert.That(closeWidth.GetValue(live), Is.EqualTo(10));
        Assert.That(smoothing.GetValue(live), Is.EqualTo(6));
        ((PropertyInfo)FindBinding(uiType, "UIValue", "ferro-smoothing-close-distance")!).SetValue(ui, 2.75f);
        Assert.That((float)closeDistance.GetValue(live)!, Is.EqualTo(1.2f).Within(0.0001f));
        ((PropertyInfo)FindBinding(uiType, "UIValue", "ferro-smoothing-medium-distance")!).SetValue(ui, 2f);
        Assert.That(mediumDistance.GetValue(live), Is.EqualTo(2f));
        ((PropertyInfo)FindBinding(uiType, "UIValue", "ferro-smoothing-far-distance")!).SetValue(ui, 1f);
        Assert.That((float)farDistance.GetValue(live)!, Is.EqualTo(2.05f).Within(0.0001f));

        foreach (var setting in cacheAndScreenSettings)
        {
            PropertyInfo binding = (PropertyInfo)FindBinding(uiType, "UIValue", setting.Binding)!;
            binding.SetValue(ui, Convert.ToSingle(setting.Default));
            Assert.That(configType.GetProperty(setting.Name)!.GetValue(live), Is.EqualTo(setting.Default));
            binding.SetValue(ui, Convert.ToSingle(setting.Edited));
        }
        Invoke(session, "Reset");
        foreach (var setting in cacheAndScreenSettings)
            Assert.That(configType.GetProperty(setting.Name)!.GetValue(live), Is.EqualTo(setting.Default));
        Assert.That((int)meshResolution.GetValue(live)!, Is.EqualTo(448), "reset restores the default mesh resolution");
        Assert.That((int)smoothing.GetValue(live)!, Is.EqualTo(4), "performance reset restores the default smoothing width");
        Assert.That(adaptiveSmoothing.GetValue(live), Is.True);
        Assert.That(closeWidth.GetValue(live), Is.EqualTo(8));
        Assert.That(closeDistance.GetValue(live), Is.EqualTo(0.3f));
        Assert.That(mediumDistance.GetValue(live), Is.EqualTo(0.9f));
        Assert.That(farDistance.GetValue(live), Is.EqualTo(2f));
        Assert.That((float)exposure.GetValue(live)!, Is.EqualTo(0.6f).Within(0.0001f), "performance reset must leave appearance settings alone");
        Assert.That((float)latticeDensity.GetValue(live)!, Is.EqualTo(0.6f), "performance reset must leave the lattice density alone");

        Invoke(session, "Cancel");
        foreach (var setting in cacheAndScreenSettings)
            Assert.That(configType.GetProperty(setting.Name)!.GetValue(live), Is.EqualTo(setting.Edited));
        Assert.That((int)meshResolution.GetValue(live)!, Is.EqualTo(320), "cancel restores the opening resolution");
        Assert.That((int)smoothing.GetValue(live)!, Is.EqualTo(3), "performance cancel restores the opening smoothing width");
        Assert.That(adaptiveSmoothing.GetValue(live), Is.False);
        Assert.That(closeWidth.GetValue(live), Is.EqualTo(9));
        Assert.That(closeDistance.GetValue(live), Is.EqualTo(0.6f));
        Assert.That(mediumDistance.GetValue(live), Is.EqualTo(1.25f));
        Assert.That(farDistance.GetValue(live), Is.EqualTo(3f));
        Assert.That((float)exposure.GetValue(live)!, Is.EqualTo(0.6f).Within(0.0001f), "performance cancel must leave appearance settings alone");

        MethodInfo openSession = uiType.GetMethod("OpenSession", BindingFlags.Instance | BindingFlags.NonPublic)!;
        openSession.Invoke(ui, new object[] { (Action)(() => { }) });
        ((PropertyInfo)FindBinding(uiType, "UIValue", "ferrofluid-exposure")!).SetValue(ui, 0.9f);
        Invoke(session, "Reset");
        Assert.That((float)exposure.GetValue(live)!, Is.EqualTo(1f).Within(0.0001f), "tuning reset restores the default exposure");
        Assert.That((int)meshResolution.GetValue(live)!, Is.EqualTo(320), "tuning reset must leave performance settings alone");
        Assert.That((float)latticeDensity.GetValue(live)!, Is.EqualTo(0.35f), "tuning reset restores the default lattice density");
        Assert.That((int)smoothing.GetValue(live)!, Is.EqualTo(3), "tuning reset must leave performance settings alone");
        Invoke(session, "Cancel");
        Assert.That((float)exposure.GetValue(live)!, Is.EqualTo(0.6f).Within(0.0001f), "tuning cancel restores the opening exposure");
        Assert.That((int)meshResolution.GetValue(live)!, Is.EqualTo(320), "tuning cancel must leave performance settings alone");
        Assert.That((float)latticeDensity.GetValue(live)!, Is.EqualTo(0.6f), "tuning cancel restores the opening lattice density");
        Assert.That((int)smoothing.GetValue(live)!, Is.EqualTo(3), "tuning cancel must leave performance settings alone");
        ((IDisposable)ui).Dispose();
    }

    private static MemberInfo? FindBinding(Type host, string attributeName, string binding)
    {
        return host.GetMembers(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .FirstOrDefault(member => member.GetCustomAttributes(false).Any(attribute =>
            {
                Type type = attribute.GetType();
                if (type.Name != attributeName)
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
        => target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(target, arguments);

    private static XElement LoadBsml(string resource)
    {
        using Stream? stream = Plugin.GetManifestResourceStream(resource);
        Assert.That(stream, Is.Not.Null, $"Embedded BSML {resource} missing.");
        return XDocument.Load(stream!).Root!;
    }
}
