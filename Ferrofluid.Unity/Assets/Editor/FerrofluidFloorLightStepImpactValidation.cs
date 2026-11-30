using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ChromaGLS.FerrofluidBundle
{
    // Regression fixture for cube bodies sliding fast and flat into a short Floor light: a low
    // obstacle should pitch the cube forward and carry it over the strip, not reverse it like a
    // full-height wall. Drives the production FerrofluidPhysicsWorld, a real FerrofluidGrabbable,
    // and the production MenuLightCollisionSource proxy path.
    internal static class FerrofluidFloorLightStepImpactValidation
    {
        private const float StripApexZ = -.35f;
        private const float LaunchZ = -1.35f;
        private const int EnclosureLayer = 3;
        private static readonly List<string> Failures = new();
        private static readonly List<string> EngineErrors = new();
        private static readonly List<string> CookingWarnings = new();
        private static readonly List<UnityEngine.Object> Resources = new();
        private static readonly List<IDisposable> Sources = new();
        private static readonly List<IDisposable> Worlds = new();
        private static Assembly Plugin = null!;
        private static string CsvDir = "";
        private static Context Ctx = null!;

        private sealed class Context
        {
            internal Type Grabbable = null!;
            internal Type WorldType = null!;
            internal Type SourceType = null!;
            internal MethodInfo Initialize = null!;
            internal MethodInfo ConfigurePhysicsWorld = null!;
            internal MethodInfo ConfigureFloorContact = null!;
            internal MethodInfo ConfigureContactPhysics = null!;
            internal MethodInfo ConfigureCubeRoundness = null!;
            internal MethodInfo Advance = null!;
            internal FieldInfo BodyField = null!;
            internal FieldInfo GrabShape = null!;
            internal FieldInfo CubeCollider = null!;
            internal FieldInfo ColliderMaterial = null!;
            internal FieldInfo FreeCom = null!;
            internal FieldInfo FreeInertia = null!;
            internal FieldInfo FreeInertiaRotation = null!;
            internal MethodInfo Extent = null!;
            internal MethodInfo Step = null!;
            internal MethodInfo MoveRoot = null!;
            internal PropertyInfo WorldScene = null!;
            internal MethodInfo WorldRaycast = null!;
            internal float Gravity;
            internal float FloorLightHalfWidth;
            internal object Enclosure = null!;
            internal object Ownership = null!;
            internal PhysicsMaterial FloorMaterial = null!;
            internal PhysicsMaterial BodyMaterial = null!;
            internal Collider FloorCollider = null!;
            internal Type Config = null!;
        }

        // Durable recorder on the physics root: captures every collision with the other collider's
        // name plus contact data so the first light-side hit can be identified after the step.
        private sealed class StepRecorder : MonoBehaviour
        {
            internal readonly List<(string collider, Vector3 point, Vector3 normal, Vector3 bodyPos, Vector3 bodyVel, Vector3 bodyAngVel)> Contacts = new();

            private void OnCollisionEnter(Collision collision) => Record(collision);

            private void OnCollisionStay(Collision collision) => Record(collision);

            private void Record(Collision collision)
            {
                Rigidbody rb = GetComponent<Rigidbody>();
                for (int i = 0; i < collision.contactCount; i++)
                {
                    ContactPoint contact = collision.GetContact(i);
                    Contacts.Add((
                        collision.collider.name,
                        contact.point,
                        contact.normal,
                        rb != null ? rb.position : Vector3.zero,
                        rb != null ? rb.linearVelocity : Vector3.zero,
                        rb != null ? rb.angularVelocity : Vector3.zero));
                }
            }
        }

        public static void Run()
            => FerrofluidValidationRunner.Run(typeof(FerrofluidFloorLightStepImpactValidation));

        public static void RunControls()
        {
            Environment.SetEnvironmentVariable("FERROFLUID_STEP_CONTROLS", "1");
            Run();
        }

        public static void RunRebound()
        {
            Environment.SetEnvironmentVariable("FERROFLUID_STEP_REBOUND", "1");
            Run();
        }

        private static IEnumerator RunRuntime()
        {
            Failures.Clear();
            EngineErrors.Clear();
            CookingWarnings.Clear();
            Resources.Clear();
            Sources.Clear();
            Worlds.Clear();
            Application.logMessageReceived += OnLog;
            AppDomain.CurrentDomain.AssemblyResolve += ResolveGameAssembly;
            SimulationMode previousMode = Physics.simulationMode;
            float previousDelta = Time.fixedDeltaTime;
            Physics.simulationMode = SimulationMode.Script;
            try
            {
                string repository = Directory.GetParent(Application.dataPath)!.Parent!.FullName;
                string pluginPath = Environment.GetEnvironmentVariable("FERROFLUID_VALIDATION_PLUGIN")
                    ?? Path.Combine(repository, "ChromaGLS/bin/Release-1.44.1/net48/ChromaGLS.dll");
                CsvDir = Environment.GetEnvironmentVariable("FERROFLUID_VALIDATION_OUTPUT")
                    ?? Path.Combine(Directory.GetParent(repository)!.FullName, "Scratch", "menu-light-step-impact", "validation");
                Directory.CreateDirectory(CsvDir);
                Debug.Log($"[FerrofluidFloorLightStepImpactValidation] dll={pluginPath} csv={CsvDir}");
                Plugin = Assembly.LoadFrom(pluginPath);
                Ctx = new Context
                {
                    Grabbable = Plugin.GetType("ChromaGLS.Settings.FerrofluidGrabbable", true)!,
                    WorldType = Plugin.GetType("ChromaGLS.Settings.FerrofluidPhysicsWorld", true)!,
                    SourceType = Plugin.GetType("ChromaGLS.Settings.MenuLightCollisionSource", true)!,
                };
                Ctx.Initialize = Ctx.Grabbable.GetMethod("Initialize", BindingFlags.Instance | BindingFlags.NonPublic)!;
                Ctx.ConfigurePhysicsWorld = Ctx.Grabbable.GetMethod("ConfigurePhysicsWorld", BindingFlags.Instance | BindingFlags.NonPublic)!;
                Ctx.ConfigureFloorContact = Ctx.Grabbable.GetMethod("ConfigureFloorContact", BindingFlags.Instance | BindingFlags.NonPublic)!;
                Ctx.ConfigureContactPhysics = Ctx.Grabbable.GetMethod("ConfigureContactPhysics", BindingFlags.Instance | BindingFlags.NonPublic)!;
                Ctx.ConfigureCubeRoundness = Ctx.Grabbable.GetMethod("ConfigureCubeRoundness", BindingFlags.Instance | BindingFlags.NonPublic)!;
                Ctx.Advance = Ctx.Grabbable.GetMethod("AdvancePhysics", BindingFlags.Instance | BindingFlags.NonPublic)!;
                Ctx.BodyField = Ctx.Grabbable.GetField("_body", BindingFlags.Instance | BindingFlags.NonPublic)!;
                Ctx.GrabShape = Ctx.Grabbable.GetField("_grabShape", BindingFlags.Instance | BindingFlags.NonPublic)!;
                Ctx.CubeCollider = Ctx.Grabbable.GetField("_cubeCollider", BindingFlags.Instance | BindingFlags.NonPublic)!;
                Ctx.ColliderMaterial = Ctx.Grabbable.GetField("_colliderMaterial", BindingFlags.Instance | BindingFlags.NonPublic)!;
                Ctx.FreeCom = Ctx.Grabbable.GetField("_freeCenterOfMass", BindingFlags.Instance | BindingFlags.NonPublic)!;
                Ctx.FreeInertia = Ctx.Grabbable.GetField("_freeInertiaTensor", BindingFlags.Instance | BindingFlags.NonPublic)!;
                Ctx.FreeInertiaRotation = Ctx.Grabbable.GetField("_freeInertiaRotation", BindingFlags.Instance | BindingFlags.NonPublic)!;
                Type physics = Plugin.GetType("ChromaGLS.Settings.FerrofluidGrabPhysics", true)!;
                Ctx.Extent = physics.GetMethod("EvaluateSupportExtent", BindingFlags.Static | BindingFlags.NonPublic)!;
                Ctx.Step = Ctx.WorldType.GetMethod("Step", BindingFlags.Instance | BindingFlags.NonPublic)!;
                Ctx.MoveRoot = Ctx.WorldType.GetMethod("MoveRootToScene", BindingFlags.Instance | BindingFlags.NonPublic)!;
                Ctx.WorldScene = Ctx.WorldType.GetProperty("Scene", BindingFlags.Instance | BindingFlags.NonPublic)!;
                Ctx.WorldRaycast = Ctx.WorldType.GetMethod("Raycast", BindingFlags.Instance | BindingFlags.NonPublic)!;
                Ctx.Gravity = (float)physics.GetField("GravityMagnitude", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(null)!;
                object floorDefault = Plugin.GetType("ChromaGLS.Settings.ParabolicFloorLightSettings", true)!
                    .GetField("FloorDefault", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)!
                    .GetValue(null)!;
                float widthScale = (float)floorDefault.GetType()
                    .GetField("LightWidthScale", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!
                    .GetValue(floorDefault)!;
                Ctx.FloorLightHalfWidth = .0875f * widthScale;
                Ctx.Config = Plugin.GetType("ChromaGLS.Settings.Config", true)!;
                Type enclosureType = Plugin.GetType("ChromaGLS.Settings.FerrofluidGrabEnclosure", true)!;
                Ctx.Enclosure = enclosureType.GetConstructor(
                    BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public,
                    null,
                    new[] { typeof(Vector3), typeof(float), typeof(Vector3), typeof(Vector3), typeof(float) },
                    null)!
                    .Invoke(new object[] { Vector3.zero, 100f, new Vector3(0f, 0f, -100f), Vector3.forward, 0f });
                Ctx.Ownership = Activator.CreateInstance(Plugin.GetType("ChromaGLS.Settings.FerrofluidGrabOwnership", true)!, nonPublic: true)!;
                Type manager = Plugin.GetType("ChromaGLS.Settings.FerrofluidEnvironmentObjects", true)!;
                MethodInfo factory = manager.GetMethod("CreateContactMaterial", BindingFlags.Static | BindingFlags.NonPublic)!;
                Ctx.FloorMaterial = (PhysicsMaterial)factory.Invoke(null, new object[] { true })!;
                Ctx.BodyMaterial = (PhysicsMaterial)factory.Invoke(null, new object[] { false })!;
                Resources.Add(Ctx.FloorMaterial);
                Resources.Add(Ctx.BodyMaterial);

                object world = NewWorld();
                GameObject floor = new("contact floor");
                Resources.Add(floor);
                floor.layer = EnclosureLayer;
                Mesh floorMesh = (Mesh)manager.GetMethod("CreateFloorContactMesh", BindingFlags.Static | BindingFlags.NonPublic)!
                    .Invoke(null, new object[] { new Vector3(40f, 0f, 40f) })!;
                Resources.Add(floorMesh);
                MeshCollider floorCollider = floor.AddComponent<MeshCollider>();
                floorCollider.sharedMesh = floorMesh;
                floorCollider.sharedMaterial = Ctx.FloorMaterial;
                Ctx.MoveRoot.Invoke(world, new object[] { floor });
                Ctx.FloorCollider = floorCollider;

                if (Environment.GetEnvironmentVariable("FERROFLUID_STEP_CONTROLS") == "1")
                {
                    // Bounded matched controls on the representative case (reported separately).
                    IEnumerator spec = MatchedBaseline(world, .05f, 10f, .02f, speculative: true);
                    while (spec.MoveNext())
                        yield return spec.Current;
                    IEnumerator disc = MatchedBaseline(world, .05f, 10f, .02f, speculative: false);
                    while (disc.MoveNext())
                        yield return disc.Current;
                    IEnumerator fine = RunCase(world, .05f, 10f, .002f, null, null);
                    while (fine.MoveNext())
                        yield return fine.Current;
                    IEnumerator noAssist = RunCase(world, .05f, 10f, .02f, null, false);
                    while (noAssist.MoveNext())
                        yield return noAssist.Current;
                    IEnumerator rr1 = RunCase(world, .05f, 10f, .02f, 1f, null);
                    while (rr1.MoveNext())
                        yield return rr1.Current;
                }
                else if (Environment.GetEnvironmentVariable("FERROFLUID_STEP_REBOUND") == "1")
                {
                    // Repeated-drop rebound comparison on a broad Cube light platform: real
                    // production bodies, .4 m drops, dt 1/180, peak-clearance assertions inside
                    // RunReboundDrop plus the cross-surface softer-cube-light check here.
                    List<float> cubeFloorPeaks = new();
                    List<float> cubeLightPeaks = new();
                    List<float> sphereFloorPeaks = new();
                    List<float> sphereLightPeaks = new();
                    IEnumerator cubeFloor = RunReboundDrop(world, sphere: false, onLight: false, cubeFloorPeaks);
                    while (cubeFloor.MoveNext())
                        yield return cubeFloor.Current;
                    IEnumerator cubeLight = RunReboundDrop(world, sphere: false, onLight: true, cubeLightPeaks);
                    while (cubeLight.MoveNext())
                        yield return cubeLight.Current;
                    IEnumerator sphereFloor = RunReboundDrop(world, sphere: true, onLight: false, sphereFloorPeaks);
                    while (sphereFloor.MoveNext())
                        yield return sphereFloor.Current;
                    IEnumerator sphereLight = RunReboundDrop(world, sphere: true, onLight: true, sphereLightPeaks);
                    while (sphereLight.MoveNext())
                        yield return sphereLight.Current;
                    if (cubeFloorPeaks.Count > 0 && cubeLightPeaks.Count > 0)
                    {
                        Assert(cubeLightPeaks[0] <= cubeFloorPeaks[0],
                            $"cube light first rebound {cubeLightPeaks[0]:F4} must not exceed floor {cubeFloorPeaks[0]:F4}; lights are softer for cubes");
                    }

                    if (sphereFloorPeaks.Count > 0 && sphereLightPeaks.Count > 0)
                        Debug.Log($"[FerrofluidFloorLightStepImpactValidation] sphere first rebounds floor={sphereFloorPeaks[0]:F4} light={sphereLightPeaks[0]:F4} (Maximum combine; no boost required)");

                    // Production sphere sliding flat into short Floor lights; normals recorded as
                    // geometry evidence (low edge expects ny ~.92 / nz ~-.39 for r=.25, h=.02).
                    foreach (float height in new[] { .02f, .05f })
                    {
                        foreach (float speed in new[] { 6f, 10f })
                        {
                            foreach (float sdt in new[] { .02f, 1f / 90f })
                            {
                                IEnumerator sphereCase = RunCase(world, height, speed, sdt, null, null, sphere: true);
                                while (sphereCase.MoveNext())
                                    yield return sphereCase.Current;
                            }
                        }
                    }
                }
                else
                {
                    foreach (float height in new[] { .02f, .05f, .1f })
                    {
                        foreach (float speed in new[] { 6f, 10f })
                        {
                            foreach (float dt in new[] { .02f, 1f / 90f })
                            {
                                IEnumerator stepCase = RunCase(world, height, speed, dt, null, null);
                                while (stepCase.MoveNext())
                                    yield return stepCase.Current;
                            }
                        }
                    }
                }

                if (Failures.Count == 0)
                    Debug.Log("[FerrofluidFloorLightStepImpactValidation] PASS: step-impact cases complete");
            }
            finally
            {
                Application.logMessageReceived -= OnLog;
                AppDomain.CurrentDomain.AssemblyResolve -= ResolveGameAssembly;
                Physics.simulationMode = previousMode;
                Time.fixedDeltaTime = previousDelta;
                foreach (IDisposable source in Sources)
                    source.Dispose();
                foreach (IDisposable w in Worlds)
                    w.Dispose();
                foreach (UnityEngine.Object resource in Resources)
                    if (resource != null)
                        UnityEngine.Object.DestroyImmediate(resource);
                if (CookingWarnings.Count > 0)
                    Failures.Add($"mesh cooking warnings: {string.Join(" | ", CookingWarnings)}");
                if (EngineErrors.Count > 0)
                    Failures.Add($"engine errors during validation: {string.Join(" | ", EngineErrors)}");
                if (Failures.Count > 0)
                    throw new Exception($"{Failures.Count} step-impact checks failed: {string.Join(" | ", Failures)}");
            }
        }

        private static IEnumerator RunCase(object world, float height, float speed, float dt, float? rotationalResistance, bool? floorAssistance, bool sphere = false)
        {
            string label = (sphere ? "sphere-" : "")
                + $"h{height:F2}-v{speed:F0}-dt{dt:F4}"
                + (rotationalResistance.HasValue ? $"-rr{rotationalResistance.Value:F0}" : "")
                + (floorAssistance == false ? "-noassist" : "");
            object source = NewLightSource(height);
            Component component = MakeBody(world, new Vector3(0f, 1f, LaunchZ), rotationalResistance, floorAssistance, sphere);
            Rigidbody rb = (Rigidbody)Ctx.BodyField.GetValue(component)!;
            object shape = Ctx.GrabShape.GetValue(component)!;
            StepRecorder recorder = rb.gameObject.AddComponent<StepRecorder>();

            // Settle at rest on the floor, then reset to the exact flat launch pose.
            float time = 0f;
            for (int i = 0; i < 10; i++)
                StepWorld(world, dt, ref time);
            float support = Support(shape, Quaternion.identity, Vector3.down);
            float forwardExtent = Support(shape, Quaternion.identity, Vector3.forward);
            float exitZ = StripApexZ + Ctx.FloorLightHalfWidth;
            Time.fixedDeltaTime = dt;
            rb.position = new Vector3(0f, support + .001f, LaunchZ);
            rb.rotation = Quaternion.identity;
            rb.linearVelocity = new Vector3(0f, 0f, speed);
            rb.angularVelocity = Vector3.zero;
            Physics.SyncTransforms();

            int steps = Mathf.CeilToInt(.6f / dt);
            int contactStep = -1;
            bool contactIsSide = false;
            float postContactVz = float.NaN;
            float windowPitchOmegaX = 0f;
            float clearedAt = float.NaN;
            float reversalRun = 0f;
            float maxReversalRun = 0f;
            List<string> rows = new() { "step,time,x,y,z,vx,vy,vz,wx,wy,wz,contact" };
            for (int i = 0; i < steps; i++)
            {
                StepWorld(world, dt, ref time);
                if (contactStep < 0)
                {
                    int firstSide = FirstLightContact(recorder, sideOnly: true);
                    int firstAny = FirstLightContact(recorder, sideOnly: false);
                    if (firstSide >= 0 || firstAny >= 0)
                    {
                        contactStep = i;
                        contactIsSide = firstSide >= 0;
                        postContactVz = rb.linearVelocity.z;
                    }
                }

                if (contactStep >= 0)
                {
                    if ((i - contactStep) * dt <= .1f)
                        windowPitchOmegaX = Mathf.Max(windowPitchOmegaX, rb.angularVelocity.x);
                    reversalRun = rb.linearVelocity.z < -.1f ? reversalRun + dt : 0f;
                    maxReversalRun = Mathf.Max(maxReversalRun, reversalRun);
                }

                if (float.IsNaN(clearedAt) && rb.position.z > exitZ + forwardExtent)
                    clearedAt = i * dt;
                rows.Add($"{i},{i * dt:F4},{rb.position.x:F4},{rb.position.y:F4},{rb.position.z:F4},{rb.linearVelocity.x:F3},{rb.linearVelocity.y:F3},{rb.linearVelocity.z:F3},{rb.angularVelocity.x:F3},{rb.angularVelocity.y:F3},{rb.angularVelocity.z:F3},{(contactStep == i ? "first-light" : "")}");
            }

            File.WriteAllText(Path.Combine(CsvDir, $"step-{label}.csv"), string.Join("\n", rows));
            if (contactStep >= 0)
            {
                int firstSide = FirstLightContact(recorder, sideOnly: true);
                int contactIndex = firstSide >= 0 ? firstSide : FirstLightContact(recorder, sideOnly: false);
                var contact = recorder.Contacts[contactIndex];
                Assert(contact.point.y < contact.bodyPos.y, $"{label}: first light contact point {contact.point.y:F3} must be below the cube COM {contact.bodyPos.y:F3}");
                if (contactIsSide && !sphere)
                    Assert(contact.normal.z < -.2f, $"{label}: first side contact normal {contact.normal:F3} must oppose +Z (leading face)");
                else if (!contactIsSide)
                    Debug.Log($"[FerrofluidFloorLightStepImpactValidation] {label}: first light contact was not a leading side hit (n={contact.normal:F3})");
                Assert(postContactVz > -.05f, $"{label}: post-contact forward velocity {postContactVz:F3} must not reverse");
                if (!sphere)
                    Assert(windowPitchOmegaX > 1f, $"{label}: forward pitch omega +X must exceed 1 rad/s within .1s of contact (peak {windowPitchOmegaX:F3})");
                Assert(!float.IsNaN(clearedAt), $"{label}: cube must clear the strip (z>{exitZ + forwardExtent:F3}) within .6s; final z={rb.position.z:F3}");
                Assert(maxReversalRun <= .15f, $"{label}: sustained negative forward velocity {maxReversalRun:F3}s must not exceed .15s");
                Debug.Log($"[FerrofluidFloorLightStepImpactValidation] {label}: mode={rb.collisionDetectionMode} contact@{contactStep * dt:F3}s n={contact.normal:F3} p={contact.point:F3} vz={postContactVz:F3} wxPeak={windowPitchOmegaX:F3} cleared={clearedAt:F3}s reversal={maxReversalRun:F3}s");
            }
            else
            {
                Assert(false, $"{label}: cube never contacted the light proxy (tunneling or miss)");
            }

            DestroyBody(component);
            ((IDisposable)source).Dispose();
            Sources.Remove((IDisposable)source);
            yield return null;
        }

        // Matched plain-PhysX comparison: the clone snapshots every solver-relevant property from
        // a configured production body (collision mode, interpolation, mass, COM/inertia, damping,
        // solver iterations, depenetration, sleep, contact offset, active shared material), then
        // runs natively with manual gravity and no Grabbable custom updates/contact modification.
        private static IEnumerator MatchedBaseline(object world, float height, float speed, float dt, bool speculative)
        {
            string label = $"baseline-{(speculative ? "spec" : "disc")}-h{height:F2}-v{speed:F0}-dt{dt:F4}";
            object source = NewLightSource(height);

            // Reference production body parked far outside the floor span; kept alive through the
            // test so its collider mesh and configured materials stay valid for the clone.
            Component reference = MakeBody(world, new Vector3(0f, 20f, -25f), null, null);
            Rigidbody referenceBody = (Rigidbody)Ctx.BodyField.GetValue(reference)!;
            MeshCollider referenceCollider = (MeshCollider)Ctx.CubeCollider.GetValue(reference)!;
            Ctx.Advance.Invoke(reference, new object[] { .02f, .02f });
            Mesh cubeMesh = referenceCollider.sharedMesh;
            PhysicsMaterial faceMaterial = referenceCollider.sharedMaterial;
            float contactOffset = referenceCollider.contactOffset;
            float mass = referenceBody.mass;
            Vector3 freeCom = (Vector3)Ctx.FreeCom.GetValue(reference)!;
            Vector3 freeInertia = (Vector3)Ctx.FreeInertia.GetValue(reference)!;
            Quaternion freeInertiaRotation = (Quaternion)Ctx.FreeInertiaRotation.GetValue(reference)!;
            object shape = Ctx.GrabShape.GetValue(reference)!;
            float support = Support(shape, Quaternion.identity, Vector3.down);
            float forwardExtent = Support(shape, Quaternion.identity, Vector3.forward);
            float scale = referenceBody.transform.localScale.x;
            CollisionDetectionMode productionMode = referenceBody.collisionDetectionMode;
            RigidbodyInterpolation interpolation = referenceBody.interpolation;
            float maxAngularVelocity = referenceBody.maxAngularVelocity;
            float angularDamping = referenceBody.angularDamping;
            float linearDamping = referenceBody.linearDamping;
            int solverIterations = referenceBody.solverIterations;
            int solverVelocityIterations = referenceBody.solverVelocityIterations;
            float maxDepenetration = referenceBody.maxDepenetrationVelocity;
            float sleepThreshold = referenceBody.sleepThreshold;

            GameObject plain = new("plain physx cube");
            Resources.Add(plain);
            plain.layer = EnclosureLayer;
            plain.transform.position = new Vector3(0f, support + .001f, LaunchZ);
            plain.transform.localScale = Vector3.one * scale;
            Ctx.MoveRoot.Invoke(world, new object[] { plain });
            MeshCollider collider = plain.AddComponent<MeshCollider>();
            collider.convex = true;
            collider.sharedMesh = cubeMesh;
            collider.sharedMaterial = faceMaterial;
            collider.contactOffset = contactOffset;
            Rigidbody rb = plain.AddComponent<Rigidbody>();
            rb.mass = mass;
            rb.centerOfMass = freeCom;
            rb.inertiaTensor = freeInertia;
            rb.inertiaTensorRotation = freeInertiaRotation;
            rb.interpolation = interpolation;
            rb.maxAngularVelocity = maxAngularVelocity;
            rb.angularDamping = angularDamping;
            rb.linearDamping = linearDamping;
            rb.solverIterations = solverIterations;
            rb.solverVelocityIterations = solverVelocityIterations;
            rb.maxDepenetrationVelocity = maxDepenetration;
            rb.sleepThreshold = sleepThreshold;
            rb.useGravity = false;
            rb.collisionDetectionMode = speculative ? CollisionDetectionMode.ContinuousSpeculative : CollisionDetectionMode.Discrete;
            StepRecorder recorder = plain.AddComponent<StepRecorder>();

            rb.linearVelocity = new Vector3(0f, 0f, speed);
            Physics.SyncTransforms();
            Time.fixedDeltaTime = dt;
            float time = 0f;
            int steps = Mathf.CeilToInt(.6f / dt);
            int contactStep = -1;
            float postContactVz = float.NaN;
            float peakOmegaX = 0f;
            float clearedAt = float.NaN;
            float maxReversalRun = 0f;
            float reversalRun = 0f;
            List<string> rows = new() { "step,time,x,y,z,vx,vy,vz,wx,wy,wz,contact" };
            PhysicsScene scene = ((Scene)Ctx.WorldScene.GetValue(world)!).GetPhysicsScene();
            for (int i = 0; i < steps; i++)
            {
                time += dt;
                rb.AddForce(Vector3.down * Ctx.Gravity, ForceMode.Acceleration);
                scene.Simulate(dt);
                if (contactStep < 0)
                {
                    int firstSide = FirstLightContact(recorder, sideOnly: true);
                    int firstAny = FirstLightContact(recorder, sideOnly: false);
                    if (firstSide >= 0 || firstAny >= 0)
                    {
                        contactStep = i;
                        postContactVz = rb.linearVelocity.z;
                    }
                }

                if (contactStep >= 0)
                {
                    peakOmegaX = Mathf.Max(peakOmegaX, rb.angularVelocity.x);
                    reversalRun = rb.linearVelocity.z < -.1f ? reversalRun + dt : 0f;
                    maxReversalRun = Mathf.Max(maxReversalRun, reversalRun);
                }

                if (float.IsNaN(clearedAt) && rb.position.z > StripApexZ + Ctx.FloorLightHalfWidth + forwardExtent)
                    clearedAt = i * dt;
                rows.Add($"{i},{i * dt:F4},{rb.position.x:F4},{rb.position.y:F4},{rb.position.z:F4},{rb.linearVelocity.x:F3},{rb.linearVelocity.y:F3},{rb.linearVelocity.z:F3},{rb.angularVelocity.x:F3},{rb.angularVelocity.y:F3},{rb.angularVelocity.z:F3},{(contactStep == i ? "first-light" : "")}");
            }

            File.WriteAllText(Path.Combine(CsvDir, $"step-{label}.csv"), string.Join("\n", rows));
            int sideIndex = FirstLightContact(recorder, sideOnly: true);
            int anyIndex = FirstLightContact(recorder, sideOnly: false);
            int contactIndex = sideIndex >= 0 ? sideIndex : anyIndex;
            string contact = contactIndex >= 0
                ? $"n={recorder.Contacts[contactIndex].normal:F3} p={recorder.Contacts[contactIndex].point:F3}{(sideIndex < 0 ? " top-only" : "")}"
                : "no contact";
            Debug.Log($"[FerrofluidFloorLightStepImpactValidation] {label}: productionMode={productionMode} material={faceMaterial.name} {contact} vz={postContactVz:F3} wxPeak={peakOmegaX:F3} cleared={clearedAt:F3}s reversal={maxReversalRun:F3}s (comparison only)");
            ((IDisposable)source).Dispose();
            Sources.Remove((IDisposable)source);
            UnityEngine.Object.DestroyImmediate(plain);
            Resources.Remove(plain);
            DestroyBody(reference);
            yield return null;
        }

        // Repeated .4 m drop onto a broad Cube light platform (or the floor at the same XZ with the
        // source disabled). Counts COM-clearance apexes after the first real contact; quiet-contact
        // jitter peaks (< .01 m height and |vy| < .1) are ignored.
        private static IEnumerator RunReboundDrop(object world, bool sphere, bool onLight, List<float> peaks)
        {
            string label = $"rebound-{(sphere ? "sphere" : "cube")}-{(onLight ? "light" : "floor")}";
            object source = NewPlatformSource();
            if (!onLight)
            {
                Ctx.SourceType.GetMethod("SetEnabled", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .Invoke(source, new object[] { false });
            }

            float surfaceY = onLight ? 7f : 0f; // Cube Size 6 at anchor height 1 -> top y = 7.
            Component component = MakeBody(world, new Vector3(0f, 1f, 0f), null, null, sphere);
            Rigidbody rb = (Rigidbody)Ctx.BodyField.GetValue(component)!;
            object shape = Ctx.GrabShape.GetValue(component)!;
            StepRecorder recorder = rb.gameObject.AddComponent<StepRecorder>();
            float launchSupport = Support(shape, Quaternion.identity, Vector3.down);
            rb.position = new Vector3(0f, surfaceY + launchSupport + .4f, 0f);
            rb.rotation = Quaternion.identity;
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            Physics.SyncTransforms();
            const float dt = 1f / 180f;
            Time.fixedDeltaTime = dt;
            float time = 0f;
            int steps = Mathf.CeilToInt(4f / dt);
            bool contacted = false;
            float previousVy = 0f;
            Vector3 inertia = rb.inertiaTensor;
            List<string> rows = new() { "step,time,y,support,clearance,vy,energy,contact,peak" };
            for (int i = 0; i < steps && peaks.Count < 3; i++)
            {
                StepWorld(world, dt, ref time);
                if (!contacted && recorder.Contacts.Count > 0)
                    contacted = true;
                float support = Support(shape, rb.rotation, Vector3.down);
                float clearance = rb.position.y - support - surfaceY;
                bool peak = contacted
                    && previousVy > 0f
                    && rb.linearVelocity.y <= 0f
                    && !(clearance < .01f && Mathf.Abs(rb.linearVelocity.y) < .1f);
                if (peak)
                    peaks.Add(clearance);
                previousVy = rb.linearVelocity.y;
                Vector3 localSpin = Quaternion.Inverse(rb.rotation * rb.inertiaTensorRotation) * rb.angularVelocity;
                float comHeight = rb.worldCenterOfMass.y - surfaceY;
                float energy = rb.mass * ((Ctx.Gravity * comHeight) + (.5f * rb.linearVelocity.sqrMagnitude))
                    + (.5f * ((inertia.x * localSpin.x * localSpin.x)
                        + (inertia.y * localSpin.y * localSpin.y)
                        + (inertia.z * localSpin.z * localSpin.z)));
                rows.Add($"{i},{i * dt:F4},{rb.position.y:F4},{support:F4},{clearance:F4},{rb.linearVelocity.y:F3},{energy:F3},{(contacted ? "contacted" : "")},{(peak ? "peak" : "")}");
            }

            File.WriteAllText(Path.Combine(CsvDir, $"step-{label}.csv"), string.Join("\n", rows));
            Debug.Log($"[FerrofluidFloorLightStepImpactValidation] {label}: mode={rb.collisionDetectionMode} peaks=[{string.Join(",", peaks.Select(p => p.ToString("F4")))}]");
            Assert(contacted, $"{label}: body must contact the surface");
            if (peaks.Count == 0)
            {
                Assert(false, $"{label}: no rebound peak recorded");
            }
            else
            {
                const float launchClearance = .4f;
                Assert(peaks.Max() <= launchClearance + .005f,
                    $"{label}: max bounce clearance {peaks.Max():F4} exceeds launch clearance {launchClearance + .005f:F4}");
                for (int i = 1; i < peaks.Count; i++)
                    Assert(peaks[i] <= peaks[i - 1] + .005f,
                        $"{label}: peak {i} {peaks[i]:F4} exceeds previous {peaks[i - 1]:F4} - bouncing must not grow");
                Assert(peaks[0] <= (launchClearance * .9f) + .005f,
                    $"{label}: first rebound clearance {peaks[0]:F4} must stay below {(launchClearance * .9f) + .005f:F4}");
            }

            DestroyBody(component);
            ((IDisposable)source).Dispose();
            Sources.Remove((IDisposable)source);
            yield return null;
        }

        private static object NewPlatformSource()
        {
            object config = Activator.CreateInstance(Ctx.Config, nonPublic: true)!;
            object store = Activator.CreateInstance(
                Plugin.GetType("ChromaGLS.Settings.MenuLightStore", true)!,
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public,
                null,
                new[] { config },
                null)!;
            object def = store.GetType()
                .GetMethod("CreateDefault", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(store, new object[] { Enum.Parse(Plugin.GetType("ChromaGLS.Settings.MenuLightType", true)!, "Cube") })!;
            def.GetType().GetProperty("Size")!.SetValue(def, 6f);
            def.GetType().GetProperty("Height")!.SetValue(def, 1f);
            def.GetType().GetProperty("Depth")!.SetValue(def, .2f);
            object[] arguments = { Ctx.Enclosure, Vector3.zero, Vector3.forward, def, null };
            bool created = (bool)Plugin.GetType("ChromaGLS.Settings.MenuLightGeometry", true)!
                .GetMethod("TryCreate", BindingFlags.Static | BindingFlags.NonPublic)!
                .Invoke(null, arguments)!;
            Assert(created, "TryCreate must produce Cube platform meshes");
            object source = Activator.CreateInstance(
                Ctx.SourceType,
                BindingFlags.Instance | BindingFlags.NonPublic,
                null,
                new[] { arguments[4], true },
                null)!;
            Sources.Add((IDisposable)source);
            return source;
        }

        private static Component MakeBody(object world, Vector3 position, float? rotationalResistance, bool? floorAssistance, bool sphere = false)
        {
            GameObject root = new(sphere ? "step impact sphere" : "step impact cube");
            Resources.Add(root);
            root.transform.position = position;
            root.transform.rotation = Quaternion.identity;
            root.transform.localScale = Vector3.one * .5f;
            Component component = root.AddComponent(Ctx.Grabbable);
            Ctx.ConfigurePhysicsWorld.Invoke(component, new[] { world });
            Ctx.Initialize.Invoke(component, new object[] { Ctx.Enclosure, sphere, Ctx.BodyMaterial, Ctx.Ownership });
            Ctx.ConfigureFloorContact.Invoke(component, new object[] { Ctx.FloorCollider });
            object config = Activator.CreateInstance(Ctx.Config, nonPublic: true)!;
            if (rotationalResistance.HasValue)
                Ctx.Config.GetProperty("FerrofluidCubeImpactRotationalResistance")!.SetValue(config, rotationalResistance.Value);
            if (floorAssistance.HasValue)
                Ctx.Config.GetProperty("FerrofluidFloorAssistanceEnabled")!.SetValue(config, floorAssistance.Value);
            Ctx.ConfigureContactPhysics.Invoke(component, new[] { config });
            if (!sphere)
            {
                object authoredDefault = Activator.CreateInstance(Ctx.Config, nonPublic: true)!;
                Ctx.ConfigureCubeRoundness.Invoke(
                    component,
                    new object[] { (float)Ctx.Config.GetProperty("FerrofluidCubeRoundness")!.GetValue(authoredDefault)! });
            }

            return component;
        }

        private static void DestroyBody(Component component)
        {
            Rigidbody rb = (Rigidbody)Ctx.BodyField.GetValue(component)!;
            GameObject physicsRoot = rb != null ? rb.gameObject : null!;
            Resources.Remove(component.gameObject);
            UnityEngine.Object.DestroyImmediate(component.gameObject);
            if (physicsRoot != null)
                UnityEngine.Object.DestroyImmediate(physicsRoot);
        }

        private static object NewLightSource(float height)
        {
            object config = Activator.CreateInstance(Ctx.Config, nonPublic: true)!;
            object store = Activator.CreateInstance(
                Plugin.GetType("ChromaGLS.Settings.MenuLightStore", true)!,
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public,
                null,
                new[] { config },
                null)!;
            object def = store.GetType()
                .GetMethod("CreateDefault", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(store, new object[] { Enum.Parse(Plugin.GetType("ChromaGLS.Settings.MenuLightType", true)!, "Floor") })!;
            def.GetType().GetProperty("Height")!.SetValue(def, height);
            def.GetType().GetProperty("EndLength")!.SetValue(def, 2f);
            object[] arguments = { Ctx.Enclosure, Vector3.zero, Vector3.forward, def, null };
            bool created = (bool)Plugin.GetType("ChromaGLS.Settings.MenuLightGeometry", true)!
                .GetMethod("TryCreate", BindingFlags.Static | BindingFlags.NonPublic)!
                .Invoke(null, arguments)!;
            Assert(created, $"TryCreate must produce Floor meshes at height {height}");
            object source = Activator.CreateInstance(
                Ctx.SourceType,
                BindingFlags.Instance | BindingFlags.NonPublic,
                null,
                new[] { arguments[4], true },
                null)!;
            Sources.Add((IDisposable)source);
            return source;
        }

        private static object NewWorld()
        {
            object world = Activator.CreateInstance(Ctx.WorldType, nonPublic: true)!;
            Worlds.Add((IDisposable)world);
            return world;
        }

        private static void StepWorld(object world, float dt, ref float time)
        {
            time += dt;
            Ctx.Step.Invoke(world, new object[] { dt, dt, time });
        }

        private static float Support(object shape, Quaternion rotation, Vector3 direction)
            => (float)Ctx.Extent.Invoke(null, new object[] { shape, rotation, direction })!;

        private static int FirstLightContact(StepRecorder recorder, bool sideOnly)
        {
            for (int i = 0; i < recorder.Contacts.Count; i++)
            {
                if (recorder.Contacts[i].collider == "ChromaGLS Menu Light Contact"
                    && (!sideOnly || recorder.Contacts[i].normal.z < -.2f))
                    return i;
            }

            return -1;
        }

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
