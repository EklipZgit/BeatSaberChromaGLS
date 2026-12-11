using System.Reflection;
using NUnit.Framework;

namespace ChromaGLS.Tests;

[TestFixture]
internal sealed class FpfcFrameTimingTests
{
    [Test]
    public void ReadoutIsCompiledOnlyForFerrofluidTweaks()
    {
        var overlay = Assembly.Load("ChromaGLS").GetType("ChromaGLS.Settings.FpfcFrameTimingOverlay");
#if FERROFLUID_TWEAKS
        Assert.That(overlay, Is.Not.Null);
        MethodInfo format = overlay!.GetMethod("FormatReadout", BindingFlags.Static | BindingFlags.NonPublic)!;
        Assert.That(format.Invoke(null, new object[] { 30, 0.25, 6.124 }), Is.EqualTo("120 FPS   8.33 ms frame   6.12 ms GPU"));
        Assert.That(format.Invoke(null, new object[] { 15, 0.25, 0.0 }), Is.EqualTo("60 FPS   16.67 ms frame"));
#else
        Assert.That(overlay, Is.Null);
#endif
    }
}
