#if FERROFLUID_TWEAKS
#nullable enable

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace ChromaGLS.Settings
{
    internal static class FerrofluidStutterCounters
    {
        private static readonly double TicksToMs = 1000.0 / Stopwatch.Frequency;
        private static long _physicsStepTicks;
        private static long _physXSimulateTicks;
        private static long _lateUpdateTicks;
        private static long _preCullTicks;
        private static int _physicsStepCalls;
        private static int _physicsSubsteps;
        private static int _contactModifyCalls;
        private static int _contactModifyPairs;
        private static int _meshCacheAllocs;

        internal static bool Enabled { get; set; }

        internal static long BeginTimer() => Enabled ? Stopwatch.GetTimestamp() : 0L;

        internal static void AddPhysicsStep(long startTicks, int substeps)
        {
            if (!Enabled)
                return;
            _physicsStepTicks += Stopwatch.GetTimestamp() - startTicks;
            _physicsStepCalls++;
            _physicsSubsteps += substeps;
        }

        internal static void AddPhysXSimulate(long startTicks)
        {
            if (Enabled)
                _physXSimulateTicks += Stopwatch.GetTimestamp() - startTicks;
        }

        internal static void AddLateUpdate(long startTicks)
        {
            if (Enabled)
                _lateUpdateTicks += Stopwatch.GetTimestamp() - startTicks;
        }

        internal static void AddPreCull(long startTicks)
        {
            if (Enabled)
                _preCullTicks += Stopwatch.GetTimestamp() - startTicks;
        }

        internal static void IncrementContactModify(int pairs)
        {
            if (!Enabled)
                return;
            Interlocked.Increment(ref _contactModifyCalls);
            Interlocked.Add(ref _contactModifyPairs, pairs);
        }

        internal static void IncrementMeshCacheAlloc()
        {
            if (Enabled)
                _meshCacheAllocs++;
        }

        internal static FrameCounters ConsumeFrame()
        {
            var result = new FrameCounters
            {
                PhysicsStepMs = _physicsStepTicks * TicksToMs,
                PhysXSimulateMs = _physXSimulateTicks * TicksToMs,
                LateUpdateMs = _lateUpdateTicks * TicksToMs,
                PreCullMs = _preCullTicks * TicksToMs,
                PhysicsStepCalls = _physicsStepCalls,
                PhysicsSubsteps = _physicsSubsteps,
                ContactModifyCalls = Interlocked.Exchange(ref _contactModifyCalls, 0),
                ContactModifyPairs = Interlocked.Exchange(ref _contactModifyPairs, 0),
                MeshCacheAllocs = _meshCacheAllocs,
            };
            _physicsStepTicks = 0;
            _physXSimulateTicks = 0;
            _lateUpdateTicks = 0;
            _preCullTicks = 0;
            _physicsStepCalls = 0;
            _physicsSubsteps = 0;
            _meshCacheAllocs = 0;
            return result;
        }

        internal struct FrameCounters
        {
            public double PhysicsStepMs;
            public double PhysXSimulateMs;
            public double LateUpdateMs;
            public double PreCullMs;
            public int PhysicsStepCalls;
            public int PhysicsSubsteps;
            public int ContactModifyCalls;
            public int ContactModifyPairs;
            public int MeshCacheAllocs;
        }
    }

    internal sealed partial class FerrofluidGpuSimulation
    {
        internal StutterToySnapshot CaptureStutterSnapshot(Camera? camera)
        {
            int meshSide = Mathf.RoundToInt(Mathf.Sqrt(_surfaceMesh.vertexCount)) - 1;
            float distance = camera != null ? Vector3.Distance(camera.transform.position, _renderer.transform.position) : -1f;
            return new StutterToySnapshot
            {
                MeshResolution = meshSide,
                SurfaceSmoothingWidth = _surfaceSmoothingWidth,
                SurfaceCacheSize = _surfaceCacheSize,
                MeshPositionsEnabled = _meshPositionsEnabled,
                HasClippedSurface = _surfaceFrustumClipped,
                UsesPhysicsImpulse = _usesPhysicsImpulse,
                Distance = distance,
            };
        }

        internal struct StutterToySnapshot
        {
            public int MeshResolution;
            public int SurfaceSmoothingWidth;
            public int SurfaceCacheSize;
            public bool MeshPositionsEnabled;
            public bool HasClippedSurface;
            public bool UsesPhysicsImpulse;
            public float Distance;
        }
    }

    internal sealed class FerrofluidStutterProfiler : MonoBehaviour
    {
        private readonly List<FrameSample> _samples = new(2048);
        private readonly FrameTiming[] _timingBuffer = new FrameTiming[1];
        private string _outputDir = string.Empty;
        private Camera? _camera;
        private FirstPersonFlyingController? _fpfc;
        private FerrofluidPrimitiveEffect? _ferroCube;
        private FerrofluidPrimitiveEffect? _ferroSphere;
        private FerrofluidPrimitiveEffect? _fluidCube;
        private FerrofluidPrimitiveEffect? _fluidSphere;
        private FerrofluidGrabEnclosure _enclosure;
        private Vector3 _cameraPos = new(0f, 1.15f, -0.85f);
        private Quaternion _cameraRot = Quaternion.Euler(14f, 0f, 0f);
        private bool _lockCamera;
        private bool _frameTimingEnabled;
        private int _prevGc0;
        private int _prevGc1;
        private int _prevGc2;
        private FerrofluidGpuSimulation.StutterToySnapshot[] _prevToySnapshots = new FerrofluidGpuSimulation.StutterToySnapshot[4];
        private bool _hasPrevSnapshots;
#if !V1_29_1
        private Unity.Profiling.ProfilerRecorder _gcAllocBytes;
        private Unity.Profiling.ProfilerRecorder _gcAllocCount;
#endif

        internal void Configure(string outputDir)
        {
            _outputDir = outputDir;
            FerrofluidStutterCounters.Enabled = true;
        }

        private void Start()
        {
            StartCoroutine(Run());
        }

        private void LateUpdate()
        {
            if (_lockCamera && _camera != null)
                _camera.transform.SetPositionAndRotation(_cameraPos, _cameraRot);
        }

        private void OnDestroy()
        {
            FerrofluidStutterCounters.Enabled = false;
#if !V1_29_1
            if (_gcAllocBytes.Valid)
                _gcAllocBytes.Dispose();
            if (_gcAllocCount.Valid)
                _gcAllocCount.Dispose();
#endif
        }

        private static List<FerrofluidPrimitiveEffect> FindActivePrimitives()
        {
            var list = new List<FerrofluidPrimitiveEffect>(4);
            foreach (FerrofluidPrimitiveEffect effect in Resources.FindObjectsOfTypeAll<FerrofluidPrimitiveEffect>())
            {
                if (effect != null && effect.isActiveAndEnabled && effect.gameObject.activeInHierarchy && effect.gameObject.scene.IsValid())
                    list.Add(effect);
            }

            return list;
        }

        private void ResolvePrimitives()
        {
            _ferroCube = null;
            _ferroSphere = null;
            _fluidCube = null;
            _fluidSphere = null;
            foreach (FerrofluidPrimitiveEffect effect in FindActivePrimitives())
            {
                string n = effect.gameObject.name;
                if (n.Contains("Ferrofluid RoundedCube"))
                    _ferroCube = effect;
                else if (n.Contains("Ferrofluid Sphere"))
                    _ferroSphere = effect;
                else if (n.Contains("Fluid RoundedCube"))
                    _fluidCube = effect;
                else if (n.Contains("Fluid Sphere"))
                    _fluidSphere = effect;
            }
        }

        private IEnumerator Run()
        {
            Directory.CreateDirectory(_outputDir);
            Plugin.Log?.Info($"[ChromaGLS Stutter] waiting for menu camera and four grabbable primitives -> {_outputDir}");

            while (Camera.main == null)
                yield return null;

            _camera = Camera.main;
            while (true)
            {
                ResolvePrimitives();
                if (_ferroCube != null && _ferroCube.Grabbable != null
                    && _ferroSphere != null && _ferroSphere.Grabbable != null
                    && _fluidCube != null && _fluidCube.Grabbable != null
                    && _fluidSphere != null && _fluidSphere.Grabbable != null)
                {
                    break;
                }

                yield return null;
            }

            Transform? anchor = FerrofluidMagnetController.ResolvePlayerAnchor();
            if (anchor == null || !FerrofluidGrabPhysics.TryResolveEnclosure(anchor, out _enclosure))
            {
                _enclosure = new FerrofluidGrabEnclosure(new Vector3(0f, 0f, 1.5f), 2.9f, new Vector3(0f, 0f, -1.2f), Vector3.forward, 0f, 0f);
            }

            foreach (FirstPersonFlyingController fpfc in Resources.FindObjectsOfTypeAll<FirstPersonFlyingController>())
            {
                if (fpfc.gameObject.activeInHierarchy)
                {
                    _fpfc = fpfc;
                    _fpfc.enabled = false;
                    break;
                }
            }

#if !PRE_V1_40_8
            _frameTimingEnabled = FrameTimingManager.IsFeatureEnabled();
#endif
#if !V1_29_1
            _gcAllocBytes = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Memory, "GC Allocated In Frame");
            _gcAllocCount = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Memory, "GC Allocation In Frame Count");
#endif

            _lockCamera = true;
            _camera.transform.SetPositionAndRotation(_cameraPos, _cameraRot);

            // Brief menu settle without moving toys close to camera yet so first-grab & first-close remain genuinely cold.
            for (int i = 0; i < 90; i++)
                yield return null;

            bool holdWorst = Environment.GetEnvironmentVariable("CHROMAGLS_STUTTER_HOLD_WORST") == "1";
            if (holdWorst)
            {
                yield return HoldWorstClosePose();
                yield break;
            }

            var scenarios = new JArray();
            yield return RunColdFirstGrab(scenarios, "cold_first_grab_ferro_sphere", _ferroSphere!);
            yield return RunColdFirstGrab(scenarios, "cold_first_grab_ferro_cube", _ferroCube!);
            yield return RunWallBounceToCamera(scenarios, "wall_bounce_to_camera_ferro_sphere", _ferroSphere!, 3);
            yield return RunWallBounceToCamera(scenarios, "wall_bounce_to_camera_plain_sphere", _fluidSphere!, 2);
            yield return RunCylinderWallRide(scenarios, "cylinder_wall_ride_fast_sphere_22ms", _ferroSphere!, 22f, new Vector3(0f, 45f, 0f), 360);
            yield return RunCylinderWallRide(scenarios, "cylinder_wall_ride_spinning_cube_16rps", _ferroCube!, 15f, new Vector3(20f, 100f, 15f), 300);
            yield return RunAll4CloseChaos(scenarios, "all4_close_chaos", 300);

            var report = new JObject
            {
                ["capturedUtc"] = DateTime.UtcNow.ToString("O"),
                ["gameVersion"] = Application.version,
                ["unityVersion"] = Application.unityVersion,
                ["graphicsApi"] = SystemInfo.graphicsDeviceType.ToString(),
                ["screenWidth"] = Screen.width,
                ["screenHeight"] = Screen.height,
                ["targetFrameRate"] = Application.targetFrameRate,
                ["fixedDeltaTimeMs"] = Time.fixedDeltaTime * 1000f,
                ["enclosureCenter"] = new JArray(_enclosure.Center.x, _enclosure.Center.y, _enclosure.Center.z),
                ["enclosureRadius"] = _enclosure.Radius,
                ["scenarios"] = scenarios,
            };

            string outputPath = Path.Combine(_outputDir, "stutter-profile.json");
            File.WriteAllText(outputPath, report.ToString(Formatting.Indented));
            File.WriteAllText(Path.Combine(_outputDir, "stutter-done.txt"), DateTime.UtcNow.ToString("O"));
            Plugin.Log?.Info($"[ChromaGLS Stutter] wrote {outputPath}, quitting.");
            yield return null;
            Application.Quit();
        }

        private IEnumerator HoldWorstClosePose()
        {
            string readyPath = Path.Combine(_outputDir, "stutter-ready.txt");
            string holdPath = Path.Combine(_outputDir, "stutter-hold.txt");
            _cameraPos = new Vector3(0f, 0.50f, -0.45f);
            _cameraRot = Quaternion.Euler(14f, 0f, 0f);
            ParkAllFar();

            // Place all 4 toys right in front of the camera so both ferro toys reach width=8 / cache=512 / mesh=448
            // and both plain toys reach mesh=448, with active spin/velocity.
            SetToyMotion(_ferroSphere!, new Vector3(-0.24f, 0.34f, -0.02f), Vector3.zero, new Vector3(0f, 30f, 0f), kinematic: true);
            SetToyMotion(_ferroCube!, new Vector3(0.24f, 0.34f, -0.02f), Vector3.zero, new Vector3(0f, -25f, 0f), kinematic: true);
            SetToyMotion(_fluidSphere!, new Vector3(-0.42f, 0.30f, 0.25f), Vector3.zero, Vector3.zero, kinematic: true);
            SetToyMotion(_fluidCube!, new Vector3(0.42f, 0.30f, 0.25f), Vector3.zero, Vector3.zero, kinematic: true);

            for (int i = 0; i < 45; i++)
                yield return null;

            var states = new JArray();
            foreach (FerrofluidPrimitiveEffect? eff in new[] { _ferroSphere, _ferroCube, _fluidSphere, _fluidCube })
            {
                if (eff == null || eff.StutterSimulation == null)
                    continue;
                FerrofluidGpuSimulation.StutterToySnapshot snap = eff.StutterSimulation.CaptureStutterSnapshot(_camera);
                states.Add(new JObject
                {
                    ["name"] = eff.gameObject.name,
                    ["distance"] = snap.Distance,
                    ["mesh"] = snap.MeshResolution,
                    ["smooth"] = snap.SurfaceSmoothingWidth,
                    ["cache"] = snap.SurfaceCacheSize,
                    ["meshPos"] = snap.MeshPositionsEnabled,
                    ["clipped"] = snap.HasClippedSurface,
                });
            }

            File.WriteAllText(readyPath, new JObject { ["mode"] = "worst_close", ["toys"] = states }.ToString(Formatting.Indented));
            while (true)
            {
                if (File.Exists(holdPath) && File.ReadAllText(holdPath).Trim().Equals("quit", StringComparison.OrdinalIgnoreCase))
                    break;
                yield return null;
            }

            Application.Quit();
        }

        private IEnumerator RunColdFirstGrab(JArray scenarios, string name, FerrofluidPrimitiveEffect target)
        {
            BeginRecording();
            var attachObj = new GameObject("ChromaGLS Stutter Grab Attach") { hideFlags = HideFlags.HideAndDontSave };
            Vector3 startPos = target.transform.position;
            attachObj.transform.SetPositionAndRotation(startPos + (Vector3.up * 0.2f), Quaternion.identity);

            var wait = new WaitForEndOfFrame();
            for (int i = 0; i < 20; i++)
            {
                yield return wait;
                RecordFrame(target, "pre_grab");
            }

            // Real first-time Acquire + rapid whip toward camera (sweeping 2.5 m -> 0.35 m) + release.
            target.Grabbable!.Acquire(attachObj.transform, startPos + (Vector3.up * 0.25f));
            Vector3 closeTarget = _cameraPos + (_cameraRot * new Vector3(0f, -0.05f, 0.36f));
            for (int i = 0; i < 90; i++)
            {
                float t = Mathf.Clamp01(i / 45f);
                attachObj.transform.position = Vector3.Lerp(startPos + (Vector3.up * 0.25f), closeTarget, t);
                target.Grabbable.SampleGrabTarget(Time.unscaledDeltaTime, Time.unscaledTime);
                yield return wait;
                RecordFrame(target, i == 0 ? "acquire" : i < 45 ? "pull_to_camera" : "hold_close");
            }

            target.Grabbable.Release();
            Destroy(attachObj);
            for (int i = 0; i < 60; i++)
            {
                yield return wait;
                RecordFrame(target, "after_release");
            }

            scenarios.Add(FinishScenario(name));
        }

        private IEnumerator RunWallBounceToCamera(JArray scenarios, string name, FerrofluidPrimitiveEffect target, int throws)
        {
            ParkAllFar();
            _cameraPos = new Vector3(0f, 1.05f, -0.85f);
            _cameraRot = Quaternion.Euler(8f, 0f, 0f);
            for (int i = 0; i < 20; i++)
                yield return null;

            BeginRecording();
            var wait = new WaitForEndOfFrame();
            for (int t = 0; t < throws; t++)
            {
                // Throw from near camera straight into the front curved wall so it rebounds directly toward the camera.
                SetToyMotion(target, new Vector3(0.05f * (t - 1), 1.05f, 0.6f), new Vector3(0f, 1.6f, 14.5f), new Vector3(12f, 0f, 0f), kinematic: false);
                for (int f = 0; f < 170; f++)
                {
                    yield return wait;
                    RecordFrame(target, $"throw_{t}");
                }
            }

            scenarios.Add(FinishScenario(name));
        }

        private IEnumerator RunCylinderWallRide(
            JArray scenarios,
            string name,
            FerrofluidPrimitiveEffect target,
            float tangentialSpeed,
            Vector3 angularVelocity,
            int frames)
        {
            ParkAllFar();
            _cameraPos = new Vector3(0f, 1.35f, -0.6f);
            _cameraRot = Quaternion.Euler(14f, 0f, 0f);
            for (int i = 0; i < 20; i++)
                yield return null;

            BeginRecording();
            var wait = new WaitForEndOfFrame();

            // Place right next to the curved cylinder wall (+X side) and launch tangentially (+Z) so centrifugal force
            // keeps it riding rapidly around the cylinder wall with constant high-speed contacts.
            float wallOffset = Mathf.Max(0.5f, _enclosure.Radius - 0.30f);
            Vector3 spawn = new(_enclosure.Center.x + wallOffset, _enclosure.FloorY + 1.25f, _enclosure.Center.z);
            Vector3 launchVel = new(2.5f, 1.4f, tangentialSpeed);
            SetToyMotion(target, spawn, launchVel, angularVelocity, kinematic: false);

            for (int f = 0; f < frames; f++)
            {
                yield return wait;
                RecordFrame(target, "wall_ride");
            }

            scenarios.Add(FinishScenario(name));
        }

        private IEnumerator RunAll4CloseChaos(JArray scenarios, string name, int frames)
        {
            _cameraPos = new Vector3(0f, 0.75f, -0.75f);
            _cameraRot = Quaternion.Euler(16f, 0f, 0f);
            for (int i = 0; i < 15; i++)
                yield return null;

            BeginRecording();
            var wait = new WaitForEndOfFrame();
            SetToyMotion(_ferroSphere!, new Vector3(-0.35f, 0.70f, 0.15f), new Vector3(1.2f, 2.5f, 5.5f), new Vector3(25f, 50f, 15f), kinematic: false);
            SetToyMotion(_ferroCube!, new Vector3(0.35f, 0.70f, 0.15f), new Vector3(-1.4f, 2.2f, 5.0f), new Vector3(30f, 80f, -20f), kinematic: false);
            SetToyMotion(_fluidSphere!, new Vector3(-0.45f, 0.65f, 0.55f), new Vector3(0.8f, 2.0f, -2.5f), new Vector3(10f, 20f, 0f), kinematic: false);
            SetToyMotion(_fluidCube!, new Vector3(0.45f, 0.65f, 0.55f), new Vector3(-0.8f, 2.0f, -2.5f), new Vector3(15f, -45f, 10f), kinematic: false);

            for (int f = 0; f < frames; f++)
            {
                yield return wait;
                RecordFrame(_ferroSphere!, "chaos");
            }

            scenarios.Add(FinishScenario(name));
        }

        private void ParkAllFar()
        {
            SetToyMotion(_ferroCube!, new Vector3(-1.8f, 0.30f, 2.2f), Vector3.zero, Vector3.zero, kinematic: false);
            SetToyMotion(_ferroSphere!, new Vector3(1.8f, 0.30f, 2.2f), Vector3.zero, Vector3.zero, kinematic: false);
            SetToyMotion(_fluidCube!, new Vector3(-1.8f, 0.30f, 1.2f), Vector3.zero, Vector3.zero, kinematic: false);
            SetToyMotion(_fluidSphere!, new Vector3(1.8f, 0.30f, 1.2f), Vector3.zero, Vector3.zero, kinematic: false);
        }

