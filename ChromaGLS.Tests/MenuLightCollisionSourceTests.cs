using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;

namespace ChromaGLS.Tests;

// The registry drives physics-scene proxy lifecycle; the renderer-side behavior (mesh, pose,
// enabled state) is exercised by the Unity editor validation fixture. These tests pin the
// managed contract each renderer relies on.
[TestFixture]
internal sealed class MenuLightCollisionSourceTests
{
    private const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    private object? _source;

    [TearDown]
    public void TearDown()
        => (_source as IDisposable)?.Dispose();

    [Test]
    public void RegistrationPublishesSourceAndDisposeRemovesIt()
    {
        _source = NewSource(enabled: true);
        IList sources = Sources();
        Assert.That(sources, Has.Count.EqualTo(1));
        Assert.That(sources[0], Is.SameAs(_source));
        Assert.That((bool)Field(_source, "Enabled"), Is.True);

        int removed = 0;
        Action<object> onRemoved = _ => removed++;
        EventInfo removedEvent = SourceType().GetEvent("Removed", Members)!;
        Delegate removedDelegate = Delegate.CreateDelegate(
            removedEvent.EventHandlerType!,
            onRemoved.Target,
            onRemoved.Method);
        removedEvent.GetAddMethod(true)!.Invoke(null, new object[] { removedDelegate });
        try
        {
            ((IDisposable)_source).Dispose();
            Assert.That(removed, Is.EqualTo(1), "Dispose must notify the contact owner exactly once");
            Assert.That(Sources(), Is.Empty);
            ((IDisposable)_source).Dispose();
            Assert.That(removed, Is.EqualTo(1), "double dispose must stay a no-op");
        }
        finally
        {
            removedEvent.GetRemoveMethod(true)!.Invoke(null, new object[] { removedDelegate });
        }
    }

    [Test]
    public void UpdateAndSetEnabledPublishDistinctChangeFlags()
    {
        _source = NewSource(enabled: true);
        int geometryChanges = 0;
        int stateChanges = 0;
        Action<object, bool> onChanged = (_, geometry) =>
        {
            if (geometry)
                geometryChanges++;
            else
                stateChanges++;
        };
        EventInfo changed = SourceType().GetEvent("Changed", Members)!;
        Delegate changedDelegate = Delegate.CreateDelegate(
            changed.EventHandlerType!,
            onChanged.Target,
            onChanged.Method);
        changed.GetAddMethod(true)!.Invoke(null, new object[] { changedDelegate });
        try
        {
            Invoke(_source, "Update", Activator.CreateInstance(PluginType("MenuLightMeshes"), true)!);
            Assert.That(geometryChanges, Is.EqualTo(1));
            Assert.That(stateChanges, Is.EqualTo(0));

            Invoke(_source, "SetEnabled", false);
            Assert.That(stateChanges, Is.EqualTo(1), "a visibility-only change must not rebuild geometry");
            Assert.That((bool)Field(_source, "Enabled"), Is.False);
            Assert.That(geometryChanges, Is.EqualTo(1));

            Invoke(_source, "SetEnabled", false);
            Assert.That(stateChanges, Is.EqualTo(1), "repeating the same state must not republish");
        }
        finally
        {
            changed.GetRemoveMethod(true)!.Invoke(null, new object[] { changedDelegate });
        }
    }

    private static object NewSource(bool enabled)
    {
        Type type = SourceType();
        object meshes = Activator.CreateInstance(PluginType("MenuLightMeshes"), true)!;
        return Activator.CreateInstance(type, Members, null, new[] { meshes, enabled }, null)!;
    }

    private static IList Sources()
        => (IList)SourceType().GetProperty("Sources", Members)!.GetValue(null)!;

    private static Type SourceType() => PluginType("MenuLightCollisionSource");

    private static Type PluginType(string name)
        => Assembly.Load("ChromaGLS").GetType($"ChromaGLS.Settings.{name}", throwOnError: true)!;

    private static object Field(object instance, string name)
        => instance.GetType().GetProperty(name, Members)!.GetValue(instance)!;

    private static void Invoke(object instance, string name, params object?[] arguments)
        => instance.GetType().GetMethod(name, Members)!.Invoke(instance, arguments);
}
