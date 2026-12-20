using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;
using NUnit.Framework;

namespace ChromaGLS.Tests;

// Pins the shipped menu-section markup on both tab variants: global toggles first,
// then the Main Menu Tweaks section with Menu Lights directly under its header,
// the two-column fidget grid and effect dropdowns, and the action buttons last.
[TestFixture]
public class MenuSectionLayoutTests
{
    private static readonly Assembly Plugin = Assembly.Load("ChromaGLS");

    private static XElement MenuContainer(string resource)
    {
        using System.IO.Stream stream = Plugin.GetManifestResourceStream(resource)!;
        XElement root = XElement.Load(stream);
        return root.Descendants("settings-container").Single();
    }

    private static List<XElement> MenuChildren(string resource) => MenuContainer(resource).Elements().ToList();

    [TestCase("ChromaGLS.Settings.modifiers.bsml", "Main Menu Tweaks")]
    [TestCase("ChromaGLS.Settings.modifiers-minimal.bsml", "Main Menu Toys")]
    public void GlobalTogglesStayFirstThenFixedGapThenHeader(string resource, string expectedHeader)
    {
        List<XElement> children = MenuChildren(resource);
        Assert.That(children[0].Attribute("value")?.Value, Is.EqualTo("enabled"));
        Assert.That(children[1].Attribute("value")?.Value, Is.EqualTo("ferrofluid-border-enabled"));
        XElement spacer = children[2];
        Assert.That(double.Parse(spacer.Attribute("preferred-height")?.Value ?? "0"), Is.GreaterThanOrEqualTo(4), "the section header needs a fixed gap of at least 4 units");
        Assert.That(double.Parse(spacer.Attribute("min-height")?.Value ?? "0"), Is.GreaterThanOrEqualTo(4));
        Assert.That(spacer.Attribute("flexible-height")?.Value ?? "0", Is.EqualTo("0"), "the gap must not stretch");
        XElement header = children[3];
        Assert.That(header.Name.LocalName, Is.EqualTo("horizontal"));
        Assert.That(header.Attribute("horizontal-fit")?.Value, Is.EqualTo("Unconstrained"));
        List<XElement> headerChildren = header.Elements().ToList();
        Assert.That(headerChildren.Count, Is.EqualTo(3));
        Assert.That(headerChildren[0].Name.LocalName, Is.EqualTo("text"));
        Assert.That(headerChildren[0].Attribute("text")!.Value, Is.EqualTo(expectedHeader));
        Assert.That(headerChildren[0].Attribute("align")?.Value, Is.EqualTo("Left"));
        Assert.That(headerChildren[1].Name.LocalName, Is.EqualTo("horizontal"));
        Assert.That(headerChildren[1].Attribute("flexible-width")?.Value, Is.EqualTo("1"));
        Assert.That(headerChildren[1].Attribute("horizontal-fit")?.Value, Is.EqualTo("Unconstrained"));
        Assert.That(headerChildren[2].Name.LocalName, Is.EqualTo("primary-button"));
        Assert.That(headerChildren[2].Attribute("id")?.Value, Is.EqualTo("reflection-maps-button"));
        Assert.That(headerChildren[2].Attribute("text")?.Value, Is.EqualTo("Reflection Maps"));
        Assert.That(headerChildren[2].Attribute("on-click")?.Value, Is.EqualTo("reflection-maps-open"));
        Assert.That(headerChildren[2].Attribute("flexible-width")?.Value, Is.EqualTo("0"));
    }

    [TestCase("ChromaGLS.Settings.modifiers.bsml")]
    [TestCase("ChromaGLS.Settings.modifiers-minimal.bsml")]
    public void MenuLightsSitsUnderTheHeaderBeforeTheFidgetSwitches(string resource)
    {
        List<XElement> children = MenuChildren(resource);
        XElement menuLights = children.Single(e => e.Attribute("id")?.Value == "menu-floor-light-setting");
        int index = children.IndexOf(menuLights);
        Assert.That(index, Is.EqualTo(4), "Menu Lights must sit immediately under the Main Menu Tweaks header");
        Assert.That(menuLights.Attribute("text")!.Value, Is.EqualTo("Menu Lights"));
        Assert.That(menuLights.Attribute("value")!.Value, Is.EqualTo("parabola-light-enabled"));
        XElement tweak = menuLights.Descendants("primary-button").Single();
        Assert.That(tweak.Attribute("id")!.Value, Is.EqualTo("menu-floor-light-tweak"));
        Assert.That(tweak.Attribute("on-click")!.Value, Is.EqualTo("parabola-open"));

        XElement spacer = children[index + 1];
        Assert.That(spacer.Name.LocalName, Is.EqualTo("horizontal"));
        Assert.That(spacer.Attribute("preferred-height")?.Value, Is.EqualTo("2"));
        Assert.That(spacer.Attribute("min-height")?.Value, Is.EqualTo("2"));
        Assert.That(spacer.Attribute("flexible-height")?.Value, Is.EqualTo("0"));

        XElement header = children[index + 2];
        Assert.That(header.Name.LocalName, Is.EqualTo("text"));
        Assert.That(header.Attribute("id")?.Value, Is.EqualTo("fidget-toys-header"));
        Assert.That(header.Attribute("text")?.Value, Is.EqualTo("Fidget Toys"));

        AssertToggleRow(
            children[index + 3],
            ("Ferro Cube", "ferrofluid-cube-enabled"),
            ("Fluid Cube", "fluid-cube-enabled"));
        AssertToggleRow(
            children[index + 4],
            ("Ferro Sphere", "ferrofluid-sphere-enabled"),
            ("Fluid Sphere", "fluid-sphere-enabled"));

        XElement quality = children[index + 5];
        Assert.That(quality.Name.LocalName, Is.EqualTo("dropdown-list-setting"));
        Assert.That(quality.Attribute("id")?.Value, Is.EqualTo("reflection-quality-dropdown"));
        Assert.That(quality.Attribute("text")?.Value, Is.EqualTo("Reflection Quality"));
        XElement thinFilm = children[index + 6];
        Assert.That(thinFilm.Name.LocalName, Is.EqualTo("dropdown-list-setting"));
        Assert.That(thinFilm.Attribute("id")?.Value, Is.EqualTo("thin-film-behavior-dropdown"));
        Assert.That(thinFilm.Attribute("text")?.Value, Is.EqualTo("Thin Film Interference Effect"));
    }