#pragma warning disable CS0618 // Rigidbody.velocity spans every supported Unity version.
        private static void SetToyMotion(
            FerrofluidPrimitiveEffect effect,
            Vector3 position,
            Vector3 velocity,
            Vector3 angularVelocity,
            bool kinematic)
        {
            FerrofluidGrabbable? g = effect.Grabbable;
            if (g == null)
                return;
            g.Release();
            Rigidbody body = g.PhysicsBody;
            body.isKinematic = kinematic;
            body.position = position;
            if (!kinematic)
            {
                body.WakeUp();
                body.velocity = velocity;
                body.angularVelocity = angularVelocity;
            }

            effect.transform.position = position;
        }
#pragma warning restore CS0618

        private void BeginRecording()
        {
            _samples.Clear();
            _hasPrevSnapshots = false;
            _prevGc0 = GC.CollectionCount(0);
            _prevGc1 = GC.CollectionCount(1);
            _prevGc2 = GC.CollectionCount(2);
            FerrofluidStutterCounters.ConsumeFrame();
        }

        private void RecordFrame(FerrofluidPrimitiveEffect focus, string phase)
        {
            FerrofluidStutterCounters.FrameCounters c = FerrofluidStutterCounters.ConsumeFrame();
            double gpuMs = -1;
            double cpuMs = -1;
            double mainMs = -1;
            double renderMs = -1;
            double waitMs = -1;
            if (_frameTimingEnabled)
            {
                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1, _timingBuffer) > 0)
                {
                    FrameTiming t = _timingBuffer[0];
                    gpuMs = t.gpuFrameTime;
                    cpuMs = t.cpuFrameTime;
#if !PRE_V1_40_8
                    mainMs = t.cpuMainThreadFrameTime;
                    renderMs = t.cpuRenderThreadFrameTime;
                    waitMs = t.cpuMainThreadPresentWaitTime;
#endif
                }
            }

            int gc0 = GC.CollectionCount(0);
            int gc1 = GC.CollectionCount(1);
            int gc2 = GC.CollectionCount(2);
            int dGc0 = gc0 - _prevGc0;
            int dGc1 = gc1 - _prevGc1;
            int dGc2 = gc2 - _prevGc2;
            _prevGc0 = gc0;
            _prevGc1 = gc1;
            _prevGc2 = gc2;

            long gcBytes = 0;
            long gcCount = 0;
