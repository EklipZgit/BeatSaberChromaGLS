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
    // Validates menu-light contact proxies: MenuLightCollisionSource publishes live core
    // geometry, FerrofluidMenuLightContacts mirrors each source as a static nonconvex
    // MeshCollider inside the owned local physics scene, and real fidget-shaped bodies
    // bounce/slide off the proxy versus the floor contact material.
    internal static class FerrofluidMenuLightContactValidation
    {
        private const int EnclosureLayerMask = 1 << 3;
        private static readonly List<string> Failures = new();
        private static readonly List<string> EngineErrors = new();
        private static readonly List<string> CookingWarnings = new();
        private static readonly List<UnityEngine.Object> Owned = new();
        private static readonly List<IDisposable> OwnedSources = new();
        private static readonly List<IDisposable> OwnedRenderers = new();
        private static readonly List<IDisposable> Worlds = new();
        private static Assembly Plugin = null!;
        private static Type WorldType = null!;
        private static Type SourceType = null!;
        private static bool ChecksComplete;

        public static void Run()
            => FerrofluidValidationRunner.Run(typeof(FerrofluidMenuLightContactValidation));

        public static void RunCornerSupport()
        {
            Environment.SetEnvironmentVariable("FERROFLUID_MENU_LIGHT_CONTACT_CASES", "corner-support");
            Run();
        }

        private static IEnumerator RunRuntime()
        {
            bool checkCornerSupportOnly = Environment.GetEnvironmentVariable("FERROFLUID_MENU_LIGHT_CONTACT_CASES") == "corner-support";
            Environment.SetEnvironmentVariable("FERROFLUID_MENU_LIGHT_CONTACT_CASES", null);
            Failures.Clear();
            EngineErrors.Clear();
            CookingWarnings.Clear();
            Owned.Clear();
            OwnedSources.Clear();
            OwnedRenderers.Clear();
            Worlds.Clear();
            Application.logMessageReceived += OnLog;
            AppDomain.CurrentDomain.AssemblyResolve += ResolveGameAssembly;
            SimulationMode previousMode = Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script;
            ChecksComplete = false;
            try
            {
                string repository = Directory.GetParent(Application.dataPath)!.Parent!.FullName;
                Plugin = Assembly.LoadFrom(Path.Combine(repository, "ChromaGLS/bin/Release-1.44.1/net48/ChromaGLS.dll"));
                WorldType = Plugin.GetType("ChromaGLS.Settings.FerrofluidPhysicsWorld", true)!;
                SourceType = Plugin.GetType("ChromaGLS.Settings.MenuLightCollisionSource", true)!;
                if (checkCornerSupportOnly)
                {
                    CheckSpinningCornerOnLight();
                    Debug.Log("[FerrofluidMenuLightContactValidation] PASS: spinning corner uses grip on the raised light support.");
                    yield break;
                }

                IEnumerator checks = RunChecks();
                while (checks.MoveNext())
                    yield return checks.Current;
            }
            finally
            {
                Application.logMessageReceived -= OnLog;
                AppDomain.CurrentDomain.AssemblyResolve -= ResolveGameAssembly;
                Physics.simulationMode = previousMode;
                foreach (IDisposable world in Worlds)
                    world.Dispose();
                foreach (IDisposable renderer in OwnedRenderers)
                    renderer.Dispose();
                foreach (IDisposable source in OwnedSources)
                    source.Dispose();
                foreach (UnityEngine.Object resource in Owned)
                    if (resource != null)
                        UnityEngine.Object.DestroyImmediate(resource);
                if (CookingWarnings.Count > 0)
                    Failures.Add($"mesh cooking warnings: {string.Join(" | ", CookingWarnings)}");
                if (EngineErrors.Count > 0)
                    Failures.Add($"engine errors during validation: {string.Join(" | ", EngineErrors)}");
                if (Failures.Count > 0)
                    throw new Exception($"{Failures.Count} menu-light contact checks failed: {string.Join(" | ", Failures)}");
                if (ChecksComplete)
                    Debug.Log("[FerrofluidMenuLightContactValidation] PASS: shape proxies, ring hole, move/disable/dispose, world seeding, renderer path, and fidget bounce/slide cases");
            }
        }

        private static IEnumerator RunChecks()
        {
            object world = NewWorld();

            // Shape coverage: every light type produces a proxy that a downward ray hits on a
            // solid top ribbon triangle. Parabola gets a bounded EndLength so the open ribbon
            // does not stretch across the enclosure-sized test area.
            foreach (string type in new[] { "Floor", "Parabola", "Cube", "Sphere", "Circle", "Square" })
            {
                object def = NewDefinition(type, type == "Floor" ? .05f : type == "Parabola" ? 1f : .4f);
                if (type == "Parabola")
                {
                    Set(def, "EndLength", 2f);
                    Invoke(def, "RotateAxis", 0, 35f);
                }

                object meshes = CreateMeshes(def, 0f);
                object source = NewSource(meshes, true);
                Assert(
                    RayHit(world, RayDown(RibbonTopWorld(meshes)), out float distance),
                    $"{type}: proxy must exist and be raycastable on a top ribbon triangle");
                Assert(distance < 3f, $"{type}: ribbon hit distance {distance:F3} must be short");
                ((IDisposable)source).Dispose();
                OwnedSources.Remove((IDisposable)source);
                Assert(!RayHit(world, RayDown(RibbonTopWorld(meshes)), out _), $"{type}: disposed source must miss immediately");
            }

            // Ring preservation: Circle/Square ribbons have a real center hole. A ray through the
            // ring center must pass the hole; a ray on a ribbon triangle must hit.
            foreach (string type in new[] { "Circle", "Square" })
            {
                object def = NewDefinition(type, 1f);
                Set(def, "Size", 2f);
                Set(def, "Depth", .2f);
                object meshes = CreateMeshes(def, 0f);
                object source = NewSource(meshes, true);
                Vector3 center = (Vector3)Field(meshes, "Position") + ((Quaternion)Field(meshes, "Rotation") * Vector3.zero);
                Assert(!RayHit(world, RayDown(center), out _), $"{type}: center hole must remain open in the nonconvex proxy");
                Assert(RayHit(world, RayDown(RibbonTopWorld(meshes)), out _), $"{type}: ribbon must still collide around the hole");
                ((IDisposable)source).Dispose();
                OwnedSources.Remove((IDisposable)source);
            }

            // Geometry update: the proxy follows Update; no ghost of the previous pose remains.
            object floorDef = NewDefinition("Floor", .05f);
            object floorMeshes = CreateMeshes(floorDef, 0f);
            object floorSource = NewSource(floorMeshes, true);
            Vector3 ribbonPoint = RibbonTopWorld(floorMeshes);
            Assert(RayHit(world, RayDown(ribbonPoint), out _), "floor ribbon must be raycastable");
            object movedDef = NewDefinition("Floor", .05f);
            Set(movedDef, "PositionX", 2f);
            object movedMeshes = CreateMeshes(movedDef, 0f);
            Invoke(floorSource, "Update", movedMeshes);
            Assert(!RayHit(world, RayDown(ribbonPoint), out _), "moved proxy must leave no ghost at the old ribbon point");
            Assert(RayHit(world, RayDown(RibbonTopWorld(movedMeshes)), out _), "moved proxy must collide at the new ribbon point");

            // Enabled flag toggles the collider immediately; dispose removes it at once.
            Invoke(floorSource, "SetEnabled", false);
            Assert(!RayHit(world, RayDown(RibbonTopWorld(movedMeshes)), out _), "disabled source must miss immediately");
            Invoke(floorSource, "SetEnabled", true);
            Assert(RayHit(world, RayDown(RibbonTopWorld(movedMeshes)), out _), "re-enabled source must collide again");
            ((IDisposable)floorSource).Dispose();
            OwnedSources.Remove((IDisposable)floorSource);
            Assert(!RayHit(world, RayDown(RibbonTopWorld(movedMeshes)), out _), "disposed source must miss immediately");

            // Floor heights including the new quadratic zero all produce usable colliders.
            foreach (float height in new[] { 0f, .025f, .1f })
            {
                object def = NewDefinition("Floor", height);
                object meshes = CreateMeshes(def, 0f);
                object source = NewSource(meshes, true);
                Assert(RayHit(world, RayDown(RibbonTopWorld(meshes)), out _), $"floor proxy at {height:F3} must collide");
                ((IDisposable)source).Dispose();
                OwnedSources.Remove((IDisposable)source);
            }

            // Rotated raised Parabola keeps its rotated proxy pose alive for the seeding test.
            object pitchedDef = NewDefinition("Parabola", 1f);
            Set(pitchedDef, "EndLength", 2f);
            Invoke(pitchedDef, "RotateAxis", 0, 40f);
            object pitchedMeshes = CreateMeshes(pitchedDef, 0f);
            object pitchedSource = NewSource(pitchedMeshes, true);
            Assert(RayHit(world, RayDown(RibbonTopWorld(pitchedMeshes)), out _), "pitched parabola ribbon must collide");

            // World lifetime is sequential: only one physics world may exist at a time; scene
            // unload completes next frame.
            DisposeWorld(world);
            yield return null;

            // A world created after sources exist must seed proxies for all of them.
            int liveSources = OwnedSources.Count;
            object seededWorld = NewWorld();
            Assert(CountProxyRoots(seededWorld) == liveSources, $"new world must seed {liveSources} live sources, got {CountProxyRoots(seededWorld)}");
            Assert(RayHit(seededWorld, RayDown(RibbonTopWorld(pitchedMeshes)), out _), "seeded world proxy must collide");

            // Renderer path: the visual renderer owns no collision source — creating,
            // toggling, re-applying and disposing it must never register or move proxies.
            // FerrofluidGpuResources cannot load the shader bundle headless, which is the
            // production no-bundle path the renderer tolerates.
            Scene visualScene = SceneManager.CreateScene("menu light visual");
            // Headless: mark the one-shot bundle load attempted so TryGet short-circuits to the
            // production no-bundle path without touching Plugin.Log.
            FieldInfo attempted = Plugin.GetType("ChromaGLS.Settings.FerrofluidGpuResources", true)!
                .GetField("_attemptedLoad", BindingFlags.Static | BindingFlags.NonPublic)!;
            object previousAttempted = attempted.GetValue(null)!;
            attempted.SetValue(null, true);
            try
            {
                // Parked at x=30, far from every seeded source, so a miss is unambiguous.
                object rendererDef = NewDefinition("Floor", .05f);
                Set(rendererDef, "PositionX", 30f);
                object rendererMeshes = CreateMeshes(rendererDef, 0f);
                Vector3 rendererTop = RibbonTopWorld(rendererMeshes);
                object renderer = NewRenderer(visualScene, rendererDef, rendererMeshes);
                OwnedRenderers.Add((IDisposable)renderer);
                GameObject visualRoot = (GameObject)Field(renderer, "_root")!;
                Assert(visualRoot != null, "renderer must create a visual root");
                Assert(visualRoot.scene == visualScene, "visual root stays in the menu scene");
                Assert(visualRoot.GetComponentsInChildren<Collider>(true).Length == 0, "renderer must not create colliders in the visual scene");
                Assert(!RayHit(seededWorld, RayDown(rendererTop), out _), "visual renderer must not register a physics proxy");
                Assert(CountProxyRoots(seededWorld) == liveSources, "renderer creation must not add a proxy");

                // Visibility and geometry applies are visual-only.
                Invoke(renderer, "SetEnabled", true, false);
                Invoke(renderer, "SetEnabled", true, true);
                object shiftedDef = NewDefinition("Floor", .05f);
                Set(shiftedDef, "PositionX", 33f);
                object shiftedMeshes = CreateMeshes(shiftedDef, 0f);
                Invoke(renderer, "Apply", shiftedDef, shiftedMeshes, true);
                Assert(!RayHit(seededWorld, RayDown(RibbonTopWorld(shiftedMeshes)), out _), "applied renderer pose must not register a proxy");
                Invoke(renderer, "Apply", rendererDef, rendererMeshes, true);
                Assert(CountProxyRoots(seededWorld) == liveSources, "renderer visibility/apply must not touch proxies");

                renderer.GetType().GetMethod("Dispose")!.Invoke(renderer, null);
                OwnedRenderers.Remove((IDisposable)renderer);
                Assert(!RayHit(seededWorld, RayDown(rendererTop), out _), "renderer disposal must not leave a proxy behind");
                Assert(CountProxyRoots(seededWorld) == liveSources, "renderer disposal must not remove other proxies");
            }
            finally
            {
                attempted.SetValue(null, previousAttempted);
                SceneManager.UnloadSceneAsync(visualScene);
            }

            // Dispose/recreate must not leave duplicate proxies for the same sources.
            DisposeWorld(seededWorld);
            yield return null;
            int live = OwnedSources.Count;
            object world2 = NewWorld();
            Assert(CountProxyRoots(world2) == live, $"recreated world must re-seed {live} sources once each, got {CountProxyRoots(world2)}");

            // Native bounce + slide on a broad Cube light platform (flat top face) versus the
            // real floor contact material at identical drop distances. The floor reference
            // reuses the same xz with the source disabled so bodies hit the floor material.
            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Owned.Add(floor);
            floor.name = "menu light contact floor";
            floor.transform.localScale = new Vector3(40f, 1f, 40f);
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            MoveToWorld(world2, floor);
            PhysicsMaterial floorMaterial = MaterialFor(true);
            Owned.Add(floorMaterial);
            floor.GetComponent<Collider>().sharedMaterial = floorMaterial;
            PhysicsMaterial bodyMaterial = MaterialFor(false);
            Owned.Add(bodyMaterial);
            PhysicsMaterial sphereMaterial = SphereMaterialFor(bodyMaterial);
            Owned.Add(sphereMaterial);
            Mesh cubeColliderMesh = CubeColliderMesh();
            Owned.Add(cubeColliderMesh);

            object lightDef = NewDefinition("Cube", 1f);
            Set(lightDef, "Size", 6f);
            Set(lightDef, "Depth", .2f);
            object lightMeshes = CreateMeshes(lightDef, 0f);
            object lightSource = NewSource(lightMeshes, true);
            Vector3 lightTop = LightTopWorld(lightMeshes);

            // Isolated contact physics: fidget-accurate collider shapes and material pairs, not
            // the full FerrofluidGrabbable behaviour.
            float[] lightBounce = new float[2];
            float[] lightSlide = new float[2];
            foreach (bool sphere in new[] { true, false })
            {
                int index = sphere ? 0 : 1;
                float support = sphere ? .275f : cubeColliderMesh.bounds.extents.y * .5f;
                lightBounce[index] = Drop(world2, sphere, sphere ? sphereMaterial : bodyMaterial, cubeColliderMesh, lightTop, support);
                lightSlide[index] = Slide(world2, sphere, sphere ? sphereMaterial : bodyMaterial, cubeColliderMesh, lightTop, support);
            }

            Invoke(lightSource, "SetEnabled", false);
            foreach (bool sphere in new[] { true, false })
            {
                int index = sphere ? 0 : 1;
                float support = sphere ? .275f : cubeColliderMesh.bounds.extents.y * .5f;
                Vector3 floorTop = new(lightTop.x, 0f, lightTop.z);
                float floorBounce = Drop(world2, sphere, sphere ? sphereMaterial : bodyMaterial, cubeColliderMesh, floorTop, support);
                float floorSlide = Slide(world2, sphere, sphere ? sphereMaterial : bodyMaterial, cubeColliderMesh, floorTop, support);
                string label = sphere ? "sphere" : "cube";
                if (sphere)
                    Assert(lightBounce[index] > floorBounce + .005f, $"sphere must rebound higher on the light ({lightBounce[index]:F3}) than the floor ({floorBounce:F3})");
                else
                    Assert(lightBounce[index] > floorBounce * 1.5f, $"cube must rebound higher on the light ({lightBounce[index]:F3}) than the floor ({floorBounce:F3})");
                Assert(lightBounce[index] > .08f, $"{label} light rebound {lightBounce[index]:F3} must be a real bounce");
                Assert(lightSlide[index] > floorSlide + .15f, $"{label} must keep more tangential speed on the light ({lightSlide[index]:F2}) than the floor ({floorSlide:F2})");
                Debug.Log($"[FerrofluidMenuLightContactValidation] {label}: bounce light={lightBounce[index]:F3} floor={floorBounce:F3} slide light={lightSlide[index]:F2} floor={floorSlide:F2}");
            }

            ChecksComplete = true;
            yield break;
        }

        private static void CheckSpinningCornerOnLight()
        {
            const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
            object world = NewWorld();
            GameObject floorObject = new("Floor below the menu light") { layer = 3 };
            Owned.Add(floorObject);
            MoveToWorld(world, floorObject);
            floorObject.transform.position = Vector3.down * 0.5f;
            BoxCollider floor = floorObject.AddComponent<BoxCollider>();
            floor.size = new Vector3(12f, 1f, 12f);
            PhysicsMaterial floorMaterial = MaterialFor(true);
            Owned.Add(floorMaterial);
            floor.sharedMaterial = floorMaterial;

            object light = NewDefinition("Cube", 0.02f);
            Set(light, "Size", 6f);
            Set(light, "Depth", 0.2f);
            object meshes = CreateMeshes(light, 0f);
            NewSource(meshes, true);
            Vector3 lightTop = LightTopWorld(meshes);
            if (lightTop.y <= 0.01f)
                throw new InvalidOperationException("The light top must be above the enclosure floor's corner contact range.");

            PhysicsMaterial material = MaterialFor(false);
            Owned.Add(material);
            Type bodyType = Plugin.GetType("ChromaGLS.Settings.FerrofluidGrabbable", true)!;
            Type enclosureType = Plugin.GetType("ChromaGLS.Settings.FerrofluidGrabEnclosure", true)!;
            object enclosure = Activator.CreateInstance(
                enclosureType,
                Instance,
                null,
                new object[] { Vector3.zero, 10f, Vector3.back * 10f, Vector3.forward, 0f },
                null)!;
            object ownership = Activator.CreateInstance(
                Plugin.GetType("ChromaGLS.Settings.FerrofluidGrabOwnership", true)!,
                nonPublic: true)!;

            // The captured cube was leaning 9.75 degrees and spinning about its supporting corner.
            GameObject cube = new("Spinning cube on a light");
            Owned.Add(cube);
            Quaternion rotation = new Quaternion(0.389050f, -0.058248f, 0.809536f, 0.435775f).normalized;
            cube.transform.SetPositionAndRotation(
                lightTop + Vector3.up * 0.395729f,
                rotation);
            cube.transform.localScale = Vector3.one * 0.55f;
            Component grabbable = cube.AddComponent(bodyType);
            Invoke(grabbable, "ConfigurePhysicsWorld", world);
            Invoke(grabbable, "Initialize", enclosure, false, material, ownership);
            Invoke(grabbable, "ConfigureFloorContact", floor);
            Invoke(grabbable, "ConfigureCubeRoundness", 0.48f);
            Rigidbody body = (Rigidbody)bodyType.GetProperty("PhysicsBody", Instance)!.GetValue(grabbable)!;
            Collider collider = (Collider)bodyType.GetProperty("BodyCollider", Instance)!.GetValue(grabbable)!;
            Vector3 initialTravelVelocity = new(0.027385f, 0f, -0.022070f);
            body.linearVelocity = initialTravelVelocity - Vector3.up * 0.001084f;
            body.angularVelocity = new Vector3(15.166740f, -178.005600f, 26.465700f);
            Vector3 start = body.position;
            Physics.SyncTransforms();
            const float dt = .02f;
            const int halfSteps = 10;
            for (int i = 1; i <= halfSteps; i++)
                Invoke(world, "Step", dt, dt, i * dt);

            Vector3 midpoint = body.position;
            for (int i = halfSteps + 1; i <= halfSteps * 2; i++)
                Invoke(world, "Step", dt, dt, i * dt);

            float grip = collider.sharedMaterial.dynamicFriction;
            Vector3 travel = body.position - start;
            Vector3 travelDirection = initialTravelVelocity.normalized;
            float firstHalfDrift = Vector3.Dot(midpoint - start, travelDirection);
            float secondHalfDrift = Vector3.Dot(body.position - midpoint, travelDirection);
            float minimumHalfDrift = 0.5f * initialTravelVelocity.magnitude * halfSteps * dt;
            float spin = body.angularVelocity.magnitude;
            body.position = start;
            body.rotation = rotation;
            body.angularVelocity = Vector3.down * spin;
            Physics.SyncTransforms();
            Invoke(world, "Step", 0.002f, 0.002f, 0.402f);
            float slippingGrip = collider.sharedMaterial.dynamicFriction;
            Debug.Log($"[FerrofluidMenuLightContactValidation] spinning corner on light: aligned grip={grip:F4}, slipping grip={slippingGrip:F4}, forward drift={firstHalfDrift:F4}/{secondHalfDrift:F4} m, spin={spin:F2} rad/s");
            cube.SetActive(false);
            if (Mathf.Abs(grip - 0.005f) >= 0.0001f
                || Mathf.Abs(slippingGrip - 0.04f) >= 0.0001f
                || spin <= 175f
                || firstHalfDrift <= minimumHalfDrift
                || secondHalfDrift <= minimumHalfDrift
                || Mathf.Abs(travel.y) >= 0.004f)
            {
                throw new InvalidOperationException($"The cube must keep drifting and spinning on the light top (aligned grip={grip:F4}, slipping grip={slippingGrip:F4}, forward drift={firstHalfDrift:F4}/{secondHalfDrift:F4} m with a minimum of {minimumHalfDrift:F4} m per half, vertical travel={travel.y:F4} m, spin={spin:F2} rad/s).");
            }
        }

        // Drops the body so its support starts .3 m above the surface and returns the rebound
        // height above the impact point; rotation is left free.
        private static float Drop(object world, bool sphere, PhysicsMaterial material, Mesh cubeMesh, Vector3 surfaceTop, float support)
        {
            Rigidbody rb = NewBody(world, sphere, material, cubeMesh, surfaceTop + Vector3.up * (support + .3f));
            float impactY = float.MaxValue;
            float rebound = 0f;
            bool hit = false;
            const float dt = .02f;
            for (int i = 0; i < 75; i++)
            {
                Simulate(world, dt);
                if (!hit && rb.linearVelocity.y > .1f)
                    hit = true;
                if (!hit)
                    impactY = Mathf.Min(impactY, rb.position.y);
                else
                    rebound = Mathf.Max(rebound, rb.position.y - impactY);
            }

            UnityEngine.Object.DestroyImmediate(rb.gameObject);
            return rebound;
        }

        // Slides the body with its support .001 m above the surface at 2 m/s; rotation is frozen
        // purely to isolate translational contact friction.
        private static float Slide(object world, bool sphere, PhysicsMaterial material, Mesh cubeMesh, Vector3 surfaceTop, float support)
        {
            Rigidbody rb = NewBody(world, sphere, material, cubeMesh, surfaceTop + Vector3.up * (support + .001f));
            rb.freezeRotation = true;
            rb.linearVelocity = Vector3.right * 2f;
            const float dt = .02f;
            for (int i = 0; i < 30; i++)
                Simulate(world, dt);
            float retained = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z).magnitude / 2f;
            UnityEngine.Object.DestroyImmediate(rb.gameObject);
            return retained;
        }

        private static Rigidbody NewBody(object world, bool sphere, PhysicsMaterial material, Mesh cubeMesh, Vector3 center)
        {
            GameObject body = new GameObject(sphere ? "sphere fidget" : "cube fidget");
            Owned.Add(body);
            body.transform.position = center;
            MoveToWorld(world, body);
            Collider collider;
            if (sphere)
            {
                SphereCollider sphereCollider = body.AddComponent<SphereCollider>();
                sphereCollider.radius = .275f;
                collider = sphereCollider;
            }
            else
            {
                MeshCollider mesh = body.AddComponent<MeshCollider>();
                mesh.convex = true;
                mesh.sharedMesh = cubeMesh;
                body.transform.localScale = Vector3.one * .5f;
                collider = mesh;
            }

            collider.sharedMaterial = material;
            Rigidbody rb = body.AddComponent<Rigidbody>();
            rb.mass = .1f;
            return rb;
        }

        private static object NewRenderer(Scene scene, object def, object meshes)
        {
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Editor/MenuLightCompositionReference.shader");
            if (shader == null)
                throw new InvalidOperationException("MenuLightCompositionReference.shader must load for the renderer test");

            Type rendererType = Plugin.GetType("ChromaGLS.Settings.MenuLightRenderer", true)!;
            return Activator.CreateInstance(
                rendererType,
                BindingFlags.Instance | BindingFlags.NonPublic,
                null,
                new object?[] { shader, scene, def, meshes, true },
                null)!;
        }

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

        private static object CreateMeshes(object def, float floor)
        {
            object enclosure = Activator.CreateInstance(
                Plugin.GetType("ChromaGLS.Settings.FerrofluidGrabEnclosure", true)!,
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public,
                null,
                new object[] { Vector3.zero, 100f, new Vector3(0f, 0f, -100f), Vector3.forward, floor },
                null)!;
            object[] arguments = { enclosure, Vector3.zero, Vector3.forward, def, null };
            bool created = (bool)Plugin.GetType("ChromaGLS.Settings.MenuLightGeometry", true)!
                .GetMethod("TryCreate", BindingFlags.Static | BindingFlags.NonPublic)!
                .Invoke(null, arguments)!;
            Assert(created, "TryCreate must produce meshes inside the enclosure");
            return arguments[4]!;
        }

        private static object NewSource(object meshes, bool enabled)
        {
            object source = Activator.CreateInstance(
                SourceType,
                BindingFlags.Instance | BindingFlags.NonPublic,
                null,
                new[] { meshes, enabled },
                null)!;
            OwnedSources.Add((IDisposable)source);
            return source;
        }

        private static object NewWorld()
        {
            object world = Activator.CreateInstance(WorldType, nonPublic: true)!;
            Worlds.Add((IDisposable)world);
            return world;
        }

        private static void DisposeWorld(object world)
        {
            Worlds.Remove((IDisposable)world);
            ((IDisposable)world).Dispose();
        }

        // Only roots whose collider is still live count: deferred Destroy keeps the root object
        // around briefly after source disposal.
        private static int CountProxyRoots(object world)
        {
            int count = 0;
            foreach (GameObject root in WorldScene(world).GetRootGameObjects())
            {
                MeshCollider collider = root.name == "ChromaGLS Menu Light Contact"
                    ? root.GetComponent<MeshCollider>()
                    : null!;
                if (collider != null && collider.enabled && collider.sharedMesh != null)
                    count++;
            }

            return count;
        }

        private static Scene WorldScene(object world)
            => (Scene)WorldType
                .GetProperty("Scene", BindingFlags.Instance | BindingFlags.NonPublic)!
                .GetValue(world)!;

        private static void MoveToWorld(object world, GameObject root)
            => WorldType
                .GetMethod("MoveRootToScene", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(world, new object[] { root });

        private static void Simulate(object world, float dt)
            => WorldScene(world).GetPhysicsScene().Simulate(dt);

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

        // The centroid of the highest-scoring core triangle is guaranteed inside that face, so a
        // vertical ray lands on solid ribbon instead of grazing an edge or the ring hole.
        private static Vector3 RibbonTopWorld(object meshes)
        {
            object core = Field(meshes, "Core");
            Vector3[] vertices = (Vector3[])Field(core, "Vertices")!;
            int[] triangles = (int[])Field(core, "Triangles")!;
            Vector3 best = vertices[0];
            float bestScore = float.MinValue;
            for (int i = 0; i + 2 < triangles.Length; i += 3)
            {
                Vector3 centroid = (vertices[triangles[i]] + vertices[triangles[i + 1]] + vertices[triangles[i + 2]]) / 3f;
                float score = centroid.y * 10f + Mathf.Sqrt((centroid.x * centroid.x) + (centroid.z * centroid.z));
                if (score > bestScore)
                {
                    bestScore = score;
                    best = centroid;
                }
            }

            Vector3 position = (Vector3)Field(meshes, "Position");
            Quaternion rotation = (Quaternion)Field(meshes, "Rotation");
            return position + (rotation * best);
        }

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

        private static PhysicsMaterial MaterialFor(bool floor)
            => (PhysicsMaterial)Plugin.GetType("ChromaGLS.Settings.FerrofluidEnvironmentObjects", true)!
                .GetMethod("CreateContactMaterial", BindingFlags.Static | BindingFlags.NonPublic)!
                .Invoke(null, new object[] { floor })!;

        // Mirrors FerrofluidGrabbable's sphere material: floor-body friction values with
        // SphereRestitution and Maximum bounce combine.
        private static PhysicsMaterial SphereMaterialFor(PhysicsMaterial bodyMaterial)
            => new("ferrofluid sphere")
            {
                dynamicFriction = bodyMaterial.dynamicFriction,
                staticFriction = bodyMaterial.staticFriction,
                frictionCombine = bodyMaterial.frictionCombine,
                bounciness = (float)Plugin.GetType("ChromaGLS.Settings.FerrofluidGrabPhysics", true)!
                    .GetField("SphereRestitution", BindingFlags.Static | BindingFlags.NonPublic)!
                    .GetValue(null)!,
                bounceCombine = PhysicsMaterialCombine.Maximum,
                hideFlags = HideFlags.DontSave,
            };

        private static Mesh CubeColliderMesh()
            => (Mesh)Plugin.GetType("ChromaGLS.Settings.FerrofluidContactGeometry", true)!
                .GetMethod("CreateCubeColliderMesh", BindingFlags.Static | BindingFlags.NonPublic)!
                .Invoke(null, new object[] { .1f })!;

        private static object Field(object instance, string name)
        {
            FieldInfo field = instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (field != null)
                return field.GetValue(instance);
            return instance.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(instance);
        }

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
