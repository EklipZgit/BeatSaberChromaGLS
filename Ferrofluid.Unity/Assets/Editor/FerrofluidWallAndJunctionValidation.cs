using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ChromaGLS.FerrofluidBundle
{
    // PhysX regression coverage for exact enclosure-wall normals, ribbon seam cleanup, and the
    // floor-light/floor/wall junction using the production world, bodies, wall, and light proxies.
    // Wall bounce coverage also exercises sub-native-threshold rebounds, multi-bounce chords, and configurable smooth locking.
    internal static class FerrofluidWallAndJunctionValidation
    {
        private const int EnclosureLayer = 3;
        private const float BodySize = .5f;
        private const float SupportRadius = BodySize * .5f;
        private const float EnclosureRadius = 3f;
        private static readonly List<string> Failures = new();
        private static readonly List<string> EngineErrors = new();
        private static readonly List<Object> Resources = new();
        private static readonly List<IDisposable> Sources = new();
        private static readonly List<IDisposable> Worlds = new();
        private static Assembly Plugin = null!;
        private static string OutputDir = string.Empty;
        private static Context Ctx = null!;

        private sealed class Context
        {
            internal Type Grabbable = null!;
            internal Type WorldType = null!;
            internal Type SourceType = null!;
            internal Type Config = null!;
            internal MethodInfo Initialize = null!;
            internal MethodInfo ConfigurePhysicsWorld = null!;
            internal MethodInfo ConfigureFloorContact = null!;
            internal MethodInfo ConfigureContactPhysics = null!;
            internal MethodInfo ConfigureCubeRoundness = null!;
            internal MethodInfo Step = null!;
            internal MethodInfo MoveRoot = null!;
            internal MethodInfo Extent = null!;
            internal FieldInfo BodyField = null!;
            internal FieldInfo GrabShape = null!;
            internal object Enclosure = null!;
            internal object Ownership = null!;
            internal PhysicsMaterial FloorMaterial = null!;
            internal PhysicsMaterial BodyMaterial = null!;
            internal float Gravity;
        }

        private sealed class RibbonGeometry
        {
            internal Vector3 Position;
            internal Quaternion Rotation = Quaternion.identity;
            internal Quaternion InverseRotation = Quaternion.identity;
            internal float CurveCoefficient;
            internal float LeftExtent;
            internal float RightExtent;
        }

        private readonly struct RecordedContact
        {
            internal readonly string Collider;
            internal readonly Vector3 Point;
            internal readonly Vector3 Normal;
            internal readonly Vector3 Impulse;

            internal RecordedContact(string collider, Vector3 point, Vector3 normal, Vector3 impulse)
            {
                Collider = collider;
                Point = point;
                Normal = normal;
                Impulse = impulse;
            }
        }

        private sealed class ContactRecorder : MonoBehaviour
        {
            internal readonly List<RecordedContact> Contacts = new();

            private void OnCollisionEnter(Collision collision)
                => Record(collision);

            private void OnCollisionStay(Collision collision)
                => Record(collision);

            private void Record(Collision collision)
            {
                for (int i = 0; i < collision.contactCount; i++)
                {
                    ContactPoint contact = collision.GetContact(i);
                    Contacts.Add(new RecordedContact(collision.collider.name, contact.point, contact.normal, contact.impulse));
                }
            }
        }

        public static void Run()
            => FerrofluidValidationRunner.Run(typeof(FerrofluidWallAndJunctionValidation));

        private static IEnumerator RunRuntime()
        {
            Failures.Clear();
            EngineErrors.Clear();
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
                InitializeContext();
                object world = NewWorld();
                Collider floor = CreateFloor(world, "wall junction validation floor");
                RibbonGeometry ribbon = CreateFloorLightSource();
                foreach (float dt in new[] { .02f, 1f / 90f })
                {
                    foreach (float angle in new[] { 15f, 20f, 30f })
                    {
                        foreach (float speed in new[] { 10f, 25f })
                        {
                            RunWallReflectionCase(world, floor, true, angle, speed, dt);
                            RunWallReflectionCase(world, floor, false, angle, speed, dt);
                        }
                    }

                    foreach (bool sphere in new[] { true, false })
                    {
                        RunSubThresholdWallBounceCase(world, floor, sphere, 4f, 15f, dt);
                        RunSubThresholdWallBounceCase(world, floor, sphere, 6f, 15f, dt);
                        RunSubThresholdWallBounceCase(world, floor, sphere, 5f, 10f, dt);
                        RunSubThresholdWallBounceCase(world, floor, sphere, .5f, 90f, dt);
                    }

                    RunMultiBounceChordSequence(world, floor, true, 10f, 20f, dt);
                    RunMultiBounceChordSequence(world, floor, true, 5f, 15f, dt);
                    RunMultiBounceChordSequence(world, floor, false, 6f, 20f, dt);
                    RunWallLockCase(world, floor, true, 1.5f, 2f, dt, "default-lock");
                    RunWallLockCase(world, floor, false, 1.5f, 2f, dt, "default-lock");
                    RunWallLockCase(world, floor, true, 10f, 12f, dt, "configured-lock");
                }

                RunRollingSphereWallBite(world, floor, .02f);
                RunRollingSphereWallBite(world, floor, 1f / 90f);
                RunSpinningCubeWallCase(world, floor, .02f);
                RunSpinningCubeWallCase(world, floor, 1f / 90f);

                foreach (float dt in new[] { .02f, 1f / 90f })
                {
                    foreach (float downwardAngle in new[] { 20f, 30f, 40f })
                    {
                        RunJunctionCase(world, floor, ribbon, true, downwardAngle, 25f, dt, true);
                        RunJunctionCase(world, floor, ribbon, false, downwardAngle, 25f, dt, true);
                        RunJunctionCase(world, floor, ribbon, true, downwardAngle, 15f, dt, false);
                        RunJunctionCase(world, floor, ribbon, false, downwardAngle, 15f, dt, false);
                    }
                }

                Vector3 ribbonWallIntersection = EvaluateRibbonWallIntersection(ribbon);
                foreach (float dt in new[] { .02f, 1f / 90f })
                {
                    RunDiagonalJunctionCase(world, floor, ribbon, true, dt, ribbonWallIntersection);
                    RunDiagonalJunctionCase(world, floor, ribbon, false, dt, ribbonWallIntersection);
                }

                if (Failures.Count == 0)
                    Debug.Log("[FerrofluidWallAndJunctionValidation] PASS: wall reflection, rolling, spin, ribbon, and junction checks complete");
            }
            finally
            {
                Application.logMessageReceived -= OnLog;
                AppDomain.CurrentDomain.AssemblyResolve -= ResolveGameAssembly;
                Physics.simulationMode = previousMode;
                Time.fixedDeltaTime = previousDelta;
                foreach (IDisposable source in Sources)
                    source.Dispose();
                foreach (IDisposable world in Worlds)
                    world.Dispose();
                foreach (Object resource in Resources)
                {
                    if (resource != null)
                        Object.DestroyImmediate(resource);
                }

                if (EngineErrors.Count > 0)
                    Failures.Add($"engine errors during validation: {string.Join(" | ", EngineErrors)}");
                if (Failures.Count > 0)
                    throw new Exception($"{Failures.Count} wall/junction checks failed: {string.Join(" | ", Failures)}");
            }

            yield break;
        }

        private static void InitializeContext()
        {
            string repository = Directory.GetParent(Application.dataPath)!.Parent!.FullName;
            string pluginPath = Environment.GetEnvironmentVariable("FERROFLUID_VALIDATION_PLUGIN")
                ?? Path.Combine(repository, "ChromaGLS/bin/Release-1.44.1/net48/ChromaGLS.dll");
            OutputDir = Environment.GetEnvironmentVariable("FERROFLUID_VALIDATION_OUTPUT")
                ?? Path.Combine(Directory.GetParent(repository)!.FullName, "Scratch", "ferro-wall-bounce-validation");
            Directory.CreateDirectory(OutputDir);
            Debug.Log($"[FerrofluidWallAndJunctionValidation] dll={pluginPath} output={OutputDir}");
            Plugin = Assembly.LoadFrom(pluginPath);
            Ctx = new Context
            {
                Grabbable = Plugin.GetType("ChromaGLS.Settings.FerrofluidGrabbable", true)!,
                WorldType = Plugin.GetType("ChromaGLS.Settings.FerrofluidPhysicsWorld", true)!,
                SourceType = Plugin.GetType("ChromaGLS.Settings.MenuLightCollisionSource", true)!,
                Config = Plugin.GetType("ChromaGLS.Settings.Config", true)!,
            };
            Ctx.Initialize = Ctx.Grabbable.GetMethod("Initialize", BindingFlags.Instance | BindingFlags.NonPublic)!;
            Ctx.ConfigurePhysicsWorld = Ctx.Grabbable.GetMethod("ConfigurePhysicsWorld", BindingFlags.Instance | BindingFlags.NonPublic)!;
            Ctx.ConfigureFloorContact = Ctx.Grabbable.GetMethod("ConfigureFloorContact", BindingFlags.Instance | BindingFlags.NonPublic)!;
            Ctx.ConfigureContactPhysics = Ctx.Grabbable.GetMethod("ConfigureContactPhysics", BindingFlags.Instance | BindingFlags.NonPublic)!;
            Ctx.ConfigureCubeRoundness = Ctx.Grabbable.GetMethod("ConfigureCubeRoundness", BindingFlags.Instance | BindingFlags.NonPublic)!;
            Ctx.Step = Ctx.WorldType.GetMethod("Step", BindingFlags.Instance | BindingFlags.NonPublic)!;
            Ctx.MoveRoot = Ctx.WorldType.GetMethod("MoveRootToScene", BindingFlags.Instance | BindingFlags.NonPublic)!;
            Ctx.BodyField = Ctx.Grabbable.GetField("_body", BindingFlags.Instance | BindingFlags.NonPublic)!;
            Ctx.GrabShape = Ctx.Grabbable.GetField("_grabShape", BindingFlags.Instance | BindingFlags.NonPublic)!;
            Type physics = Plugin.GetType("ChromaGLS.Settings.FerrofluidGrabPhysics", true)!;
            Ctx.Extent = physics.GetMethod("EvaluateSupportExtent", BindingFlags.Static | BindingFlags.NonPublic)!;
            Ctx.Gravity = (float)physics.GetField("GravityMagnitude", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(null)!;
            Type enclosureType = Plugin.GetType("ChromaGLS.Settings.FerrofluidGrabEnclosure", true)!;
            Ctx.Enclosure = enclosureType.GetConstructor(
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public,
                null,
                new[] { typeof(Vector3), typeof(float), typeof(Vector3), typeof(Vector3), typeof(float) },
                null)!
                .Invoke(new object[] { Vector3.zero, EnclosureRadius, new Vector3(0f, 0f, -EnclosureRadius), Vector3.forward, 0f });
            Ctx.Ownership = Activator.CreateInstance(Plugin.GetType("ChromaGLS.Settings.FerrofluidGrabOwnership", true)!, nonPublic: true)!;
            Type manager = Plugin.GetType("ChromaGLS.Settings.FerrofluidEnvironmentObjects", true)!;
            MethodInfo factory = manager.GetMethod("CreateContactMaterial", BindingFlags.Static | BindingFlags.NonPublic)!;
            Ctx.FloorMaterial = (PhysicsMaterial)factory.Invoke(null, new object[] { true })!;
            Ctx.BodyMaterial = (PhysicsMaterial)factory.Invoke(null, new object[] { false })!;
            Resources.Add(Ctx.FloorMaterial);
            Resources.Add(Ctx.BodyMaterial);
        }

        private static object NewWorld()
        {
            object world = Activator.CreateInstance(Ctx.WorldType, nonPublic: true)!;
            Worlds.Add((IDisposable)world);
            return world;
        }

        private static Collider CreateFloor(object world, string name)
        {
            Type manager = Plugin.GetType("ChromaGLS.Settings.FerrofluidEnvironmentObjects", true)!;
            GameObject floor = new(name)
            {
                layer = EnclosureLayer,
            };
            Resources.Add(floor);
            Mesh floorMesh = (Mesh)manager.GetMethod("CreateFloorContactMesh", BindingFlags.Static | BindingFlags.NonPublic)!
                .Invoke(null, new object[] { new Vector3(8f, 0f, 8f) })!;
            Resources.Add(floorMesh);
            MeshCollider collider = floor.AddComponent<MeshCollider>();
            collider.sharedMesh = floorMesh;
            collider.sharedMaterial = Ctx.FloorMaterial;
            Ctx.MoveRoot.Invoke(world, new object[] { floor });
            return collider;
        }

        private static RibbonGeometry CreateFloorLightSource()
        {
            object config = Activator.CreateInstance(Ctx.Config, nonPublic: true)!;
            object store = Activator.CreateInstance(
                Plugin.GetType("ChromaGLS.Settings.MenuLightStore", true)!,
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public,
                null,
                new[] { config },
                null)!;
            object definition = store.GetType()
                .GetMethod("CreateDefault", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(store, new object[] { Enum.Parse(Plugin.GetType("ChromaGLS.Settings.MenuLightType", true)!, "Floor") })!;
            definition.GetType().GetProperty("Height")!.SetValue(definition, .02f);
            definition.GetType().GetProperty("EndLength")!.SetValue(definition, 0f);
            object[] arguments = { Ctx.Enclosure, Vector3.zero, Vector3.forward, definition, null };
            bool created = (bool)Plugin.GetType("ChromaGLS.Settings.MenuLightGeometry", true)!
                .GetMethod("TryCreate", BindingFlags.Static | BindingFlags.NonPublic)!
                .Invoke(null, arguments)!;
            Assert(created, "TryCreate must produce the Floor light meshes");
            object meshes = arguments[4]!;
            object source = Activator.CreateInstance(
                Ctx.SourceType,
                BindingFlags.Instance | BindingFlags.NonPublic,
                null,
                new[] { meshes, true },
                null)!;
            Sources.Add((IDisposable)source);

            Type meshesType = meshes.GetType();
            object profile = meshesType.GetField("RibbonProfile", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(meshes)!;
            Type profileType = profile.GetType();
            Quaternion rotation = (Quaternion)meshesType.GetField("Rotation", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(meshes)!;
            return new RibbonGeometry
            {
                Position = (Vector3)meshesType.GetField("Position", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(meshes)!,
                Rotation = rotation,
                InverseRotation = Quaternion.Inverse(rotation),
                CurveCoefficient = (float)profileType.GetField("CurveCoefficient", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(profile)!,
                LeftExtent = (float)profileType.GetField("LeftExtent", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(profile)!,
                RightExtent = (float)profileType.GetField("RightExtent", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(profile)!,
            };
        }

        private static Component MakeBody(object world, Collider floor, bool sphere, Vector3 position)
        {
            GameObject root = new(sphere ? "wall validation sphere" : "wall validation cube");
            Resources.Add(root);
            root.transform.position = position;
            root.transform.rotation = Quaternion.identity;
            root.transform.localScale = Vector3.one * BodySize;
            Component component = root.AddComponent(Ctx.Grabbable);
            Ctx.ConfigurePhysicsWorld.Invoke(component, new[] { world });
            Ctx.Initialize.Invoke(component, new object[] { Ctx.Enclosure, sphere, Ctx.BodyMaterial, Ctx.Ownership });
            Ctx.ConfigureFloorContact.Invoke(component, new object[] { floor });
            object config = Activator.CreateInstance(Ctx.Config, nonPublic: true)!;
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

        private static void RunWallReflectionCase(object world, Collider floor, bool sphere, float angleDegrees, float speed, float dt)
        {
            string label = $"wall-{(sphere ? "sphere" : "cube")}-a{angleDegrees:0}-v{speed:0}-dt{dt:0.0000}";
            float angle = angleDegrees * Mathf.Deg2Rad;
            Vector3 start = new(EnclosureRadius - SupportRadius - .12f, 1.1f, -.12f / Mathf.Tan(angle));
            Component component = MakeBody(world, floor, sphere, start);
            if (!sphere)
                Ctx.ConfigureCubeRoundness.Invoke(component, new object[] { 0f });
            Rigidbody body = (Rigidbody)Ctx.BodyField.GetValue(component)!;
            ContactRecorder recorder = body.gameObject.AddComponent<ContactRecorder>();
            body.position = start;
            body.rotation = Quaternion.identity;
            body.linearVelocity = new Vector3(speed * Mathf.Sin(angle), 0f, speed * Mathf.Cos(angle));
            body.angularVelocity = Vector3.zero;
            Physics.SyncTransforms();
            Time.fixedDeltaTime = dt;

            float time = 0f;
            int impactStep = -1;
            bool postCaptured = false;
            int responseSteps = 0;
            Vector3 preImpact = Vector3.zero;
            Vector3 postImpact = Vector3.zero;
            RecordedContact impact = default;
            float maximumRadial = 0f;
            int steps = Mathf.CeilToInt(.25f / dt);
            for (int step = 0; step < steps; step++)
            {
                Vector3 previousVelocity = body.linearVelocity;
                StepWorld(world, dt, ref time);
                Vector3 flat = body.position;
                flat.y = 0f;
                maximumRadial = Mathf.Max(maximumRadial, flat.magnitude);
                Vector3 outward = new Vector3(body.position.x, 0f, body.position.z).normalized;
                float preOutwardSpeed = Vector3.Dot(previousVelocity, outward);
                float postOutwardSpeed = Vector3.Dot(body.linearVelocity, outward);
                if (impactStep < 0)
                {
                    int wallIndex = FirstActiveContact(recorder, "ChromaGLS Ferrofluid Walls");
                    if (wallIndex >= 0 && postOutwardSpeed < preOutwardSpeed - .05f)
                    {
                        impactStep = step;
                        preImpact = previousVelocity;
                        impact = recorder.Contacts[wallIndex];
                    }
                }

                if (impactStep >= 0 && !postCaptured && postOutwardSpeed < 0f)
                {
                    postImpact = body.linearVelocity;
                    postCaptured = true;
                    responseSteps = (step - impactStep) + 1;
                }
            }

            Assert(impactStep >= 0 && postCaptured, $"{label}: body must reach the cylinder wall");
            if (impactStep >= 0 && postCaptured)
            {
                Vector3 expectedNormal = -new Vector3(impact.Point.x, 0f, impact.Point.z).normalized;
                Vector3 horizontalNormal = new(impact.Normal.x, 0f, impact.Normal.z);
                float normalDegrees = horizontalNormal.sqrMagnitude > 0f
                    ? Vector3.Angle(horizontalNormal.normalized, expectedNormal)
                    : 180f;
                Vector3 tangent = Vector3.Cross(Vector3.up, expectedNormal).normalized;
                float preTangent = Vector3.Dot(preImpact, tangent);
                float postTangent = Vector3.Dot(postImpact, tangent);
                float expectedVertical = preImpact.y - (Ctx.Gravity * responseSteps * dt);
                Assert(normalDegrees <= .01f, $"{label}: wall normal error {normalDegrees:F5}deg must be zero");
                Assert(Mathf.Abs(impact.Normal.y) <= .0001f, $"{label}: wall normal vertical component {impact.Normal.y:F6} must be zero");
                Assert(Mathf.Sign(postTangent) == Mathf.Sign(preTangent)
                    && Mathf.Abs(postTangent - preTangent) <= Mathf.Max(.5f, Mathf.Abs(preTangent) * .2f),
                    $"{label}: tangential speed {preTangent:F3}->{postTangent:F3} must be preserved");
                float verticalTolerance = .08f;
                if (!sphere)
                {
                    Type physics = Plugin.GetType("ChromaGLS.Settings.FerrofluidGrabPhysics", true)!;
                    float wallFriction = (float)physics.GetField("WallFriction", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(null)!;
                    float restitution = (float)physics.GetField("FloorRestitution", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(null)!;
                    float closingNormalSpeed = Mathf.Max(0f, -Vector3.Dot(preImpact, expectedNormal));
                    verticalTolerance += wallFriction * (1f + restitution) * closingNormalSpeed;
                }

                Assert(Mathf.Abs(postImpact.y - expectedVertical) <= verticalTolerance,
                    $"{label}: vertical speed {preImpact.y:F3}->{postImpact.y:F3} exceeds Coulomb wall-friction coupling (expected {expectedVertical:F3}, tolerance {verticalTolerance:F3})");
                Assert(Vector3.Dot(postImpact, expectedNormal) > 0f,
                    $"{label}: velocity must reflect inward along the exact wall normal");
                Debug.Log($"[FerrofluidWallAndJunctionValidation] {label}: normalError={normalDegrees:F5}deg verticalError={Mathf.Abs(postImpact.y - expectedVertical):F5} tangent={preTangent:F4}->{postTangent:F4}");
            }

            Assert(maximumRadial <= EnclosureRadius - SupportRadius + .045f,
                $"{label}: escaped wall; maximum center radius {maximumRadial:F4}");
            DestroyBody(component);
        }

        private static void ConfigureWallLockAngle(Component component, float lockAngleDegrees)
        {
            object config = Activator.CreateInstance(Ctx.Config, nonPublic: true)!;
            Ctx.Config.GetProperty("FerrofluidWallLockAngle")!.SetValue(config, lockAngleDegrees);
            Ctx.ConfigureContactPhysics.Invoke(component, new[] { config });
        }

        private static Vector3 EvaluateFlatRadialOutward(Vector3 position)
            => new Vector3(position.x, 0f, position.z).normalized;

        private static Vector3 EvaluateFrontWallLaunchStart(float angleDegrees, float travelDistance, out Vector3 velocity)
        {
            float angle = angleDegrees * Mathf.Deg2Rad;
            velocity = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            Vector3 impact = new(0f, 1.1f, EnclosureRadius - SupportRadius);
            return impact - (velocity * travelDistance);
        }

        private static void RunSubThresholdWallBounceCase(
            object world,
            Collider floor,
            bool sphere,
            float speed,
            float angleDegrees,
            float dt)
        {
            string label = $"wall-subthreshold-{(sphere ? "sphere" : "cube")}-a{angleDegrees:0}-v{speed:0.0}-dt{dt:0.0000}";
            float angle = angleDegrees * Mathf.Deg2Rad;
            Vector3 start = new(EnclosureRadius - SupportRadius - .12f, 1.1f, -.12f / Mathf.Tan(angle));
            Component component = MakeBody(world, floor, sphere, start);
            if (!sphere)
                Ctx.ConfigureCubeRoundness.Invoke(component, new object[] { 0f });
            Rigidbody body = (Rigidbody)Ctx.BodyField.GetValue(component)!;
            ContactRecorder recorder = body.gameObject.AddComponent<ContactRecorder>();
            body.position = start;
            body.rotation = Quaternion.identity;
            body.linearVelocity = new Vector3(speed * Mathf.Sin(angle), 0f, speed * Mathf.Cos(angle));
            body.angularVelocity = Vector3.zero;
            Physics.SyncTransforms();
            Time.fixedDeltaTime = dt;

            float time = 0f;
            int impactStep = -1;
            bool responseCaptured = false;
            float preOutwardSpeed = 0f;
            float postInwardSpeed = 0f;
            float maximumRadial = 0f;
            RecordedContact impact = default;
            int steps = Mathf.CeilToInt(.45f / dt);
            for (int step = 0; step < steps; step++)
            {
                Vector3 previousVelocity = body.linearVelocity;
                StepWorld(world, dt, ref time);
                Vector3 flat = body.position;
                flat.y = 0f;
                maximumRadial = Mathf.Max(maximumRadial, flat.magnitude);
                if (impactStep < 0)
                {
                    int wallIndex = FirstActiveContact(recorder, "ChromaGLS Ferrofluid Walls");
                    if (wallIndex < 0)
                        continue;

                    RecordedContact candidate = recorder.Contacts[wallIndex];
                    Vector3 outward = EvaluateFlatRadialOutward(candidate.Point);
                    float before = Vector3.Dot(previousVelocity, outward);
                    float after = Vector3.Dot(body.linearVelocity, outward);
                    if (before <= 0f || after >= before - .02f)
                        continue;

                    impactStep = step;
                    impact = candidate;
                    preOutwardSpeed = before;
                    continue;
                }

                if (!responseCaptured)
                {
                    Vector3 outward = EvaluateFlatRadialOutward(impact.Point);
                    float after = Vector3.Dot(body.linearVelocity, outward);
                    if (after < 0f)
                    {
                        postInwardSpeed = -after;
                        responseCaptured = true;
                    }
                }
            }

            float ratio = preOutwardSpeed > 0f ? postInwardSpeed / preOutwardSpeed : 0f;
            Assert(impactStep >= 0 && responseCaptured, $"{label}: sub-threshold impact must rebound inward");
            if (sphere)
            {
                Type physics = Plugin.GetType("ChromaGLS.Settings.FerrofluidGrabPhysics", true)!;
                float expected = (float)physics.GetField("SphereRestitution", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(null)!;
                Assert(Mathf.Abs(ratio - expected) <= .08f,
                    $"{label}: sphere rebound ratio {ratio:F3} must match floor restitution {expected:F3} within .08");
            }
            else
            {
                Assert(ratio >= .2f, $"{label}: cube rebound ratio {ratio:F3} must remain strongly inward rather than locking to zero");
            }

            Assert(preOutwardSpeed < 2f, $"{label}: validation impact speed {preOutwardSpeed:F3} must remain below the native 2 m/s threshold");
            Assert(maximumRadial <= EnclosureRadius - SupportRadius + .045f, $"{label}: body escaped (radius={maximumRadial:F4})");
            Debug.Log($"[FerrofluidWallAndJunctionValidation] {label}: normal={preOutwardSpeed:F3}->{postInwardSpeed:F3} ratio={ratio:F3}");
            DestroyBody(component);
        }

        private static void RunMultiBounceChordSequence(
            object world,
            Collider floor,
            bool sphere,
            float speed,
            float angleDegrees,
            float dt)
        {
            string label = $"wall-chords-{(sphere ? "sphere" : "cube")}-a{angleDegrees:0}-v{speed:0.0}-dt{dt:0.0000}";
            float angle = angleDegrees * Mathf.Deg2Rad;
            Vector3 start = new(EnclosureRadius - SupportRadius - .12f, 1.1f, -.12f / Mathf.Tan(angle));
            Component component = MakeBody(world, floor, sphere, start);
            if (!sphere)
                Ctx.ConfigureCubeRoundness.Invoke(component, new object[] { 0f });
            Rigidbody body = (Rigidbody)Ctx.BodyField.GetValue(component)!;
            ContactRecorder recorder = body.gameObject.AddComponent<ContactRecorder>();
            body.position = start;
            body.rotation = Quaternion.identity;
            body.linearVelocity = new Vector3(speed * Mathf.Sin(angle), 0f, speed * Mathf.Cos(angle));
            body.angularVelocity = Vector3.zero;
            Physics.SyncTransforms();
            Time.fixedDeltaTime = dt;

            float time = 0f;
            bool episodeActive = false;
            int quietSteps = 0;
            float episodePreOutward = 0f;
            float episodeInwardRebound = 0f;
            Vector3 episodePoint = Vector3.zero;
            int bounceCount = 0;
            float firstChord = 0f;
            float lastChord = 0f;
            Vector3 previousBouncePoint = Vector3.zero;
            float maximumRadial = 0f;
            float duration = speed >= 10f ? 1.6f : 2.1f;
            int steps = Mathf.CeilToInt(duration / dt);
            for (int step = 0; step < steps; step++)
            {
                Vector3 previousVelocity = body.linearVelocity;
                int previousContactCount = recorder.Contacts.Count;
                StepWorld(world, dt, ref time);
                Vector3 flat = body.position;
                flat.y = 0f;
                maximumRadial = Mathf.Max(maximumRadial, flat.magnitude);

                RecordedContact wallContact = default;
                bool foundWallContact = false;
                for (int i = previousContactCount; i < recorder.Contacts.Count; i++)
                {
                    RecordedContact candidate = recorder.Contacts[i];
                    if (candidate.Collider != "ChromaGLS Ferrofluid Walls" || candidate.Impulse.sqrMagnitude <= 1e-8f)
                        continue;

                    wallContact = candidate;
                    foundWallContact = true;
                    break;
                }

                if (foundWallContact)
                {
                    if (!episodeActive)
                    {
                        episodeActive = true;
                        quietSteps = 0;
                        episodePoint = wallContact.Point;
                        episodePreOutward = Vector3.Dot(previousVelocity, EvaluateFlatRadialOutward(wallContact.Point));
                        episodeInwardRebound = 0f;
                    }
                }
                else if (episodeActive)
                {
                    quietSteps++;
                }

                if (episodeActive)
                {
                    Vector3 outward = EvaluateFlatRadialOutward(body.position);
                    episodeInwardRebound = Mathf.Max(episodeInwardRebound, -Vector3.Dot(body.linearVelocity, outward));
                }

                bool finishedEpisode = episodeActive && (!foundWallContact && quietSteps >= 3);
                bool finalStep = step == steps - 1;
                if (!finishedEpisode && !finalStep)
                    continue;

                if (episodeActive && episodePreOutward > .05f && episodeInwardRebound > .05f)
                {
                    if (bounceCount > 0)
                    {
                        float chord = Vector3.Distance(previousBouncePoint, episodePoint);
                        if (firstChord <= 0f)
                            firstChord = chord;
                        lastChord = chord;
                    }

                    previousBouncePoint = episodePoint;
                    bounceCount++;
                }

                episodeActive = false;
                quietSteps = 0;
            }

            Assert(bounceCount >= 3, $"{label}: expected a diminishing sequence of at least three inward wall bounces, observed {bounceCount}");
            Assert(firstChord <= 0f || lastChord < firstChord - .05f,
                $"{label}: chord sequence must diminish (first={firstChord:F3}, last={lastChord:F3})");
            Assert(maximumRadial <= EnclosureRadius - SupportRadius + .045f, $"{label}: body escaped (radius={maximumRadial:F4})");
            Debug.Log($"[FerrofluidWallAndJunctionValidation] {label}: bounces={bounceCount} firstChord={firstChord:F3} lastChord={lastChord:F3}");
            DestroyBody(component);
        }

        private static void RunWallLockCase(
            object world,
            Collider floor,
            bool sphere,
            float angleDegrees,
            float lockAngleDegrees,
            float dt,
            string scope)
        {
            string label = $"wall-{scope}-{(sphere ? "sphere" : "cube")}-a{angleDegrees:0.0}-lock{lockAngleDegrees:0.0}-dt{dt:0.0000}";
            Vector3 start = EvaluateFrontWallLaunchStart(angleDegrees, .5f, out Vector3 launchDirection);
            Component component = MakeBody(world, floor, sphere, start);
            if (!sphere)
                Ctx.ConfigureCubeRoundness.Invoke(component, new object[] { 0f });
            ConfigureWallLockAngle(component, lockAngleDegrees);
            Rigidbody body = (Rigidbody)Ctx.BodyField.GetValue(component)!;
            object shape = Ctx.GrabShape.GetValue(component)!;
            ContactRecorder recorder = body.gameObject.AddComponent<ContactRecorder>();
            body.position = start;
            body.rotation = Quaternion.identity;
            body.linearVelocity = (launchDirection * 10f) + (Vector3.up * 2.5f);
            body.angularVelocity = Vector3.zero;
            Physics.SyncTransforms();
            Time.fixedDeltaTime = dt;

            float time = 0f;
            int impactStep = -1;
            int activeWallSteps = 0;
            float minimumRadialSpeed = 0f;
            float minimumHorizontalSpeed = float.MaxValue;
            float maximumWallGap = 0f;
            float maximumRadial = 0f;
            int steps = Mathf.CeilToInt(.8f / dt);
            for (int step = 0; step < steps; step++)
            {
                int previousContactCount = recorder.Contacts.Count;
                StepWorld(world, dt, ref time);
                bool wallRecordThisStep = false;
                for (int i = previousContactCount; i < recorder.Contacts.Count; i++)
                {
                    if (recorder.Contacts[i].Collider != "ChromaGLS Ferrofluid Walls"
                        || recorder.Contacts[i].Impulse.sqrMagnitude <= 1e-10f)
                    {
                        continue;
                    }

                    wallRecordThisStep = true;
                    break;
                }

                if (wallRecordThisStep)
                    activeWallSteps++;

                Vector3 flat = body.position;
                flat.y = 0f;
                float radial = flat.magnitude;
                maximumRadial = Mathf.Max(maximumRadial, radial);
                if (impactStep < 0)
                {
                    if (wallRecordThisStep)
                    {
                        impactStep = step;
                        minimumRadialSpeed = Vector3.Dot(body.linearVelocity, EvaluateFlatRadialOutward(body.position));
                    }

                    continue;
                }

                if (step <= impactStep + 1)
                    continue;

                Vector3 outward = EvaluateFlatRadialOutward(body.position);
                float radialSpeed = Vector3.Dot(body.linearVelocity, outward);
                minimumRadialSpeed = Mathf.Min(minimumRadialSpeed, radialSpeed);
                Vector3 horizontal = body.linearVelocity;
                horizontal.y = 0f;
                minimumHorizontalSpeed = Mathf.Min(minimumHorizontalSpeed, horizontal.magnitude);
                float support = (float)Ctx.Extent.Invoke(null, new object[] { shape, body.rotation, outward })!;
                float surfaceRadial = Vector3.Dot(flat, outward) + support;
                maximumWallGap = Mathf.Max(maximumWallGap, EnclosureRadius - surfaceRadial);
            }

            Assert(impactStep >= 0, $"{label}: body must reach the cylinder wall");
            Assert(minimumHorizontalSpeed >= 2f,
                $"{label}: locked body must keep sliding along the wall (minimum horizontal speed={minimumHorizontalSpeed:F3})");
            Assert(maximumWallGap <= .06f,
                $"{label}: locked body must remain against the wall (maximum separation={maximumWallGap:F3})");
            Assert(activeWallSteps >= steps / 3,
                $"{label}: locked body must maintain wall contact rather than bouncing away (active steps={activeWallSteps}/{steps})");
            Assert(maximumRadial <= EnclosureRadius - SupportRadius + .045f, $"{label}: body escaped (radius={maximumRadial:F4})");
            Debug.Log($"[FerrofluidWallAndJunctionValidation] {label}: radialMin={minimumRadialSpeed:F3} horizontalMin={minimumHorizontalSpeed:F3} wallGap={maximumWallGap:F3} activeSteps={activeWallSteps}/{steps}");
            DestroyBody(component);
        }

        private static void RunRollingSphereWallBite(object world, Collider floor, float dt)
        {
            string label = $"rolling-sphere-wall-dt{dt:0.0000}";
            Vector3 approach = Vector3.right;
            Vector3 start = new(EnclosureRadius - SupportRadius - .03f, SupportRadius + .002f, 0f);
            Component component = MakeBody(world, floor, true, start);
            Rigidbody body = (Rigidbody)Ctx.BodyField.GetValue(component)!;
            ContactRecorder recorder = body.gameObject.AddComponent<ContactRecorder>();
            body.position = start;
            body.linearVelocity = approach * 3f;
            body.angularVelocity = Vector3.Cross(Vector3.up, approach) * (3f / SupportRadius);
            Physics.SyncTransforms();
            Time.fixedDeltaTime = dt;

            float time = 0f;
            int impactStep = -1;
            bool responseCaptured = false;
            int responseSteps = 0;
            float verticalBefore = 0f;
            float verticalAfter = 0f;
            float spinBefore = 0f;
            float spinAfter = 0f;
            float forwardAfter = 2f;
            float maximumRadial = 0f;
            Vector3 spinAxis = Vector3.Cross(Vector3.up, approach);
            int steps = Mathf.CeilToInt(.35f / dt);
            for (int step = 0; step < steps; step++)
            {
                float preForward = Vector3.Dot(body.linearVelocity, approach);
                float preVertical = body.linearVelocity.y;
                float preSpin = Vector3.Dot(body.angularVelocity, spinAxis);
                StepWorld(world, dt, ref time);
                Vector3 flat = body.position;
                flat.y = 0f;
                maximumRadial = Mathf.Max(maximumRadial, flat.magnitude);
                float postForward = Vector3.Dot(body.linearVelocity, approach);
                if (impactStep < 0
                    && FirstContact(recorder, "ChromaGLS Ferrofluid Walls") >= 0
                    && postForward < preForward - .05f)
                {
                    impactStep = step;
                    verticalBefore = preVertical;
                    spinBefore = preSpin;
                }

                int responseDelay = Mathf.CeilToInt(.12f / dt);
                if (impactStep >= 0 && !responseCaptured && step >= impactStep + responseDelay)
                {
                    responseCaptured = true;
                    verticalAfter = body.linearVelocity.y;
                    spinAfter = Vector3.Dot(body.angularVelocity, spinAxis);
                    forwardAfter = postForward;
                    responseSteps = (step - impactStep) + 1;
                }
            }

            float biteImpulse = verticalAfter - verticalBefore + (Ctx.Gravity * responseSteps * dt);
            Assert(impactStep >= 0 && responseCaptured, $"{label}: rolling sphere must hit the wall");
            Assert(biteImpulse >= .45f, $"{label}: wall bite upward impulse {biteImpulse:F3} must be at least .45");
            Assert(spinAfter < spinBefore * .6f, $"{label}: rolling spin {spinBefore:F2}->{spinAfter:F2} must transfer into the wall contact");
            Assert(forwardAfter < 0f, $"{label}: rolling sphere must reflect inward (forward={forwardAfter:F3})");
            Assert(maximumRadial <= EnclosureRadius - SupportRadius + .045f, $"{label}: rolling sphere escaped (radius={maximumRadial:F4})");
            Debug.Log($"[FerrofluidWallAndJunctionValidation] {label}: bite={biteImpulse:F3} spin={spinBefore:F2}->{spinAfter:F2} forward={forwardAfter:F3}");
            DestroyBody(component);
        }

        private static void RunSpinningCubeWallCase(object world, Collider floor, float dt)
        {
            string label = $"spinning-cube-wall-dt{dt:0.0000}";
            Vector3 start = new(EnclosureRadius - SupportRadius - .08f, 1f, 0f);
            Component component = MakeBody(world, floor, false, start);
            Rigidbody body = (Rigidbody)Ctx.BodyField.GetValue(component)!;
            body.position = start;
            body.rotation = Quaternion.Euler(0f, 25f, 0f);
            body.linearVelocity = new Vector3(4f, 0f, 1f);
            body.angularVelocity = new Vector3(7f, 13f, 5f);
            Physics.SyncTransforms();
            Time.fixedDeltaTime = dt;

            float time = 0f;
            int impactStep = -1;
            bool responseCaptured = false;
            float forwardAfter = 4f;
            float spinChange = 0f;
            float maximumRadial = 0f;
            Vector3 initialSpin = body.angularVelocity;
            int steps = Mathf.CeilToInt(.3f / dt);
            for (int step = 0; step < steps; step++)
            {
                float preForward = body.linearVelocity.x;
                StepWorld(world, dt, ref time);
                Vector3 flat = body.position;
                flat.y = 0f;
                maximumRadial = Mathf.Max(maximumRadial, flat.magnitude);
                if (impactStep < 0 && body.linearVelocity.x < preForward - .05f)
                    impactStep = step;
                else if (impactStep >= 0 && !responseCaptured && step >= impactStep + 1)
                {
                    responseCaptured = true;
                    forwardAfter = body.linearVelocity.x;
                    spinChange = (body.angularVelocity - initialSpin).magnitude;
                }
            }

            Assert(impactStep >= 0 && responseCaptured, $"{label}: spinning cube must hit the wall");
            Assert(forwardAfter < 0f, $"{label}: spinning cube must reflect inward (forward={forwardAfter:F3})");
            Assert(spinChange > .05f, $"{label}: wall contact must couple to cube spin (change={spinChange:F3})");
            Assert(maximumRadial <= EnclosureRadius - SupportRadius + .045f, $"{label}: spinning cube escaped (radius={maximumRadial:F4})");
            Debug.Log($"[FerrofluidWallAndJunctionValidation] {label}: forward={forwardAfter:F3} spinChange={spinChange:F3}");
            DestroyBody(component);
        }

        private static void RunJunctionCase(
            object world,
            Collider floor,
            RibbonGeometry ribbon,
            bool sphere,
            float downwardAngle,
            float speed,
            float dt,
            bool junction)
        {
            string label = $"{(junction ? "junction" : "floorlight")}-{(sphere ? "sphere" : "cube")}-down{downwardAngle:0}-dt{dt:0.0000}";
            float angle = downwardAngle * Mathf.Deg2Rad;
            float horizontalSpeed = speed * Mathf.Cos(angle);
            float downwardSpeed = speed * Mathf.Sin(angle);
            float fallTime = (-downwardSpeed + Mathf.Sqrt((downwardSpeed * downwardSpeed) + (2f * Ctx.Gravity * .85f))) / Ctx.Gravity;
            float startZ = -.35f - (horizontalSpeed * fallTime);
            Vector3 start = new(0f, 1.1f, startZ);
            Component component = MakeBody(world, floor, sphere, start);
            Rigidbody body = (Rigidbody)Ctx.BodyField.GetValue(component)!;
            object shape = Ctx.GrabShape.GetValue(component)!;
            ContactRecorder recorder = body.gameObject.AddComponent<ContactRecorder>();
            body.position = start;
            body.rotation = Quaternion.identity;
            body.linearVelocity = new Vector3(0f, -downwardSpeed, horizontalSpeed);
            body.angularVelocity = Vector3.zero;
            Physics.SyncTransforms();
            Time.fixedDeltaTime = dt;

            float time = 0f;
            float minimumFloorClearance = float.MaxValue;
            float maximumRadial = 0f;
            float duration = junction ? .8f : .18f;
            int steps = Mathf.CeilToInt(duration / dt);
            for (int step = 0; step < steps; step++)
            {
                StepWorld(world, dt, ref time);
                float support = (float)Ctx.Extent.Invoke(null, new object[] { shape, body.rotation, Vector3.down })!;
                minimumFloorClearance = Mathf.Min(minimumFloorClearance, body.position.y - support);
                Vector3 flat = body.position;
                flat.y = 0f;
                maximumRadial = Mathf.Max(maximumRadial, flat.magnitude);
            }

            bool hitLight = FirstContact(recorder, "ChromaGLS Menu Light Contact") >= 0;
            bool hitWall = FirstContact(recorder, "ChromaGLS Ferrofluid Walls") >= 0;
            bool hitFloor = FirstContact(recorder, floor.name) >= 0;
            float worstTangent = WorstActiveRibbonTangentComponent(recorder, ribbon);
            Assert(hitLight, $"{label}: body must hit the floor light");
            if (!sphere)
                Assert(hitFloor, $"{label}: body must interact with the floor");
            if (junction)
                Assert(hitWall, $"{label}: junction trajectory must continue into the wall");
            else
                Assert(!hitWall, $"{label}: pure floor-light trajectory must not reach the wall");
            Assert(minimumFloorClearance >= -.0005f,
                $"{label}: underground floor penetration {-minimumFloorClearance:F5}m must be zero");
            Assert(worstTangent <= .02f,
                $"{label}: internal ribbon tangent seam normal component {worstTangent:F5} must be zero");
            Assert(maximumRadial <= EnclosureRadius - SupportRadius + .045f,
                $"{label}: body escaped the enclosure (radius={maximumRadial:F4})");
            Debug.Log($"[FerrofluidWallAndJunctionValidation] {label}: penetration={Mathf.Max(0f, -minimumFloorClearance):F5} ribbonTangent={worstTangent:F5} light={hitLight} floor={hitFloor} wall={hitWall}");
            DestroyBody(component);
        }

        private static Vector3 EvaluateRibbonWallIntersection(RibbonGeometry ribbon)
        {
            float low = 0f;
            float high = EnclosureRadius;
            for (int iteration = 0; iteration < 32; iteration++)
            {
                float mid = (low + high) * .5f;
                float z = ribbon.Position.z + (ribbon.CurveCoefficient * mid * mid);
                float error = (mid * mid) + (z * z) - (EnclosureRadius * EnclosureRadius);
                if (error < 0f)
                    low = mid;
                else
                    high = mid;
            }

            float x = (low + high) * .5f;
            Vector3 local = new(x, 0f, ribbon.CurveCoefficient * x * x);
            return ribbon.Position + (ribbon.Rotation * local);
        }

        private static void RunDiagonalJunctionCase(
            object world,
            Collider floor,
            RibbonGeometry ribbon,
            bool sphere,
            float dt,
            Vector3 target)
        {
            string label = $"junction-diagonal-{(sphere ? "sphere" : "cube")}-dt{dt:0.0000}";
            const float downwardAngle = 30f;
            const float speed = 25f;
            float angle = downwardAngle * Mathf.Deg2Rad;
            float horizontalSpeed = speed * Mathf.Cos(angle);
            float downwardSpeed = speed * Mathf.Sin(angle);
            float fallTime = (-downwardSpeed + Mathf.Sqrt((downwardSpeed * downwardSpeed) + (2f * Ctx.Gravity * .85f))) / Ctx.Gravity;
            Vector3 outward = new Vector3(target.x, 0f, target.z).normalized;
            Vector3 horizontalDirection = (outward + Vector3.forward).normalized;
            Vector3 horizontalVelocity = horizontalDirection * horizontalSpeed;
            Vector3 start = new(
                target.x - (horizontalVelocity.x * fallTime),
                1.1f,
                target.z - (horizontalVelocity.z * fallTime));
            Component component = MakeBody(world, floor, sphere, start);
            Rigidbody body = (Rigidbody)Ctx.BodyField.GetValue(component)!;
            object shape = Ctx.GrabShape.GetValue(component)!;
            ContactRecorder recorder = body.gameObject.AddComponent<ContactRecorder>();
            body.position = start;
            body.rotation = Quaternion.identity;
            body.linearVelocity = new Vector3(horizontalVelocity.x, -downwardSpeed, horizontalVelocity.z);
            body.angularVelocity = Vector3.zero;
            Physics.SyncTransforms();
            Time.fixedDeltaTime = dt;

            float time = 0f;
            float minimumFloorClearance = float.MaxValue;
            float maximumRadial = 0f;
            int steps = Mathf.CeilToInt(.45f / dt);
            for (int step = 0; step < steps; step++)
            {
                StepWorld(world, dt, ref time);
                float support = (float)Ctx.Extent.Invoke(null, new object[] { shape, body.rotation, Vector3.down })!;
                minimumFloorClearance = Mathf.Min(minimumFloorClearance, body.position.y - support);
                Vector3 flat = body.position;
                flat.y = 0f;
                maximumRadial = Mathf.Max(maximumRadial, flat.magnitude);
            }

            bool hitLight = FirstContact(recorder, "ChromaGLS Menu Light Contact") >= 0;
            bool hitWall = FirstContact(recorder, "ChromaGLS Ferrofluid Walls") >= 0;
            bool hitFloor = FirstContact(recorder, floor.name) >= 0;
            float worstTangent = WorstActiveRibbonTangentComponent(recorder, ribbon);
            Assert(hitLight, $"{label}: body must hit the floor light at the wall intersection");
            Assert(hitWall, $"{label}: body must continue into the cylinder wall at the ribbon intersection");
            if (!sphere)
                Assert(hitFloor, $"{label}: body must interact with the floor");
            Assert(minimumFloorClearance >= -.0005f,
                $"{label}: underground floor penetration {-minimumFloorClearance:F5}m must be zero");
            Assert(worstTangent <= .02f,
                $"{label}: internal ribbon tangent seam normal component {worstTangent:F5} must be zero");
            Assert(maximumRadial <= EnclosureRadius - SupportRadius + .045f,
                $"{label}: body escaped the enclosure (radius={maximumRadial:F4})");
            Debug.Log($"[FerrofluidWallAndJunctionValidation] {label}: penetration={Mathf.Max(0f, -minimumFloorClearance):F5} ribbonTangent={worstTangent:F5} light={hitLight} floor={hitFloor} wall={hitWall}");
            DestroyBody(component);
        }

        private static float WorstActiveRibbonTangentComponent(ContactRecorder recorder, RibbonGeometry ribbon)
        {
            float worst = 0f;
            foreach (RecordedContact contact in recorder.Contacts)
            {
                if (contact.Collider != "ChromaGLS Menu Light Contact")
                    continue;

                // Ignored speculative contacts still appear in callbacks; zero impulse means they never acted on the body.
                if (contact.Impulse.sqrMagnitude <= 1e-10f)
                    continue;

                Vector3 local = ribbon.InverseRotation * (contact.Point - ribbon.Position);
                if (local.x <= -ribbon.LeftExtent + .04f || local.x >= ribbon.RightExtent - .04f)
                    continue;

                Vector3 localTangent = new Vector3(1f, 0f, 2f * ribbon.CurveCoefficient * local.x).normalized;
                Vector3 worldTangent = ribbon.Rotation * localTangent;
                float tangentComponent = Mathf.Abs(Vector3.Dot(contact.Normal.normalized, worldTangent));
                if (tangentComponent > worst)
                    worst = tangentComponent;
            }

            return worst;
        }

        private static int FirstActiveContact(ContactRecorder recorder, string collider)
        {
            for (int i = 0; i < recorder.Contacts.Count; i++)
            {
                if (recorder.Contacts[i].Collider == collider
                    && recorder.Contacts[i].Impulse.sqrMagnitude > 1e-10f)
                {
                    return i;
                }
            }

            return -1;
        }

        private static int FirstContact(ContactRecorder recorder, string collider)
        {
            for (int i = 0; i < recorder.Contacts.Count; i++)
            {
                if (recorder.Contacts[i].Collider == collider)
                    return i;
            }

            return -1;
        }

        private static void StepWorld(object world, float dt, ref float time)
        {
            time += dt;
            Ctx.Step.Invoke(world, new object[] { dt, dt, time });
        }

        private static void DestroyBody(Component component)
        {
            Rigidbody body = (Rigidbody)Ctx.BodyField.GetValue(component)!;
            GameObject physicsRoot = body != null ? body.gameObject : null!;
            Resources.Remove(component.gameObject);
            Object.DestroyImmediate(component.gameObject);
            if (physicsRoot != null)
                Object.DestroyImmediate(physicsRoot);
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition)
                Failures.Add(message);
        }

        private static void OnLog(string condition, string stackTrace, LogType type)
        {
            if (type is LogType.Error or LogType.Assert or LogType.Exception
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
