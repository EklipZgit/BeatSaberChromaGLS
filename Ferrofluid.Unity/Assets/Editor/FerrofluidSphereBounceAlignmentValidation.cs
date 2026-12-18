using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ChromaGLS.FerrofluidBundle
{
    // Verifies rendered sphere bounce trains stay horizontally smooth and V-aligned when driving
    // production physics and render interpolation at real VR fixed/render cadences.
    internal static class FerrofluidSphereBounceAlignmentValidation
    {
        private const int EnclosureLayer = 3;
        private const float EnclosureRadius = 20f;
        private const float BodyScale = 0.55f;
        private const float SphereRadius = BodyScale * 0.5f;
        private const float HorizontalWarpTolerance = 0.0025f;
        private const float HorizontalAdvanceTolerance = 0.35f;
        private const float VLegMismatchTolerance = 0.015f;
        private const float BottomHorizontalTolerance = 0.004f;
        private static readonly List<string> Failures = new();
        private static readonly List<string> EngineErrors = new();
        private static readonly List<Object> Resources = new();
        private static readonly List<IDisposable> Worlds = new();
        private static Assembly Plugin = null!;
        private static string OutputDir = string.Empty;
        private static Context Ctx = null!;

        private sealed class Context
        {
            internal Type Grabbable = null!;
            internal Type WorldType = null!;
            internal Type Config = null!;
            internal MethodInfo Initialize = null!;
            internal MethodInfo ConfigurePhysicsWorld = null!;
            internal MethodInfo ConfigureFloorContact = null!;
            internal MethodInfo ConfigureContactPhysics = null!;
            internal MethodInfo Step = null!;
            internal MethodInfo Render = null!;
            internal MethodInfo MoveRoot = null!;
            internal FieldInfo BodyField = null!;
            internal PropertyInfo RenderedVelocity = null!;
            internal object Enclosure = null!;
            internal object Ownership = null!;
            internal PhysicsMaterial FloorMaterial = null!;
            internal PhysicsMaterial BodyMaterial = null!;
            internal float Gravity;
        }

        private sealed class FrameSample
        {
            internal int Frame;
            internal float RenderTime;
            internal float Alpha;
            internal float PosX;
            internal float PosY;
            internal float VelX;
            internal float VelY;
            internal float RenderedVelX;
            internal float PhysX;
            internal float PhysY;
            internal float Dx;
            internal float Warp;
        }

        private sealed class BounceSample
        {
            internal int Index;
            internal float Apex;
            internal float LegMismatch;
            internal float BottomError;
            internal bool Measurable;
        }

        public static void Run()
            => FerrofluidValidationRunner.Run(typeof(FerrofluidSphereBounceAlignmentValidation));

        private static IEnumerator RunRuntime()
        {
            Failures.Clear();
            EngineErrors.Clear();
            Resources.Clear();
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
                Collider floor = CreateFloor(world);
                RunBounceCase(world, floor, "high-train-90hz", 0.02f, 1f / 90f, 5f, SphereRadius + 0.9f, 3.5f, 2, 2, true);
                RunBounceCase(world, floor, "rolling-train-120hz", 0.02f, 1f / 120f, 4.5f, SphereRadius + 0.5f, 3.5f, 1, 2, true);
                RunBounceCase(world, floor, "thrown-nospin-90hz", 0.02f, 1f / 90f, 4.5f, SphereRadius + 0.5f, 3.5f, 1, 2, true, false);
                RunBounceCase(world, floor, "narrow-v-90hz", 0.02f, 1f / 90f, 3.5f, SphereRadius + 0.12f, 1f, 0, 2, false);
                RunBounceCase(world, floor, "wide-v-90hz", 0.02f, 1f / 90f, 3.5f, SphereRadius + 0.12f, 4f, 0, 2, false);

                if (Failures.Count == 0)
                    Debug.Log("[FerrofluidSphereBounceAlignmentValidation] PASS: rendered rolling sphere bounce trains remain horizontally smooth and V-aligned.");
            }
            finally
            {
                Application.logMessageReceived -= OnLog;
                AppDomain.CurrentDomain.AssemblyResolve -= ResolveGameAssembly;
                Physics.simulationMode = previousMode;
                Time.fixedDeltaTime = previousDelta;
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
                    throw new Exception($"{Failures.Count} sphere bounce alignment checks failed: {string.Join(" | ", Failures)}");
            }

            yield break;
        }

        private static void InitializeContext()
        {
            string repository = Directory.GetParent(Application.dataPath)!.Parent!.FullName;
            string pluginPath = Environment.GetEnvironmentVariable("FERROFLUID_VALIDATION_PLUGIN")
                ?? Path.Combine(repository, "ChromaGLS/bin/Release-1.44.1/net48/ChromaGLS.dll");
            OutputDir = Environment.GetEnvironmentVariable("FERROFLUID_VALIDATION_OUTPUT") ?? string.Empty;
            if (!string.IsNullOrEmpty(OutputDir))
                Directory.CreateDirectory(OutputDir);
            Debug.Log($"[FerrofluidSphereBounceAlignmentValidation] dll={pluginPath} output={(string.IsNullOrEmpty(OutputDir) ? "disabled" : OutputDir)}");
            Plugin = Assembly.LoadFrom(pluginPath);
            Ctx = new Context
            {
                Grabbable = Plugin.GetType("ChromaGLS.Settings.FerrofluidGrabbable", true)!,
                WorldType = Plugin.GetType("ChromaGLS.Settings.FerrofluidPhysicsWorld", true)!,
                Config = Plugin.GetType("ChromaGLS.Settings.Config", true)!,
            };
            BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
            Ctx.Initialize = Ctx.Grabbable.GetMethod("Initialize", instance)!;
            Ctx.ConfigurePhysicsWorld = Ctx.Grabbable.GetMethod("ConfigurePhysicsWorld", instance)!;
            Ctx.ConfigureFloorContact = Ctx.Grabbable.GetMethod("ConfigureFloorContact", instance)!;
            Ctx.ConfigureContactPhysics = Ctx.Grabbable.GetMethod("ConfigureContactPhysics", instance)!;
            Ctx.Step = Ctx.WorldType.GetMethod("Step", instance)!;
            Ctx.Render = Ctx.WorldType.GetMethod("Render", instance)!;
            Ctx.MoveRoot = Ctx.WorldType.GetMethod("MoveRootToScene", instance)!;
            Ctx.BodyField = Ctx.Grabbable.GetField("_body", instance)!;
            Ctx.RenderedVelocity = Ctx.Grabbable.GetProperty("RenderedBodyVelocity", instance)!;
            Type physics = Plugin.GetType("ChromaGLS.Settings.FerrofluidGrabPhysics", true)!;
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

        private static Collider CreateFloor(object world)
        {
            Type manager = Plugin.GetType("ChromaGLS.Settings.FerrofluidEnvironmentObjects", true)!;
            GameObject floor = new("sphere bounce alignment floor")
            {
                layer = EnclosureLayer,
            };
            Resources.Add(floor);
            Mesh floorMesh = (Mesh)manager.GetMethod("CreateFloorContactMesh", BindingFlags.Static | BindingFlags.NonPublic)!
                .Invoke(null, new object[] { new Vector3(80f, 0f, 80f) })!;
            Resources.Add(floorMesh);
            MeshCollider collider = floor.AddComponent<MeshCollider>();
            collider.sharedMesh = floorMesh;
            collider.sharedMaterial = Ctx.FloorMaterial;
            Ctx.MoveRoot.Invoke(world, new object[] { floor });
            return collider;
        }

        private static Component MakeBody(object world, Collider floor, Vector3 position)
        {
            GameObject root = new("sphere bounce alignment body");
            Resources.Add(root);
            root.transform.position = position;
            root.transform.rotation = Quaternion.identity;
            root.transform.localScale = Vector3.one * BodyScale;
            Component component = root.AddComponent(Ctx.Grabbable);
            Ctx.ConfigurePhysicsWorld.Invoke(component, new[] { world });
            Ctx.Initialize.Invoke(component, new object[] { Ctx.Enclosure, true, Ctx.BodyMaterial, Ctx.Ownership });
            Ctx.ConfigureFloorContact.Invoke(component, new object[] { floor });
            object config = Activator.CreateInstance(Ctx.Config, nonPublic: true)!;
            Ctx.ConfigureContactPhysics.Invoke(component, new[] { config });
            return component;
        }

        private static void RunBounceCase(
            object world,
            Collider floor,
            string label,
            float fixedDt,
            float frameDt,
            float duration,
            float startY,
            float horizontalSpeed,
            int minimumHighBounces,
            int minimumLowBounces,
            bool printWindows,
            bool rollingSpin = true)
        {
            float startX = -0.5f * horizontalSpeed * duration;
            Component component = MakeBody(world, floor, new Vector3(startX, startY, 0f));
            Rigidbody body = (Rigidbody)Ctx.BodyField.GetValue(component)!;
            body.linearVelocity = new Vector3(horizontalSpeed, 0f, 0f);
            body.angularVelocity = rollingSpin ? new Vector3(0f, 0f, -horizontalSpeed / SphereRadius) : Vector3.zero;
            Physics.SyncTransforms();
            Time.fixedDeltaTime = fixedDt;

            List<FrameSample> frames = SimulateRenderedFrames(world, component, body, fixedDt, frameDt, duration);
            WriteFrameCsv(label, frames);
            AnalyzeFrames(label, frames, frameDt, minimumHighBounces, minimumLowBounces, printWindows, rollingSpin);
            DestroyBody(component);
        }

        private static List<FrameSample> SimulateRenderedFrames(
            object world,
            Component component,
            Rigidbody body,
            float fixedDt,
            float frameDt,
            float duration)
        {
            List<FrameSample> frames = new();
            float fixedTime = 0f;
            float renderTime = 0f;
            Ctx.Step.Invoke(world, new object[] { fixedDt, fixedDt, fixedTime });
            int frameCount = Mathf.CeilToInt(duration / frameDt);
            for (int frame = 0; frame < frameCount; frame++)
            {
                renderTime += frameDt;
                while (fixedTime + fixedDt <= renderTime + 0.000001f)
                {
                    fixedTime += fixedDt;
                    Ctx.Step.Invoke(world, new object[] { fixedDt, fixedDt, fixedTime });
                }

                float alpha = Mathf.Clamp01((renderTime - fixedTime) / fixedDt);
                Ctx.Render.Invoke(world, new object[] { alpha });
                Vector3 rendered = component.transform.position;
                Vector3 physicsPosition = body.position;
                Vector3 velocity = body.linearVelocity;
                Vector3 renderedVelocity = (Vector3)Ctx.RenderedVelocity.GetValue(component)!;
                frames.Add(new FrameSample
                {
                    Frame = frame,
                    RenderTime = renderTime,
                    Alpha = alpha,
                    PosX = rendered.x,
                    PosY = rendered.y,
                    VelX = velocity.x,
                    VelY = velocity.y,
                    RenderedVelX = renderedVelocity.x,
                    PhysX = physicsPosition.x,
                    PhysY = physicsPosition.y,
                });
            }

            return frames;
        }

        private static void WriteFrameCsv(string label, List<FrameSample> frames)
        {
            if (string.IsNullOrEmpty(OutputDir))
                return;

            using StreamWriter writer = new(Path.Combine(OutputDir, label + ".csv"));
            writer.WriteLine("frame,renderTime,alpha,posX,posY,velX,velY,physX,physY");
            foreach (FrameSample frame in frames)
            {
                writer.WriteLine(string.Format(
                    CultureInfo.InvariantCulture,
                    "{0},{1:R},{2:R},{3:R},{4:R},{5:R},{6:R},{7:R},{8:R}",
                    frame.Frame,
                    frame.RenderTime,
                    frame.Alpha,
                    frame.PosX,
                    frame.PosY,
                    frame.VelX,
                    frame.VelY,
                    frame.PhysX,
                    frame.PhysY));
            }
        }

        private static void AnalyzeFrames(
            string label,
            List<FrameSample> frames,
            float frameDt,
            int minimumHighBounces,
            int minimumLowBounces,
            bool printWindows,
            bool rollingSpin)
        {
            for (int i = 1; i < frames.Count; i++)
                frames[i].Dx = frames[i].PosX - frames[i - 1].PosX;

            List<BounceSample> bounces = DetectBounces(frames);
            int spinupStrictWarpStart = !rollingSpin && bounces.Count > 0
                ? bounces[0].Index + 2
                : -1;
            float worstWarp = 0f;
            int worstWarpFrame = 0;
            int advanceViolations = 0;
            float worstAdvanceError = 0f;
            int worstAdvanceFrame = 0;
            int advanceStart = rollingSpin ? 2 : 1;
            int advanceEnd = rollingSpin ? frames.Count - 1 : frames.Count;
            for (int i = advanceStart; i < advanceEnd; i++)
            {
                if (rollingSpin && frames[i].VelX <= 0.5f)
                    continue;

                if (i < frames.Count - 1 && (rollingSpin || spinupStrictWarpStart < 0 || i >= spinupStrictWarpStart))
                {
                    float warp = Mathf.Abs(frames[i].PosX - (0.5f * (frames[i - 1].PosX + frames[i + 1].PosX)));
                    frames[i].Warp = warp;
                    if (warp > worstWarp)
                    {
                        worstWarp = warp;
                        worstWarpFrame = i;
                    }
                }

                float frameSpeed = frames[i].Dx / frameDt;
                float advanceError;
                bool advanceViolation;
                if (rollingSpin)
                {
                    float velocityAverage = (frames[i - 1].VelX + frames[i].VelX + frames[i + 1].VelX) / 3f;
                    advanceError = Mathf.Abs(frameSpeed - velocityAverage);
                    advanceViolation = frames[i].Dx <= 0f || advanceError > HorizontalAdvanceTolerance;
                }
                else
                {
                    float upper = Mathf.Max(frames[i - 1].RenderedVelX, frames[i].RenderedVelX) + 0.25f;
                    float lower = Mathf.Min(frames[i - 1].RenderedVelX, frames[i].RenderedVelX) - 0.25f;
                    advanceError = Mathf.Max(0f, Mathf.Max(frameSpeed - upper, lower - frameSpeed));
                    advanceViolation = advanceError > 0f;
                }

                if (advanceError > worstAdvanceError)
                {
                    worstAdvanceError = advanceError;
                    worstAdvanceFrame = i;
                }

                if (advanceViolation)
                    advanceViolations++;
            }

            float worstLegMismatch = 0f;
            float worstBottomError = 0f;
            BounceSample worstHigh = null!;
            BounceSample worstLow = null!;
            float worstHighScore = -1f;
            float worstLowScore = -1f;
            int highBounces = 0;
            int lowBounces = 0;
            float worstHighWarp = 0f;
            float worstLowWarp = 0f;
            for (int b = 0; b < bounces.Count; b++)
            {
                BounceSample bounce = bounces[b];
                bounce.Measurable = bounce.Apex >= 0.025f;
                bool enforceBottom = rollingSpin || b > 0;
                float enforcedBottomError = 0f;
                if (bounce.Measurable)
                {
                    EvaluateBounceAlignment(frames, bounce);
                    worstLegMismatch = Mathf.Max(worstLegMismatch, bounce.LegMismatch);
                    if (enforceBottom)
                    {
                        enforcedBottomError = bounce.BottomError;
                        worstBottomError = Mathf.Max(worstBottomError, bounce.BottomError);
                    }
                }

                int end = b + 1 < bounces.Count ? bounces[b + 1].Index : frames.Count - 1;
                float warp = WorstWarp(frames, Mathf.Max(2, bounce.Index - 3), end);
                float score = Mathf.Max(bounce.LegMismatch, enforcedBottomError);
                if (bounce.Apex > 0.25f)
                {
                    highBounces++;
                    worstHighWarp = Mathf.Max(worstHighWarp, warp);
                    if (score > worstHighScore)
                    {
                        worstHighScore = score;
                        worstHigh = bounce;
                    }
                }

                if (bounce.Apex < 0.08f)
                {
                    lowBounces++;
                    worstLowWarp = Mathf.Max(worstLowWarp, warp);
                    if (score > worstLowScore)
                    {
                        worstLowScore = score;
                        worstLow = bounce;
                    }
                }
            }

            Debug.Log(
                $"[FerrofluidSphereBounceAlignmentValidation] {label}: bounces={bounces.Count} high={highBounces} low={lowBounces} " +
                $"warp worst={worstWarp:F5}@{worstWarpFrame} high={worstHighWarp:F5} final={worstLowWarp:F5} " +
                $"V worst={worstLegMismatch:F5} bottom={worstBottomError:F5} " +
                $"advanceWorst={worstAdvanceError:F3}@{worstAdvanceFrame} advanceViolations={advanceViolations}");
            if (printWindows)
            {
                if (worstHigh != null)
                    PrintWindow(label, "high", frames, worstHigh.Index);
                if (worstLow != null)
                    PrintWindow(label, "final", frames, worstLow.Index);
            }

            if (worstWarp > HorizontalWarpTolerance)
            {
                Failures.Add(
                    $"{label}: rendered horizontal warp {worstWarp:F5}m at frame {worstWarpFrame} exceeds {HorizontalWarpTolerance:F5}m");
            }

            if (advanceViolations > 0)
            {
                Failures.Add(
                    $"{label}: {advanceViolations} horizontal advance failures; worst error {worstAdvanceError:F3}m/s at frame {worstAdvanceFrame} (dx={frames[worstAdvanceFrame].Dx:F5})");
            }

            if (worstLegMismatch > VLegMismatchTolerance)
                Failures.Add($"{label}: V-bounce legs miss by {worstLegMismatch:F5}m, exceeding {VLegMismatchTolerance:F5}m");
            if (worstBottomError > BottomHorizontalTolerance)
                Failures.Add($"{label}: bounce-bottom horizontal deviation {worstBottomError:F5}m exceeds {BottomHorizontalTolerance:F5}m");
            if (highBounces < minimumHighBounces)
                Failures.Add($"{label}: detected only {highBounces} high native bounces, expected at least {minimumHighBounces}");
            if (lowBounces < minimumLowBounces)
                Failures.Add($"{label}: detected only {lowBounces} low tail bounces, expected at least {minimumLowBounces}");
        }

        private static List<BounceSample> DetectBounces(List<FrameSample> frames)
        {
            List<int> minima = new();
            for (int i = 2; i < frames.Count - 2; i++)
            {
                float centerGap = frames[i].PosY - SphereRadius;
                if (centerGap >= 0.04f)
                    continue;

                bool lowest = frames[i].PosY <= frames[i - 1].PosY + 0.000001f
                    && frames[i].PosY <= frames[i + 1].PosY + 0.000001f;
                bool descending = frames[i - 2].PosY > frames[i].PosY + 0.000001f
                    && frames[i - 1].PosY >= frames[i].PosY - 0.000001f;
                bool ascending = frames[i + 2].PosY > frames[i].PosY + 0.000001f
                    && frames[i + 1].PosY >= frames[i].PosY - 0.000001f;
                if (!lowest || !descending || !ascending)
                    continue;

                if (minima.Count > 0 && i - minima[minima.Count - 1] < 4)
                {
                    if (frames[i].PosY < frames[minima[minima.Count - 1]].PosY)
                        minima[minima.Count - 1] = i;
                    continue;
                }

                minima.Add(i);
            }

            List<BounceSample> bounces = new();
            for (int m = 0; m < minima.Count; m++)
            {
                int index = minima[m];
                int end = m + 1 < minima.Count ? minima[m + 1] : frames.Count - 1;
                float apex = 0f;
                for (int i = index + 1; i <= end; i++)
                    apex = Mathf.Max(apex, frames[i].PosY - SphereRadius);
                if (apex >= 0.002f)
                    bounces.Add(new BounceSample { Index = index, Apex = apex });
            }

            return bounces;
        }

        private static void EvaluateBounceAlignment(List<FrameSample> frames, BounceSample bounce)
        {
            int i = bounce.Index;
            if (!TryExtrapolateFloorCrossing(frames[i - 2], frames[i - 1], true, out float descendingTime, out float descendingX)
                || !TryExtrapolateFloorCrossing(frames[i + 1], frames[i + 2], false, out float ascendingTime, out float ascendingX))
            {
                bounce.LegMismatch = float.PositiveInfinity;
            }
            else
            {
                bounce.LegMismatch = Mathf.Abs(ascendingX - descendingX);
            }

            float interpolatedBottomX = Mathf.Lerp(frames[i - 2].PosX, frames[i + 2].PosX, 0.5f);
            bounce.BottomError = Mathf.Abs(frames[i].PosX - interpolatedBottomX);
        }

        private static bool TryExtrapolateFloorCrossing(
            FrameSample first,
            FrameSample second,
            bool descending,
            out float crossingTime,
            out float crossingX)
        {
            crossingTime = 0f;
            crossingX = 0f;
            float dt = second.RenderTime - first.RenderTime;
            if (dt <= 0.000001f)
                return false;

            float firstVerticalVelocity = ((second.PosY - first.PosY) / dt) + (0.5f * Ctx.Gravity * dt);
            float horizontalVelocity = (second.PosX - first.PosX) / dt;
            FrameSample state = descending ? second : first;
            float verticalVelocity = descending
                ? firstVerticalVelocity - (Ctx.Gravity * dt)
                : firstVerticalVelocity;
            float height = state.PosY - SphereRadius;
            if (height < 0f)
                height = 0f;
            float discriminant = (verticalVelocity * verticalVelocity) + (2f * Ctx.Gravity * height);
            if (discriminant < 0f)
                return false;

            float root = Mathf.Sqrt(discriminant);
            float timeToFloor = descending
                ? 2f * height / Mathf.Max(0.000001f, root - verticalVelocity)
                : -2f * height / Mathf.Max(0.000001f, verticalVelocity + root);
            if (descending && height == 0f)
                timeToFloor = 0f;
            if (!descending && height == 0f)
                timeToFloor = 0f;
            crossingTime = state.RenderTime + timeToFloor;
            crossingX = state.PosX + (horizontalVelocity * timeToFloor);
            return true;
        }

        private static float WorstWarp(List<FrameSample> frames, int start, int end)
        {
            float worst = 0f;
            for (int i = Mathf.Max(2, start); i < Mathf.Min(frames.Count - 1, end); i++)
                worst = Mathf.Max(worst, frames[i].Warp);
            return worst;
        }

        private static void PrintWindow(string label, string kind, List<FrameSample> frames, int center)
        {
            int start = Mathf.Clamp(center - 5, 0, Mathf.Max(0, frames.Count - 10));
            int end = Mathf.Min(frames.Count, start + 10);
            System.Text.StringBuilder table = new();
            table.AppendLine($"[FerrofluidSphereBounceAlignmentValidation] {label} {kind}-bounce window center={center}: frame,t,alpha,renderX,renderY-R,dx,warp,physX,physY-R,velY");
            for (int i = start; i < end; i++)
            {
                FrameSample frame = frames[i];
                table.AppendLine(string.Format(
                    CultureInfo.InvariantCulture,
                    "{0},{1:F4},{2:F3},{3:F5},{4:F5},{5:F5},{6:F5},{7:F5},{8:F5},{9:F4}",
                    frame.Frame,
                    frame.RenderTime,
                    frame.Alpha,
                    frame.PosX,
                    frame.PosY - SphereRadius,
                    frame.Dx,
                    frame.Warp,
                    frame.PhysX,
                    frame.PhysY - SphereRadius,
                    frame.VelY));
            }

            Debug.Log(table.ToString());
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