#if !V1_29_1
            if (_gcAllocBytes.Valid)
                gcBytes = _gcAllocBytes.LastValue;
            if (_gcAllocCount.Valid)
                gcCount = _gcAllocCount.LastValue;
#endif

            int transitions = 0;
            FerrofluidPrimitiveEffect?[] all = { _ferroCube, _ferroSphere, _fluidCube, _fluidSphere };
            for (int i = 0; i < 4; i++)
            {
                FerrofluidPrimitiveEffect? eff = all[i];
                if (eff == null || eff.StutterSimulation == null)
                    continue;
                FerrofluidGpuSimulation.StutterToySnapshot snap = eff.StutterSimulation.CaptureStutterSnapshot(_camera);
                if (_hasPrevSnapshots)
                {
                    FerrofluidGpuSimulation.StutterToySnapshot prev = _prevToySnapshots[i];
                    if (snap.MeshResolution != prev.MeshResolution)
                        transitions |= 1;
                    if (snap.SurfaceSmoothingWidth != prev.SurfaceSmoothingWidth)
                        transitions |= 2;
                    if (snap.SurfaceCacheSize != prev.SurfaceCacheSize)
                        transitions |= 4;
                    if (snap.MeshPositionsEnabled != prev.MeshPositionsEnabled)
                        transitions |= 8;
                    if (snap.HasClippedSurface != prev.HasClippedSurface)
                        transitions |= 16;
                    if (snap.UsesPhysicsImpulse != prev.UsesPhysicsImpulse)
                        transitions |= 32;
                }

                _prevToySnapshots[i] = snap;
            }

            _hasPrevSnapshots = true;
            FerrofluidGpuSimulation.StutterToySnapshot focusSnap = focus.StutterSimulation!.CaptureStutterSnapshot(_camera);
            float focusSpeed = focus.Grabbable != null ? focus.Grabbable.BodyVelocity.magnitude : 0f;
            float focusSpin = focus.Grabbable != null ? focus.Grabbable.BodyAngularVelocity.magnitude : 0f;

            _samples.Add(new FrameSample
            {
                FrameCount = Time.frameCount,
                Phase = phase,
                UnscaledDeltaMs = Time.unscaledDeltaTime * 1000f,
                GpuMs = gpuMs,
                CpuMs = cpuMs,
                MainMs = mainMs,
                RenderMs = renderMs,
                PresentWaitMs = waitMs,
                PhysicsStepMs = c.PhysicsStepMs,
                PhysXSimulateMs = c.PhysXSimulateMs,
                LateUpdateMs = c.LateUpdateMs,
                PreCullMs = c.PreCullMs,
                PhysicsStepCalls = c.PhysicsStepCalls,
                PhysicsSubsteps = c.PhysicsSubsteps,
                ContactModifyCalls = c.ContactModifyCalls,
                ContactModifyPairs = c.ContactModifyPairs,
                MeshCacheAllocs = c.MeshCacheAllocs,
                Gc0 = dGc0,
                Gc1 = dGc1,
                Gc2 = dGc2,
                GcAllocBytes = gcBytes,
                GcAllocCount = gcCount,
                TransitionMask = transitions,
                FocusDistance = focusSnap.Distance,
                FocusSpeed = focusSpeed,
                FocusSpin = focusSpin,
                FocusMesh = focusSnap.MeshResolution,
                FocusSmooth = focusSnap.SurfaceSmoothingWidth,
                FocusCache = focusSnap.SurfaceCacheSize,
                FocusMeshPos = focusSnap.MeshPositionsEnabled,
                FocusClipped = focusSnap.HasClippedSurface,
            });
        }

        private JObject FinishScenario(string name)
        {
            var arr = new JArray();
            for (int i = 0; i < _samples.Count; i++)
            {
                FrameSample s = _samples[i];
                arr.Add(new JObject
                {
                    ["f"] = s.FrameCount,
                    ["ph"] = s.Phase,
                    ["dt"] = Math.Round(s.UnscaledDeltaMs, 3),
                    ["gpu"] = Math.Round(s.GpuMs, 3),
                    ["cpu"] = Math.Round(s.CpuMs, 3),
                    ["main"] = Math.Round(s.MainMs, 3),
                    ["rnd"] = Math.Round(s.RenderMs, 3),
                    ["wait"] = Math.Round(s.PresentWaitMs, 3),
                    ["phys"] = Math.Round(s.PhysicsStepMs, 3),
                    ["physx"] = Math.Round(s.PhysXSimulateMs, 3),
                    ["late"] = Math.Round(s.LateUpdateMs, 3),
                    ["precull"] = Math.Round(s.PreCullMs, 3),
                    ["pcalls"] = s.PhysicsStepCalls,
                    ["psub"] = s.PhysicsSubsteps,
                    ["cmod"] = s.ContactModifyCalls,
                    ["cpairs"] = s.ContactModifyPairs,
                    ["mcal"] = s.MeshCacheAllocs,
                    ["gc"] = new JArray(s.Gc0, s.Gc1, s.Gc2),
                    ["gcb"] = s.GcAllocBytes,
                    ["gcc"] = s.GcAllocCount,
                    ["tr"] = s.TransitionMask,
                    ["dist"] = Math.Round(s.FocusDistance, 3),
                    ["spd"] = Math.Round(s.FocusSpeed, 2),
                    ["spin"] = Math.Round(s.FocusSpin, 1),
                    ["mesh"] = s.FocusMesh,
                    ["sm"] = s.FocusSmooth,
                    ["csz"] = s.FocusCache,
                    ["mp"] = s.FocusMeshPos ? 1 : 0,
                    ["clip"] = s.FocusClipped ? 1 : 0,
                });
            }

            Plugin.Log?.Info($"[ChromaGLS Stutter] scenario={name} frames={_samples.Count}");
            return new JObject { ["name"] = name, ["frames"] = arr };
        }

        private struct FrameSample
        {
            public int FrameCount;
            public string Phase;
            public float UnscaledDeltaMs;
            public double GpuMs;
            public double CpuMs;
            public double MainMs;
            public double RenderMs;
            public double PresentWaitMs;
            public double PhysicsStepMs;
            public double PhysXSimulateMs;
            public double LateUpdateMs;
            public double PreCullMs;
            public int PhysicsStepCalls;
            public int PhysicsSubsteps;
            public int ContactModifyCalls;
            public int ContactModifyPairs;
            public int MeshCacheAllocs;
            public int Gc0;
            public int Gc1;
            public int Gc2;
            public long GcAllocBytes;
            public long GcAllocCount;
            public int TransitionMask;
            public float FocusDistance;
            public float FocusSpeed;
            public float FocusSpin;
            public int FocusMesh;
            public int FocusSmooth;
            public int FocusCache;
            public bool FocusMeshPos;
            public bool FocusClipped;
        }
    }
}
#endif
