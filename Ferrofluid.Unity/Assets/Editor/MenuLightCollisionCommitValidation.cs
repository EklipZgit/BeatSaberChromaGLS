using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ChromaGLS.FerrofluidBundle
{
    // Validates collision ownership: committed menu lights own proxies through the
    // ParabolicFloorLight service, so slider previews update visuals only and the
    // saved collider keeps its pose/mesh/visibility until Synchronize commits.
    // Headless: the service is seeded through private fields (shader, enclosure,
    // anchor scene, flags) the same way MenuLightRenderer tests run, and the GPU
    // bundle load is short-circuited to the production no-bundle path.
    internal static class MenuLightCollisionCommitValidation
    {
        private const int EnclosureLayerMask = 1 << 3;
        private static readonly List<string> Failures = new();
        private static readonly List<string> EngineErrors = new();
        private static readonly List<string> CookingWarnings = new();
        private static readonly List<IDisposable> Worlds = new();
        private static Assembly Plugin = null!;
        private static Type PluginType = null!;
        private static Type DefinitionType = null!;
        private static Type SourceType = null!;
        private static Type WorldType = null!;
        private static object? Tracked;
        private static int GeometryEvents;
        private static int TotalEvents;
        private static Delegate? ChangedHandler;
        private static bool ChecksComplete;

        public static void Run()
            => FerrofluidValidationRunner.Run(typeof(MenuLightCollisionCommitValidation));

        private static void OnSourceChanged(object source, bool geometryChanged)
        {
            TotalEvents++;
            if (Tracked != null && ReferenceEquals(source, Tracked) && geometryChanged)
                GeometryEvents++;
        }

        private static IEnumerator RunRuntime()
        {
            Failures.Clear();
            EngineErrors.Clear();
            CookingWarnings.Clear();
            Worlds.Clear();
            Tracked = null;
            GeometryEvents = 0;
            TotalEvents = 0;
            Application.logMessageReceived += OnLog;
            AppDomain.CurrentDomain.AssemblyResolve += ResolveGameAssembly;
            ChecksComplete = false;
            object? attempted = null;
            object? service = null;
            Scene visualScene = default;
            try
            {
                string repository = Directory.GetParent(Application.dataPath)!.Parent!.FullName;
                Plugin = Assembly.LoadFrom(Path.Combine(repository, "ChromaGLS/bin/Release-1.44.1/net48/ChromaGLS.dll"));
                PluginType = Plugin.GetType("ChromaGLS.Settings.ParabolicFloorLight", true)!;
                DefinitionType = Plugin.GetType("ChromaGLS.Settings.MenuLightDefinition", true)!;
                SourceType = Plugin.GetType("ChromaGLS.Settings.MenuLightCollisionSource", true)!;
                WorldType = Plugin.GetType("ChromaGLS.Settings.FerrofluidPhysicsWorld", true)!;

                EventInfo changed = SourceType.GetEvent("Changed", BindingFlags.Static | BindingFlags.NonPublic)!;
                ChangedHandler = Delegate.CreateDelegate(
                    changed.EventHandlerType!,
                    typeof(MenuLightCollisionCommitValidation).GetMethod(nameof(OnSourceChanged), BindingFlags.Static | BindingFlags.NonPublic)!);
                changed.GetAddMethod(nonPublic: true)!.Invoke(null, new object?[] { ChangedHandler });

                // The renderer tolerates the missing shader bundle by skipping the native
                // coverage pass; mark the one-shot load attempted so TryGet short-circuits.
                FieldInfo attemptedField = Plugin.GetType("ChromaGLS.Settings.FerrofluidGpuResources", true)!
                    .GetField("_attemptedLoad", BindingFlags.Static | BindingFlags.NonPublic)!;
                attempted = attemptedField.GetValue(null);
                attemptedField.SetValue(null, true);

                object world = NewWorld();
                visualScene = SceneManager.CreateScene("menu light commit visual");
                service = NewService(visualScene);

                // Saved cube at (20, 20): committed through Synchronize only.
                object savedDef = NewDefinition("Cube", 1f);
                Set(savedDef, "Size", .8f);
                Set(savedDef, "Depth", .2f);
                Set(savedDef, "PositionX", 20f);
                Set(savedDef, "PositionZ", 20f);
                string savedId = (string)Field(savedDef, "Id")!;
                SyncDefs(service, savedDef);

                IList sources = Sources();
                Assert(sources.Count == 1, $"initial commit must register exactly one source, got {sources.Count}");
                Tracked = sources.Count > 0 ? sources[0] : null;
                object savedMeshes = Field(Tracked!, "Meshes")!;
                object savedVertices = Field(Field(savedMeshes, "Core")!, "Vertices")!;
                Vector3 savedTop = LightTopWorld(savedMeshes);
                Assert((bool)Field(Tracked!, "Enabled")!, "committed source starts enabled");
                Assert(RayHit(world, RayDown(savedTop), out _), "saved cube proxy must collide before any preview");

                // Preview move + resize: visuals follow, the committed source keeps the old
                // pose and mesh.
                object previewDef = Invoke(savedDef, "Clone");
                Set(previewDef, "PositionX", 24f);
                Set(previewDef, "Size", 2f);
                Vector3 previewTop = LightTopWorld(CreateMeshes(previewDef));
                Assert(!RayHit(world, RayDown(previewTop), out _), "nothing must collide at the preview target before preview");
                Invoke(service, "Preview", previewDef);
                Vector3 root = RendererRoot(service, savedId);
                Assert(Mathf.Abs(root.x - 24f) < .05f, $"preview must move the visual root to x=24, got {root.x:F2}");
                Assert(Mathf.Abs(RendererMesh(service, savedId).bounds.size.x - 2f) < .05f, $"preview must resize the visual mesh to size 2, got {RendererMesh(service, savedId).bounds.size.x:F2}");
                object currentMeshes = Field(Tracked!, "Meshes")!;
                Assert(ReferenceEquals(Field(Field(currentMeshes, "Core")!, "Vertices")!, savedVertices), "preview must not replace the committed source mesh data");
                Assert(Mathf.Abs(XExtent(savedVertices) - .8f) < .05f, $"committed mesh data must keep size .8 during preview, got {XExtent(savedVertices):F2}");
                Vector3 trackedPosition = (Vector3)Field(currentMeshes, "Position");
                Assert(Mathf.Abs(trackedPosition.x - 20f) < .05f, $"committed source must keep the saved x=20 pose during preview, got {trackedPosition.x:F2}");
                Assert(GeometryEvents == 0, $"preview must not recook committed geometry, got {GeometryEvents} geometry events");
                Assert(RayHit(world, RayDown(savedTop), out _), "committed proxy must still collide at the saved pose during preview");
                Assert(!RayHit(world, RayDown(previewTop), out _), "preview must not leave a collider at x=24");

                // Cancel: visuals restore, the committed source is untouched.
                Invoke(service, "Restore", savedId);
                root = RendererRoot(service, savedId);
                Assert(Mathf.Abs(root.x - 20f) < .05f, $"cancel must restore the visual root to x=20, got {root.x:F2}");
                Assert(Sources().Count == 1, "cancel must not add or remove sources");
                Assert(ReferenceEquals(Field(Field(Field(Tracked!, "Meshes")!, "Core")!, "Vertices")!, savedVertices), "cancel must not touch committed mesh data");
                Assert(GeometryEvents == 0, $"cancel must not recook geometry, got {GeometryEvents} events");

                // Save commits the preview pose once: same source, new geometry, new collider.
                Invoke(service, "Preview", previewDef);
                SyncDefs(service, previewDef);
                Assert(GeometryEvents == 1, $"commit must recook the source exactly once, got {GeometryEvents} events");
                Assert(Sources().Count == 1, "commit must reuse the existing source");
                savedMeshes = Field(Tracked!, "Meshes")!;
                trackedPosition = (Vector3)Field(savedMeshes, "Position");
                Assert(Mathf.Abs(trackedPosition.x - 24f) < .05f, $"committed source must move to x=24 on save, got {trackedPosition.x:F2}");
                Assert(Mathf.Abs(XExtent(Field(Field(savedMeshes, "Core")!, "Vertices")!) - 2f) < .05f, $"committed mesh must recook to size 2, got {XExtent(Field(Field(savedMeshes, "Core")!, "Vertices")!):F2}");
                savedTop = LightTopWorld(savedMeshes);
                Assert(RayHit(world, RayDown(savedTop), out _), "committed proxy must collide at the saved x=24 pose");
                Assert(!RayHit(world, RayDown(new Vector3(20f, savedTop.y, 20f)), out _), "old proxy pose must be gone after commit");

                // An unchanged save over an ACTIVE PREVIEW of the old geometry restores the
                // committed visuals without recooking the committed mesh.
                Invoke(service, "Preview", savedDef);
                SyncDefs(service, previewDef);
                root = RendererRoot(service, savedId);
                Assert(Mathf.Abs(root.x - 24f) < .05f, $"unchanged save over a preview must restore the committed visual x=24, got {root.x:F2}");
                Assert(Mathf.Abs(RendererMesh(service, savedId).bounds.size.x - 2f) < .05f, $"unchanged save over a preview must restore the committed size 2 mesh, got {RendererMesh(service, savedId).bounds.size.x:F2}");
                Assert(GeometryEvents == 1, $"unchanged save over a preview must not recook, got {GeometryEvents} events");

                // A brand-new light preview registers no collider until its own save.
                object newDef = NewDefinition("Cube", 1f);
                Set(newDef, "Size", .8f);
                Set(newDef, "Depth", .2f);
                Set(newDef, "PositionX", -20f);
                Set(newDef, "PositionZ", 20f);
                string newId = (string)Field(newDef, "Id")!;
                Invoke(service, "Preview", newDef);
                Assert(RendererRoot(service, newId) != Vector3.zero || RendererExists(service, newId), "preview must create a visual renderer");
                Assert(Sources().Count == 1, $"new-light preview must not register a source, got {Sources().Count}");
                Vector3 newTop = LightTopWorld(CreateMeshes(newDef));
                Assert(!RayHit(world, RayDown(newTop), out _), "new-light preview must not collide before save");
                Invoke(service, "Restore", newId);
                Assert(!RendererExists(service, newId), "cancel of an unsaved preview must drop its renderer");
                Invoke(service, "Preview", newDef);
                SyncDefs(service, previewDef, newDef);
                Assert(Sources().Count == 2, $"saving the new light must register a second source, got {Sources().Count}");
                object second = Sources()[0] == Tracked ? Sources()[1] : Sources()[0];
                Vector3 secondTop = LightTopWorld(Field(second, "Meshes")!);
                Assert(RayHit(world, RayDown(secondTop), out _), "saved second light must collide");
                Assert(RayHit(world, RayDown(savedTop), out _), "first committed light must still collide");

                // Disabled previews never starve the committed collider.
                object darkDef = Invoke(previewDef, "Clone");
                Set(darkDef, "Enabled", false);
                Invoke(service, "Preview", darkDef);
                Assert((bool)Field(Tracked!, "Enabled")!, "disabled preview must not disable the committed source");
                Assert(RayHit(world, RayDown(savedTop), out _), "committed proxy must still collide under a disabled preview");
                Invoke(service, "Restore", savedId);

                // A disabled save disables the source; re-enabling without any geometry or
                // appearance change must not recook (Enabled is outside the changed list).
                SyncDefs(service, darkDef, newDef);
                Assert(!(bool)Field(Tracked!, "Enabled")!, "disabled save must disable the committed source");
                Assert(!RayHit(world, RayDown(savedTop), out _), "disabled committed source must not collide");
                Assert(GeometryEvents == 1, $"disable save must not recook, got {GeometryEvents} events");
                SyncDefs(service, previewDef, newDef);
                Assert((bool)Field(Tracked!, "Enabled")!, "re-enabled save must re-enable the committed source");
                Assert(RayHit(world, RayDown(savedTop), out _), "re-enabled committed source must collide");
                Assert(GeometryEvents == 1, $"re-enable save must not recook, got {GeometryEvents} events");

                // Master toggle uses the saved definition, not a disabled preview.
                Invoke(service, "Preview", darkDef);
                Invoke(service, "SetEnabled", false);
                Assert(!RayHit(world, RayDown(savedTop), out _), "master disable must drop the committed collider");
                Invoke(service, "SetEnabled", true);
                Assert(RayHit(world, RayDown(savedTop), out _), "master re-enable must restore the saved light even under a disabled preview");
                Invoke(service, "Restore", savedId);

                // Deletion removes the committed source; menu teardown releases all of them.
                SyncDefs(service, newDef);
                Assert(Sources().Count == 1, $"deleted light must unregister its source, got {Sources().Count}");
                Assert(!RayHit(world, RayDown(savedTop), out _), "deleted light proxy must miss");
                Assert(RayHit(world, RayDown(secondTop), out _), "surviving light must still collide");
                Invoke(service, "SetMenuActive", false);
                Assert(Sources().Count == 0, $"menu teardown must release every source, got {Sources().Count}");
                Assert(!RayHit(world, RayDown(secondTop), out _), "teardown must remove every proxy");

                // A preview arriving after teardown must not create visuals or collisions.
                Invoke(service, "Preview", newDef);
                Assert(Sources().Count == 0, "late preview must not register a source while inactive");
                Assert(((IDictionary)Field(service, "_renderers")!).Count == 0, "late preview must not create a renderer while inactive");

                ChecksComplete = true;
            }
            finally
            {
                Application.logMessageReceived -= OnLog;
                AppDomain.CurrentDomain.AssemblyResolve -= ResolveGameAssembly;
                if (ChangedHandler != null)
                    SourceType.GetEvent("Changed", BindingFlags.Static | BindingFlags.NonPublic)!
                        .GetRemoveMethod(nonPublic: true)!
                        .Invoke(null, new object?[] { ChangedHandler });
                if (service != null)
                    ((IDisposable)service).Dispose();
                foreach (IDisposable disposableWorld in Worlds)
                    disposableWorld.Dispose();
                if (attempted != null)
                    Plugin.GetType("ChromaGLS.Settings.FerrofluidGpuResources", true)!
                        .GetField("_attemptedLoad", BindingFlags.Static | BindingFlags.NonPublic)!
                        .SetValue(null, attempted);
                if (visualScene.IsValid())
                    SceneManager.UnloadSceneAsync(visualScene);
                if (CookingWarnings.Count > 0)
                    Failures.Add($"mesh cooking warnings: {string.Join(" | ", CookingWarnings)}");
                if (EngineErrors.Count > 0)
                    Failures.Add($"engine errors during validation: {string.Join(" | ", EngineErrors)}");
                if (Failures.Count > 0)
                    throw new Exception($"{Failures.Count} menu-light collision commit checks failed: {string.Join(" | ", Failures)}");
                if (ChecksComplete)
                    Debug.Log("[MenuLightCollisionCommitValidation] PASS: preview/cancel visual-only, save commits geometry once, disable/master/deletion/teardown lifetime");
            }

            yield break;
        }

        private static object NewService(Scene anchorScene)
        {
            object config = Activator.CreateInstance(Plugin.GetType("ChromaGLS.Settings.Config", true)!, nonPublic: true)!;
            object service = Activator.CreateInstance(
                PluginType,
                BindingFlags.Instance | BindingFlags.NonPublic,
                null,
                new[] { config },
                null)!;
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Editor/MenuLightCompositionReference.shader");
            if (shader == null)
                throw new InvalidOperationException("MenuLightCompositionReference.shader must load for the commit validation");
            SetField(service, "_shader", shader);
            SetField(service, "_anchorScene", anchorScene);
            SetField(service, "_enclosure", NewEnclosure());
            SetField(service, "_playerPosition", Vector3.zero);
            SetField(service, "_baseForward", Vector3.forward);
            SetField(service, "_canCreate", true);
            SetField(service, "_enabled", true);
            SetField(service, "_menuActive", true);
            return service;
        }

        private static object NewEnclosure()
            => Activator.CreateInstance(
                Plugin.GetType("ChromaGLS.Settings.FerrofluidGrabEnclosure", true)!,
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public,
                null,
                new object[] { Vector3.zero, 100f, new Vector3(0f, 0f, -100f), Vector3.forward, 0f },
                null)!;

        private static object NewDefinition(string type, float height)
        {
            object config = Activator.CreateInstance(Plugin.GetType("ChromaGLS.Settings.Config", true)!, nonPublic: true)!;
            object store = Activator.CreateInstance(
                Plugin.GetType("ChromaGLS.Settings.MenuLightStore", true)!,
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public,
                null,
                new[] { config },
                null)!;
            object enumValue = Enum.Parse(Plugin.GetType("ChromaGLS.Settings.MenuLightType", true)!, type);
            object def = Invoke(store, "CreateDefault", enumValue);
            Set(def, "Height", height);
            return def;
        }

        private static void SyncDefs(object service, params object[] definitions)
        {
            IList list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(DefinitionType))!;
            foreach (object def in definitions)
                list.Add(def);
            Invoke(service, "Synchronize", list);
        }

        private static IList Sources()
            => (IList)SourceType
                .GetProperty("Sources", BindingFlags.Static | BindingFlags.NonPublic)!
                .GetValue(null)!;

        private static bool RendererExists(object service, string id)
            => ((IDictionary)Field(service, "_renderers")!).Contains(id);

        private static Vector3 RendererRoot(object service, string id)
        {
            IDictionary renderers = (IDictionary)Field(service, "_renderers")!;
            if (!renderers.Contains(id))
                return Vector3.zero;
            GameObject root = (GameObject)Field(renderers[id]!, "_root")!;
            return root == null ? Vector3.zero : root.transform.position;
        }

        private static Mesh RendererMesh(object service, string id)
        {
            IDictionary renderers = (IDictionary)Field(service, "_renderers")!;
            if (!renderers.Contains(id))
                return null!;
            return (Mesh)Field(renderers[id]!, "_mesh")!;
        }

        private static float XExtent(object verticesObject)
        {
            Vector3[] vertices = (Vector3[])verticesObject;
            float min = float.MaxValue;
            float max = float.MinValue;
            foreach (Vector3 vertex in vertices)
            {
                min = Mathf.Min(min, vertex.x);
                max = Mathf.Max(max, vertex.x);
            }

            return max - min;
        }

        private static object CreateMeshes(object def)
        {
            object[] arguments = { NewEnclosure(), Vector3.zero, Vector3.forward, def, null };
            bool created = (bool)Plugin.GetType("ChromaGLS.Settings.MenuLightGeometry", true)!
                .GetMethod("TryCreate", BindingFlags.Static | BindingFlags.NonPublic)!
                .Invoke(null, arguments)!;
            Assert(created, "TryCreate must produce meshes inside the enclosure");
            return arguments[4]!;
        }

        private static object NewWorld()
        {
            object world = Activator.CreateInstance(WorldType, nonPublic: true)!;
            Worlds.Add((IDisposable)world);
            return world;
        }

        private static bool RayHit(object world, Ray ray, out float distance)
        {
            Physics.SyncTransforms();
            object[] args = { ray, null, 10f, EnclosureLayerMask };
            bool hit = (bool)WorldType
                .GetMethod("Raycast", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(world, args)!;
            distance = hit ? ((RaycastHit)args[1]!).distance : float.MaxValue;
            return hit;
        }

        private static Ray RayDown(Vector3 abovePoint)
            => new(abovePoint + Vector3.up * 2f, Vector3.down);

        // Highest core vertex transformed to world: the flat top support point of a Cube light.
        private static Vector3 LightTopWorld(object meshes)
        {
            object core = Field(meshes, "Core");
            Vector3[] vertices = (Vector3[])Field(core, "Vertices")!;
            float maxY = float.MinValue;
            foreach (Vector3 vertex in vertices)
                maxY = Mathf.Max(maxY, vertex.y);
            Vector3 position = (Vector3)Field(meshes, "Position");
            Quaternion rotation = (Quaternion)Field(meshes, "Rotation");
            return position + (rotation * new Vector3(0f, maxY, 0f));
        }

        private static object Field(object instance, string name)
        {
            FieldInfo field = instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (field != null)
                return field.GetValue(instance);
            return instance.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(instance);
        }

        private static void SetField(object instance, string name, object value)
            => instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.SetValue(instance, value);

        private static void Set(object instance, string name, object value)
            => instance.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.SetValue(instance, value);

        private static object Invoke(object instance, string name, params object?[] arguments)
            => instance.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.Invoke(instance, arguments);

        private static void Assert(bool condition, string message)
        {
            if (!condition)
                Failures.Add(message);
        }

        private static void OnLog(string condition, string stackTrace, LogType type)
        {
            if (type == LogType.Warning && condition.Contains("Cook"))
            {
                CookingWarnings.Add(condition);
            }
            else if (type is LogType.Error or LogType.Assert or LogType.Exception
                && !condition.Contains("Licensing")
                && !condition.Contains("Access token"))
            {
                EngineErrors.Add($"{type}: {condition}");
            }
        }

        private static Assembly? ResolveGameAssembly(object sender, ResolveEventArgs args)
        {
            string gameDir = Environment.GetEnvironmentVariable("BEATSABER_1_44_1") ?? string.Empty;
            string managed = Environment.GetEnvironmentVariable("FERROFLUID_VALIDATION_MANAGED")
                ?? Path.Combine(gameDir, "Beat Saber_Data", "Managed");
            string name = new AssemblyName(args.Name).Name + ".dll";
            foreach (string candidate in new[]
            {
                Path.Combine(managed, name),
                Path.Combine(gameDir, "Libs", name),
                Path.Combine(gameDir, "IPA", "Libs", name),
            })
            {
                if (File.Exists(candidate))
                    return Assembly.LoadFrom(candidate);
            }

            return null;
        }
    }
}