    [TestCase("ChromaGLS.Settings.modifiers.bsml", true)]
    [TestCase("ChromaGLS.Settings.modifiers-minimal.bsml", false)]
    public void ActionButtonsSitBelowTheSwitches(string resource, bool tweakBuild)
    {
        List<XElement> children = MenuChildren(resource);
        int lastFidgetControl = children.FindIndex(e => e.Attribute("id")?.Value == "thin-film-behavior-dropdown");
        Assert.That(lastFidgetControl, Is.GreaterThan(0), "the thin-film dropdown is the last fidget control before the action rows");
        XElement header = children[3];
        XElement maps = header.Elements().Single(e => e.Attribute("id")?.Value == "reflection-maps-button");
        Assert.That(maps.Attribute("on-click")?.Value, Is.EqualTo("reflection-maps-open"), "the reflection-maps entry point stays in the header row");
        bool mapsAfterFidgetControls = children.Skip(lastFidgetControl + 1)
            .SelectMany(row => row.DescendantsAndSelf())
            .Any(e => e.Attribute("id")?.Value == "reflection-maps-button");
        Assert.That(mapsAfterFidgetControls, Is.False, "the reflection-maps button must not remain below the fidget controls");
        XElement updateButton = children[children.Count - 1];
        Assert.That(updateButton.Name.LocalName, Is.EqualTo("primary-button"));
        Assert.That(updateButton.Attribute("id")?.Value, Is.EqualTo("plugin-update-button"));
        Assert.That(updateButton.Attribute("on-click")?.Value, Is.EqualTo("plugin-update-open"));
        Assert.That(children.Count - 1, Is.GreaterThan(lastFidgetControl), "the plugin update button stays below the fidget controls");
        int tweakRow = children.FindIndex(row => row.DescendantsAndSelf().Any(e => e.Attribute("id")?.Value == "ferro-tweak-button"));
        if (tweakBuild)
        {
            Assert.That(tweakRow, Is.EqualTo(children.Count - 2), "the ferro tweak action row stays below the fidget controls and above the update button");
            Assert.That(tweakRow, Is.GreaterThan(lastFidgetControl));
        }
        else
        {
            Assert.That(tweakRow, Is.EqualTo(-1), "only the session-tuning variant has a ferro tweak button");
            Assert.That(lastFidgetControl, Is.EqualTo(children.Count - 2), "the thin-film dropdown is the last row before the update button when no tweak row exists");
        }
    }

    [TestCase("ChromaGLS.Settings.modifiers.bsml")]
    [TestCase("ChromaGLS.Settings.modifiers-minimal.bsml")]
    public void EverySettingBindingStaysUnique(string resource)
    {
        List<string> bindings = MenuContainer(resource).Descendants()
            .Select(e => e.Attribute("value")?.Value)
            .Where(v => v != null)
            .Cast<string>()
            .ToList();
        Assert.That(bindings.Distinct().Count(), Is.EqualTo(bindings.Count), "each menu setting must keep a unique config binding");
        CollectionAssert.Contains(bindings, "parabola-light-enabled");
        CollectionAssert.Contains(bindings, "reflection-quality");
        CollectionAssert.Contains(bindings, "thin-film-behavior");
    }

    private static void AssertToggleRow(XElement row, (string Text, string Value) left, (string Text, string Value) right)
    {
        Assert.That(row.Name.LocalName, Is.EqualTo("horizontal"));
        List<XElement> toggles = row.Elements("bool-setting").ToList();
        Assert.That(toggles.Count, Is.EqualTo(2));
        AssertToggle(toggles[0], left);
        AssertToggle(toggles[1], right);
    }

    private static void AssertToggle(XElement toggle, (string Text, string Value) expected)
    {
        Assert.That(toggle.Attribute("text")?.Value, Is.EqualTo(expected.Text));
        Assert.That(toggle.Attribute("value")?.Value, Is.EqualTo(expected.Value));
        Assert.That(toggle.Attribute("min-width")?.Value, Is.EqualTo("0"), "the toggle grid must override ToggleSettingTag's fixed preferred width");
        Assert.That(toggle.Attribute("preferred-width")?.Value, Is.EqualTo("0"));
        Assert.That(toggle.Attribute("flexible-width")?.Value, Is.EqualTo("1"));
    }
}
