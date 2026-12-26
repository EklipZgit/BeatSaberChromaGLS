using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using ChromaGLS.Settings;
using HarmonyLib;
using IPA;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ChromaGLS.LiveTests
{
    [Plugin(RuntimeOptions.DynamicInit)]
    public sealed class Plugin
    {
        private GameObject host;
        private Harmony harmony;
        private ScenarioMenu menu;

        [OnEnable]
        public void Enable()
        {
            string output = Environment.GetEnvironmentVariable("CHROMAGLS_LIVE_TESTS");
            harmony = new Harmony("chromagls.live-tests");
            harmony.PatchAll(typeof(Plugin).Assembly);
            host = new GameObject("ChromaGLS live physics tests");
            Object.DontDestroyOnLoad(host);
            LiveSuite suite = host.AddComponent<LiveSuite>();
            bool smokeMenu = Environment.GetEnvironmentVariable("CHROMAGLS_LIVE_MENU_SMOKE") == "1";
            if (string.IsNullOrEmpty(output) || smokeMenu)
            {
                menu = new ScenarioMenu(suite);
                if (smokeMenu && !string.IsNullOrEmpty(output))
                {
                    Application.runInBackground = true;
                    suite.StartCoroutine(menu.Smoke(output));
                }
            }
            else
            {
                Application.runInBackground = true;
                suite.Queue(Scenario.All, output);
            }
        }

        [OnDisable]
        public void Disable()
        {
            menu?.Dispose();
            harmony?.UnpatchSelf();
            if (host != null)
                Object.Destroy(host);
        }
    }

    internal enum Scenario
    {
        All, CenteredDrop, OffCornerDrop, Tilted3, Tilted9, HeldSlow, HeldFast, FloorRoll, WallRoll, CornerGrip, GrabReposition, FastThrow, SphereWall, SecondaryMagnet, GripRecovery, HeldSweepContact,
    }

    [HarmonyPatch(typeof(FerrofluidGrabbable), nameof(FerrofluidGrabbable.SnapFloorContact))]
    internal static class ContactObservation
    {
        private static void Prefix(FerrofluidGrabbable __instance, Collision collision)
            => LiveSuite.Active?.RecordContact(__instance, collision);
    }

    [HarmonyPatch(typeof(FerrofluidPhysicsWorld), nameof(FerrofluidPhysicsWorld.Step))]
    internal static class VirtualSpinInput
    {
        private static void Prefix(FerrofluidPhysicsWorld __instance)
            => LiveSuite.Active?.ApplySpinInput(__instance);
    }

    [HarmonyPatch(typeof(FerrofluidGrabbable), nameof(FerrofluidGrabbable.CaptureCurrentPhysicsPose))]
    internal static class SweepObservation
    {
        private static void Postfix(FerrofluidGrabbable __instance, float stepSeconds)
            => LiveSuite.Active?.RecordAxis(__instance, stepSeconds);
    }

    [HarmonyPatch(typeof(VRController), nameof(VRController.triggerValue), MethodType.Getter)]
    internal static class VirtualThrowTrigger
    {
        private static bool Prefix(VRController __instance, ref float __result)
        {
            LiveSuite suite = LiveSuite.Active;
            if (suite == null || !suite.IsThrowController(__instance))
                return true;

            __result = suite.ThrowTriggerReleased ? 0f : 1f;
            return false;
        }
    }

    [HarmonyPatch(typeof(VRController), nameof(VRController.thumbstick), MethodType.Getter)]
    internal static class VirtualThrowStick
    {
        private static bool Prefix(VRController __instance, ref Vector2 __result)
        {
            if (LiveSuite.Active?.IsThrowController(__instance) != true)
                return true;

            __result = Vector2.zero;
            return false;
        }
    }

    [DefaultExecutionOrder(31000)]
    public sealed class LiveSuite : MonoBehaviour
    {
        private static readonly Vector3 Diagonal = Vector3.one.normalized;
        private static readonly Quaternion Upright = Quaternion.FromToRotation(Diagonal, Vector3.up);
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
        private readonly StringBuilder results = new StringBuilder("Case\tStatus\tMeasurements\n");
        private readonly StringBuilder trace = new StringBuilder("case,time,kind,px,py,pz,vx,vy,vz,wx,wy,wz,qx,qy,qz,qw,contactId,cx,cy,cz,nx,ny,nz,separation\n");
        private readonly StringBuilder axisTrace = new StringBuilder("case,t,dt,wx,wy,wz\n");
        private readonly List<Collider> suspendedColliders = new List<Collider>();
        private FerrofluidGrabbable cube;
        private Rigidbody body;
        private Transform hand;
        private IEnumerator cases;
        private Vector3 floorCenter;
        private Vector3 localTip;
        private float floorY;
        private int floorId;
        private int wallId;
        private int floorHits;
        private int wallHits;
        private bool failed;
        private bool spinRequested;
        private string phase;
        private FerrofluidGrabbable wallSphere;
        private SphereWallRun sphereWallRun;
        private SecondaryMagnetProbe magnetProbe;
        private readonly StringBuilder sphereWallTrace = new StringBuilder("case,t,dt,x,y,z,vx,vy,vz,wx,wy,wz,gap\n");
        private Scenario? requested;
        private float startAfter;
        private AxisMotion sweepMotion;
        private float sweepTime;
        private VRController throwController;
        private bool throwReleaseMeasured;
        private Vector3 previousThrowPosition;
        private float previousThrowTime;

        internal bool ThrowTriggerReleased { get; private set; }

        internal bool IsThrowController(VRController controller) => controller == throwController;

        internal static LiveSuite Active { get; private set; }
        private string Output { get; set; }

        internal bool Queue(Scenario scenario, string output = null)
        {
            if (requested.HasValue || cases != null)
                return false;
            if (output == null && FerrofluidPhysicsWorld.Active == null)
            {
                Debug.LogWarning("[ChromaGLS Live Tests] Enable the menu ferrofluid cube before replaying a scenario.");
                return false;
            }
            requested = scenario;
            Output = output;
            startAfter = Time.unscaledTime + (output == null ? 0.3f : 0f);
            return true;
        }

        private void Update()
        {
            magnetProbe?.Aim();
            if (cases != null || !requested.HasValue || Time.unscaledTime < startAfter)
                return;

            try
            {
                if (Application.version.Split('_')[0] != "1.44.1")
                    throw new InvalidOperationException($"Expected Beat Saber 1.44.1, found {Application.version}.");

                if (FerrofluidPhysicsWorld.Active == null)
                    return;
                foreach (FerrofluidGrabbable candidate in Object.FindObjectsByType<FerrofluidGrabbable>(FindObjectsSortMode.None))
                {
                    if (candidate._world != FerrofluidPhysicsWorld.Active || candidate._grabShape.IsSphere || candidate._floorCollider == null)
                        continue;
                    if (candidate.name != "ChromaGLS Ferrofluid RoundedCube")
                        continue;

                    cube = candidate;
                    body = cube.PhysicsBody;
                    BoxCollider collider = (BoxCollider)cube.BodyCollider;
                    localTip = collider.center + collider.size * 0.5f;
                    floorY = cube._enclosure.FloorY;
                    floorCenter = new Vector3(cube._enclosure.Center.x, floorY, cube._enclosure.Center.z);
                    floorId = cube._floorCollider.GetInstanceID();
                    wallId = cube._wallColliderInstanceId;
                    IsolateContacts();
                    hand = new GameObject("Live test virtual grab target").transform;
                    hand.SetParent(transform);
                    if (Output != null)
                        WriteIdentity();
                    Active = this;
                    cases = RunCases();
                    Debug.Log($"[ChromaGLS Live Tests] Started {requested.Value}.");
                    break;
                }
            }
            catch (Exception ex)
            {
                Finish(ex);
            }
        }

        private void FixedUpdate()
        {
            if (cases == null)
                return;

            try
            {
                if (phase != null)
                    Record("body", 0, Vector3.zero, Vector3.zero, 0);
                if (cube == null)
                    throw new InvalidOperationException("The menu cube was unloaded during a scenario.");
                if (!cases.MoveNext())
                    Finish(null);
            }
            catch (Exception ex)
            {
                Finish(ex);
            }
        }

        private void LateUpdate()
        {
            magnetProbe?.Sample();
            if (throwController == null || throwReleaseMeasured)
                return;

            if (!ThrowTriggerReleased)
            {
                previousThrowPosition = cube.transform.position;
                previousThrowTime = Time.unscaledTime;
                hand.position += Vector3.right * 0.55f;
                ThrowTriggerReleased = true;
                return;
            }

            Vector3 travel = cube.transform.position - previousThrowPosition;
            float frameTime = Time.unscaledTime - previousThrowTime;
            Vector3 expected = travel / frameTime;
            Vector3 released = body.GetPointVelocity(body.position);
            float velocityError = Vector3.Distance(released, expected);
            Check(phase, !cube.IsHeld && travel.x >= 0.22f && velocityError <= 0.1f,
                $"held={cube.IsHeld}, last-frame travel={travel.x:F3} m in {frameTime * 1000f:F2} ms, expected={expected.x:F2} m/s, released={released.x:F2} m/s, velocity error={velocityError:F3} m/s");
            throwReleaseMeasured = true;
        }

        private IEnumerator RunCases()
        {
            const float spin15 = 15f * 2f * Mathf.PI;
            const float spin20 = 20f * 2f * Mathf.PI;
            Vector3 scale = body.transform.lossyScale;
            float faceOffset = 0.01f * Mathf.Sqrt(0.5f);
            Vector3 offTip = localTip - new Vector3(faceOffset / scale.x, 0f, faceOffset / scale.z);
            for (int offset = 0; offset < 2; offset++)
            {
                if (!Includes(offset == 0 ? Scenario.CenteredDrop : Scenario.OffCornerDrop))
                    continue;
                phase = offset == 0 ? "Centered drop" : "Off-corner drop";
                BeginGrab(offset == 0 ? localTip : offTip);
                for (float t = 0; t < 0.65f; t += Time.fixedDeltaTime)
                    yield return null;

                float hangError = Vector3.Angle(hand.position - body.worldCenterOfMass, Vector3.up);
                IEnumerator spinUp = SpinUp(spin15);
                while (spinUp.MoveNext())
                    yield return null;
                for (float t = 0; t < 0.18f; t += Time.fixedDeltaTime)
                    yield return null;

                float airError = AxisError();
                float airSpin = body.angularVelocity.magnitude;
                if (offset != 0)
                    Check("Off-corner in air", hangError <= 4f && airError >= 0.6f && airSpin >= spin15 * 0.9f,
                        $"hang error={hangError:F2} deg, diagonal error={airError:F2} deg, spin={airSpin:F1} rad/s");
                cube.Release();
                floorHits = 0;
                Vector3 launchTip = TipPosition();
                float worstError = 0f;
                float lateError = 0f;
                float lateTipTravel = 0f;
                Vector3 lateTip = Vector3.zero;
                for (float t = 0; t < 2.2f; t += Time.fixedDeltaTime)
                {
                    yield return null;
                    if (floorHits == 0)
                        continue;
                    if (t < 0.85f)
                        worstError = Mathf.Max(worstError, AxisError());
                    if (t >= 1.45f)
                    {
                        if (lateTip == Vector3.zero)
                            lateTip = TipPosition();
                        lateError = Mathf.Max(lateError, AxisError());
                        lateTipTravel = Mathf.Max(lateTipTravel, Horizontal(TipPosition() - lateTip).magnitude);
                    }
                }

                float spin = body.angularVelocity.magnitude;
                float tipTravel = Horizontal(TipPosition() - launchTip).magnitude;
                string stats = $"floor samples={floorHits}, hang error={hangError:F2} deg, air error={airError:F2} deg, early peak={worstError:F2} deg, late peak={lateError:F2} deg, tip travel={tipTravel:F3} m, late travel={lateTipTravel:F3} m, spin={spin:F1} rad/s";
                if (offset == 0)
                    Check("Centered drop", floorHits > 0 && hangError <= 4f && lateError <= 4f && airSpin >= spin15 * 0.9f
                        && spin > spin15 * 0.65f && tipTravel < 0.08f, stats);
                else
                    Check("Off-corner recovery", floorHits > 0 && lateTip != Vector3.zero && lateError <= Mathf.Max(airError, worstError) * 0.75f && lateTipTravel < 0.05f && spin > spin15 * 0.60f, stats);
            }

            foreach (float tiltDegrees in new[] { 3f, 9f })
            {
                if (!Includes(tiltDegrees == 3f ? Scenario.Tilted3 : Scenario.Tilted9))
                    continue;

                phase = $"{tiltDegrees:F0}° tilted drop";
                BeginGrab(localTip);
                for (float t = 0; t < 0.5f; t += Time.fixedDeltaTime)
                    yield return null;

                Quaternion tilted = Quaternion.AngleAxis(tiltDegrees, Vector3.forward) * Upright;
                cube.Release();
                Place(floorCenter, tilted, 0.035f, Vector3.down * 0.2f, (tilted * Diagonal) * spin20);
                Vector3 driftStart = Vector3.zero;
                Vector3 driftMiddle = Vector3.zero;
                Vector3 previousHeading = Vector3.zero;
                float turn = 0f;
                float absoluteTurn = 0f;
                float timeOnFloor = 0f;
                for (float t = 0; t < 3.4f; t += Time.fixedDeltaTime)
                {
                    yield return null;
                    if (floorHits == 0)
                        continue;
                    timeOnFloor += Time.fixedDeltaTime;
                    Vector3 heading = Horizontal(body.angularVelocity);
                    if (previousHeading != Vector3.zero)
                    {
                        float change = Vector3.SignedAngle(previousHeading, heading, Vector3.up);
                        turn += change;
                        absoluteTurn += Mathf.Abs(change);
                    }
                    previousHeading = heading;
                    if (driftStart == Vector3.zero)
                        driftStart = TipPosition();
                    if (timeOnFloor >= 1.5f && driftMiddle == Vector3.zero)
                        driftMiddle = TipPosition();
                }

                float expectedRate = FerrofluidGrabPhysics.GravityMagnitude * body.mass * cube._grabShape.BoundingRadius
                    / (body.inertiaTensor.y * spin20) * Mathf.Rad2Deg;
                float measuredRate = turn / Mathf.Max(0.01f, timeOnFloor);
                float tilt = Vector3.Angle(body.angularVelocity, Vector3.up);
                Check($"{tiltDegrees:F0}° precession", floorHits > 0 && measuredRate > expectedRate * 0.25f && measuredRate < expectedRate * 3f
                    && turn > absoluteTurn * 0.6f && tilt >= tiltDegrees * 0.2f && tilt < tiltDegrees + 9f && body.angularVelocity.magnitude > spin20 * 0.65f,
                    $"heading={turn:F1} deg, rate={measuredRate:F1} deg/s, fast-top estimate={expectedRate:F1} deg/s, tilt={tilt:F2} deg");
                Vector3 firstDrift = Horizontal(driftMiddle - driftStart);
                Vector3 secondDrift = Horizontal(TipPosition() - driftMiddle);
                float travelTurn = Vector3.Angle(firstDrift, secondDrift);
                Check($"{tiltDegrees:F0}° contact drift", floorHits > 0 && driftMiddle != Vector3.zero && firstDrift.magnitude > 0.02f
                    && secondDrift.magnitude > 0.02f && travelTurn >= 20f,
                    $"contact travel={firstDrift.magnitude:F3}/{secondDrift.magnitude:F3} m, direction change={travelTurn:F1} deg");
            }

            foreach (float sweepDuration in new[] { 1.2f, 0.4f })
            {
                if (!Includes(sweepDuration > 1f ? Scenario.HeldSlow : Scenario.HeldFast))
                    continue;
                phase = sweepDuration > 1f ? "Held slow lateral sweep" : "Held fast lateral sweep";
                BeginGrab(localTip, 1.0f);
                for (float t = 0; t < 0.65f; t += Time.fixedDeltaTime)
                    yield return null;

                IEnumerator spinUp = SpinUp(spin15);
                while (spinUp.MoveNext())
                    yield return null;

                for (float t = 0; t < 0.25f; t += Time.fixedDeltaTime)
                    yield return null;

                Vector3 initialAxis = body.angularVelocity;
                Vector3 sweepStart = hand.position;
                Vector3 pivotStart = body.position + (body.rotation * Vector3.Scale(localTip, body.transform.lossyScale));
                Vector3 lever = body.worldCenterOfMass - pivotStart;
                Vector3 tensor = body.inertiaTensor;
                float inertia = (tensor.x + tensor.y + tensor.z) / 3f;
                if ((tensor - Vector3.one * inertia).magnitude > inertia * 0.01f)
                    throw new InvalidOperationException($"The held-top reference assumes a cube with isotropic COM inertia. Measured {tensor}.");

                float gravity = FerrofluidGrabPhysics.GravityMagnitude;
                AxisMotion reference = HeldTopReference.Calculate(body.mass, inertia, lever, initialAxis, gravity, sweepDuration, 0.0005f);
                AxisMotion coarse = HeldTopReference.Calculate(body.mass, inertia, lever, initialAxis, gravity, sweepDuration, 0.001f);
                if (Mathf.Abs(reference.PeakRate - coarse.PeakRate) > reference.PeakRate * 0.02f
                    || Mathf.Abs(reference.Path - coarse.Path) > reference.Path * 0.02f)
                {
                    throw new InvalidOperationException("The held-top reference did not converge when the integration step was halved.");
                }
                sweepMotion = new AxisMotion(initialAxis);
                sweepTime = 0f;
                float maximumPivotTravel = 0;
                for (float t = 0; t < sweepDuration + HeldTopReference.SettleSeconds; t += Time.fixedDeltaTime)
                {
                    hand.position = sweepStart + Vector3.right * HeldTopReference.Position(t, sweepDuration);
                    yield return null;
                    Vector3 pivot = body.position + (body.rotation * Vector3.Scale(localTip, body.transform.lossyScale));
                    maximumPivotTravel = Mathf.Max(maximumPivotTravel, pivot.x - pivotStart.x);
                }

                AxisMotion measured = sweepMotion;
                sweepMotion = null;
                float margin = HeldTopReference.ComplianceMargin;
                Check(phase, floorHits == 0 && measured.PeakRate <= reference.PeakRate * margin
                    && measured.Path <= reference.Path * margin && measured.PeakAngle <= reference.PeakAngle * margin
                    && maximumPivotTravel >= 0.20f && initialAxis.magnitude > spin15 * 0.9f && body.angularVelocity.magnitude > spin15 * 0.7f,
                    $"mass={body.mass:F2} kg, I={inertia:F5} kg m^2, L={inertia * initialAxis.magnitude:F2} kg m^2/s, lever={lever.magnitude:F3} m, pivot travel={maximumPivotTravel:F3} m, peak angle={measured.PeakAngle:F1}/{reference.PeakAngle:F1} deg, peak turn rate={measured.PeakRate:F0}/{reference.PeakRate:F0} deg/s, total axis travel={measured.Path:F1}/{reference.Path:F1} deg (live/reference)");
                cube.Release();
            }

            if (Includes(Scenario.GrabReposition))
            {
                phase = "Progressive grab correction";
                StringBuilder corrections = new StringBuilder();
                float physicsCurveError = 0f;
                float renderCurveError = 0f;
                foreach ((float gap, float fraction) in new[]
                {
                    (0.10f, 0f), (0.11f, 1f / 90f), (0.24f, 14f / 90f), (0.26f, 16f / 90f),
                    (0.55f, 0.5f), (0.99f, 89f / 90f), (1f, 1f),
                })
                {
                    BeginGrab(localTip, 1.0f);
                    yield return null;

                    Vector3 pivot = GetPivot();
                    Vector3 expectedPivot = pivot + (Vector3.right * (gap * fraction));
                    cube.RenderPhysicsPose(1f);
                    hand.position = pivot + (Vector3.right * gap);
                    cube.SampleGrabTarget(Time.unscaledDeltaTime, Time.unscaledTime);
                    Vector3 correctedPivot = GetPivot();
                    physicsCurveError = Mathf.Max(physicsCurveError, Vector3.Distance(correctedPivot, expectedPivot));
                    renderCurveError = Mathf.Max(renderCurveError, Vector3.Distance(cube.transform.TransformPoint(localTip), expectedPivot));
                    float actualFraction = (correctedPivot.x - pivot.x) / gap;
                    corrections.Append(FormattableString.Invariant($"{gap * 100f:F0} cm={actualFraction:P1}, "));
                    cube.Release();
                }

                Check(phase, physicsCurveError <= 0.0005f && renderCurveError <= 0.0005f,
                    $"{corrections}max same-sample error: physics={physicsCurveError * 1000f:F2} mm, render={renderCurveError * 1000f:F2} mm");

                phase = "Immediate grab reposition";
                BeginGrab(localTip, 1.0f);
                for (float t = 0; t < 0.25f; t += Time.fixedDeltaTime)
                    yield return null;

                Vector3 start = hand.position;
                float physicsError = 0f;
                float renderError = 0f;
                float spinChange = 0f;
                float velocityChange = 0f;
                body.angularVelocity = Vector3.up * spin15;
                foreach (Vector3 offset in new[] { Vector3.right, Vector3.forward, Vector3.left, Vector3.back })
                {
                    hand.position = start + (offset * 1.5f);
                    Vector3 spin = body.angularVelocity;
                    Vector3 velocity = body.linearVelocity;
                    cube.SampleGrabTarget(Time.unscaledDeltaTime, Time.unscaledTime);
                    physicsError = Mathf.Max(physicsError, Vector3.Distance(GetPivot(), hand.position));
                    renderError = Mathf.Max(renderError, Vector3.Distance(cube.transform.TransformPoint(localTip), hand.position));
                    cube.RenderPhysicsPose(0.5f);
                    renderError = Mathf.Max(renderError, Vector3.Distance(cube.transform.TransformPoint(localTip), hand.position));
                    spinChange = Mathf.Max(spinChange, (body.angularVelocity - spin).magnitude);
                    velocityChange = Mathf.Max(velocityChange, (body.linearVelocity - velocity).magnitude);
                    yield return null;
                }

                Vector3 beforeRelease = body.linearVelocity;
                cube.Release();
                float releaseChange = (body.linearVelocity - beforeRelease).magnitude;
                Check(phase, physicsError <= 0.005f && renderError <= 0.005f && spinChange <= 0.02f
                    && velocityChange <= 0.02f && releaseChange <= 0.02f,
                    $"max same-sample physics error={physicsError:F3} m, rendered error={renderError:F3} m, spin change={spinChange:F3} rad/s, speed change={velocityChange:F3} m/s, release change={releaseChange:F3} m/s");
            }

            if (Includes(Scenario.FastThrow))
            {
                phase = "Fast throw";
                BeginGrab(localTip, 1.0f);
                for (float t = 0; t < 0.25f; t += Time.fixedDeltaTime)
                    yield return null;

                const float speed = 8f;
                const float ramp = 0.16f;
                Vector3 start = hand.position - (Vector3.right * 0.8f);
                hand.position = start;
                for (float t = 0; t < 0.3f; t += Time.fixedDeltaTime)
                    yield return null;
                float maximumError = 0f;
                for (float t = Time.fixedDeltaTime; t <= ramp + 0.12f; t += Time.fixedDeltaTime)
                {
                    float distance = t < ramp ? speed * t * t / (2f * ramp) : speed * (t - (ramp * 0.5f));
                    hand.position = start + (Vector3.right * distance);
                    yield return null;
                    if (t >= ramp)
                        maximumError = Mathf.Max(maximumError, Vector3.Distance(GetPivot(), hand.position));
                }

                cube.ReleaseFromTrigger();
                yield return null;
                float releaseSpeed = body.linearVelocity.x;
                Check(phase, floorHits == 0 && wallHits == 0 && maximumError <= 0.08f
                    && releaseSpeed >= speed * 0.8f && releaseSpeed <= speed * 1.2f,
                    $"input speed={speed:F1} m/s, release speed={releaseSpeed:F2} m/s, max hand error={maximumError:F3} m, floor hits={floorHits}, wall hits={wallHits}");

                phase = "Trigger release frame";
                BeginGrab(localTip, 1.0f);
                for (float t = 0; t < 0.25f; t += Time.fixedDeltaTime)
                    yield return null;

                hand.gameObject.SetActive(false);
                throwController = hand.gameObject.AddComponent<VRController>();
                throwController.enabled = false;
                throwController._viewAnchorTransform = hand;
                hand.gameObject.SetActive(true);
                ThrowTriggerReleased = false;
                throwReleaseMeasured = false;
                var manager = Object.FindAnyObjectByType<FerrofluidEnvironmentObjects.FerrofluidEnvironmentManager>();
                if (!manager._grabOwnership.TryAcquire(throwController, cube))
                    throw new InvalidOperationException("The virtual release controller could not claim the menu cube.");

                try
                {
                    while (!throwReleaseMeasured)
                        yield return null;
                }
                finally
                {
                    if (manager != null)
                        manager._grabOwnership.ReleaseTarget(cube);
                    if (cube != null && cube.IsHeld)
                        cube.Release();
                    Object.Destroy(throwController);
                    throwController = null;
                }
            }

            for (int wall = 0; wall < 2; wall++)
            {
                if (!Includes(wall == 0 ? Scenario.FloorRoll : Scenario.WallRoll))
                    continue;
                phase = wall == 0 ? "Floor slide and roll" : "Wall slide and roll";
                Vector3 normal = wall == 0 ? Vector3.up : cube._enclosure.RearNormal;
                Vector3 slide = wall == 0 ? Vector3.right : Vector3.Cross(Vector3.up, normal).normalized;
                Vector3 rollAxis = Vector3.Cross(normal, slide);
                Quaternion rotation = Quaternion.FromToRotation(Vector3.up, normal);
                float extent = FerrofluidGrabPhysics.EvaluateSupportExtent(cube._grabShape, rotation, -normal);
                Vector3 start = wall == 0
                    ? floorCenter - slide * 1.9f
                    : new Vector3(cube._enclosure.RearPoint.x, floorY + 2.1f, cube._enclosure.RearPoint.z) - slide * 1.4f;
                Place(start + normal * (extent + 0.001f), rotation, -1f, slide * 6f, Vector3.zero);
                float maximumTip = 0;
                float maximumRollSpeed = 0;
                for (float t = 0; t < 0.55f; t += Time.fixedDeltaTime)
                {
                    if (wall != 0)
                        body.AddForce((Vector3.up - normal) * FerrofluidGrabPhysics.GravityMagnitude, ForceMode.Acceleration);
                    yield return null;
                    if ((wall == 0 && wallHits > 0) || (wall != 0 && floorHits > 0))
                        break;
                    Vector3 tippedFace = Vector3.ProjectOnPlane(body.rotation * Vector3.up, rollAxis);
                    maximumTip = Mathf.Max(maximumTip, Vector3.Angle(tippedFace, normal));
                    maximumRollSpeed = Mathf.Max(maximumRollSpeed, Mathf.Abs(Vector3.Dot(body.angularVelocity, rollAxis)));
                }

                int contacts = wall == 0 ? floorHits : wallHits;
                Check(phase, contacts > 0 && maximumTip > 45f && maximumRollSpeed > 1f,
                    $"slide=6 m/s, target contact samples={contacts}, max tip={maximumTip:F1} deg, max roll={maximumRollSpeed:F2} rad/s");
            }

            if (Includes(Scenario.GripRecovery))
            {
                using IEnumerator<float> recovery = RunGripRecoveryChecks();
                while (recovery.MoveNext())
                    yield return null;
            }

            if (Includes(Scenario.HeldSweepContact))
            {
                using IEnumerator<float> sweep = RunHeldSweepContact();
                while (sweep.MoveNext())
                    yield return null;
            }

            if (Includes(Scenario.SphereWall))
            {
                IEnumerator checks = RunSphereWallCases();
                while (checks.MoveNext())
                    yield return null;
            }

            if (Includes(Scenario.SecondaryMagnet))
            {
                phase = "Secondary virtual pointer magnet";
                Place(floorCenter, Quaternion.identity, 2.5f, Vector3.zero, Vector3.zero);
                var manager = Object.FindAnyObjectByType<FerrofluidEnvironmentObjects.FerrofluidEnvironmentManager>();
                magnetProbe = new SecondaryMagnetProbe(
                    manager._grabInput,
                    cube.GetComponent<FerrofluidPrimitiveEffect>(),
                    cube._enclosure.RearNormal);
                try
                {
                    for (float time = 0f; time < 0.45f; time += Time.fixedDeltaTime)
                    {
                        body.AddForce(Vector3.up * FerrofluidGrabPhysics.GravityMagnitude, ForceMode.Acceleration);
                        yield return null;
                    }

                    Check(phase, magnetProbe.Hits > 0 && magnetProbe.Strength > 0.75f && magnetProbe.Error < 0.05f,
                        $"ray hits={magnetProbe.Hits}, secondary field strength={magnetProbe.Strength:F3}, field-to-hit distance={magnetProbe.Error:F3} m");
                }
                finally
                {
                    magnetProbe.Restore();
                    magnetProbe = null;
                }
            }

            if (requested == Scenario.All)
            {
                using IEnumerator<float> rippleChecks = RunFluidRippleChecks();
                while (rippleChecks.MoveNext())
                    yield return null;
            }

            if (!Includes(Scenario.CornerGrip))
                yield break;
            phase = "Corner grip response";
            Config current = global::ChromaGLS.Plugin._instance._config;
            Config trial = new Config();
            FerrofluidTweakSettings.CopyPhysics(current, trial);
            float lowSpeed = 0f;
            float lowGrip = 0f;
            try
            {
                foreach (float setting in new[] { 0.001f, 0.035f })
                {
                    trial.FerrofluidCubeCornerFriction = setting;
                    cube.ConfigureContactPhysics(trial);
                    Quaternion lean = Quaternion.AngleAxis(12f, Vector3.forward) * Upright;
                    Place(floorCenter, lean, 0.001f, Vector3.zero, Vector3.up * spin15);
                    float peakSpeed = 0f;
                    float peakGrip = 0f;
                    for (float t = 0; t < 0.16f; t += Time.fixedDeltaTime)
                    {
                        yield return null;
                        peakSpeed = Mathf.Max(peakSpeed, Horizontal(body.linearVelocity).magnitude);
                        if (cube._cornerMaterialActive)
                            peakGrip = Mathf.Max(peakGrip, cube.BodyCollider.sharedMaterial.dynamicFriction);
                    }
                    if (setting == 0.001f)
                    {
                        lowSpeed = peakSpeed;
                        lowGrip = peakGrip;
                    }
                    else
                    {
                        Check(phase, floorHits > 0 && peakGrip > lowGrip * 1.5f && peakSpeed > lowSpeed + 0.01f,
                            $"low/high material grip={lowGrip:F4}/{peakGrip:F4}, peak horizontal speed={lowSpeed:F4}/{peakSpeed:F4} m/s");
                    }
                    if (Output == null)
                    {
                        for (float t = 0; t < 0.8f; t += Time.fixedDeltaTime)
                            yield return null;
                    }
                }
            }
            finally
            {
                cube.ConfigureContactPhysics(current);
            }
        }

        private IEnumerator<float> RunFluidRippleChecks()
        {
            var manager = Object.FindAnyObjectByType<FerrofluidEnvironmentObjects.FerrofluidEnvironmentManager>();
            bool cubeCollider = cube.BodyCollider.enabled;
            cube.BodyCollider.enabled = false;
            try
            {
                foreach (bool isSphere in new[] { false, true })
                {
                    phase = isSphere ? "Fluid sphere ripples and spin wake" : "Fluid cube ripples and spin wake";
                    bool wasEnabled = isSphere ? FerrofluidEnvironmentObjects._fluidSphereEnabled : FerrofluidEnvironmentObjects._fluidCubeEnabled;
                    if (isSphere)
                        FerrofluidEnvironmentObjects.SetFluidSphereEnabled(true);
                    else
                        FerrofluidEnvironmentObjects.SetFluidCubeEnabled(true);

                    FerrofluidPrimitiveEffect effect = isSphere ? manager._fluidSphere : manager._fluidCube;
                    FerrofluidGrabbable grabbable = effect.Grabbable;
                    Rigidbody liquid = grabbable.PhysicsBody;
                    bool colliderEnabled = grabbable.BodyCollider.enabled;
                    Vector3 originalPosition = liquid.position;
                    Quaternion originalRotation = liquid.rotation;
                    Vector3 originalVelocity = liquid.linearVelocity;
                    Vector3 originalSpin = liquid.angularVelocity;
                    grabbable.BodyCollider.enabled = true;
                    try
                    {
                        Material material = effect._simulation.SurfaceMaterial;
                        var enclosure = grabbable._enclosure;
                        Vector3 outward = enclosure.RearNormal;
                        FerrofluidGrabShape shape = grabbable.GrabShape;
                        float floorExtent = FerrofluidGrabPhysics.EvaluateSupportExtent(shape, Quaternion.identity, Vector3.down);
                        ResetBody(floorCenter + Vector3.up * (floorExtent + 0.012f), Vector3.zero);
                        float softFloorWave = 0f;
                        float softFloorWidth = 0f;
                        for (float t = 0f; t < 0.24f; t += Time.fixedDeltaTime)
                        {
                            yield return t;
                            (float amplitude, float width) = ImpactProfile(Vector3.down);
                            if (amplitude <= softFloorWave)
                                continue;

                            softFloorWave = amplitude;
                            softFloorWidth = width;
                        }

                        ResetBody(floorCenter + Vector3.up * (floorExtent + 0.20f), Vector3.down * 1.4f);
                        float floorWave = 0f;
                        float floorWidth = 0f;
                        for (float t = 0f; t < 0.32f; t += Time.fixedDeltaTime)
                        {
                            yield return t;
                            (float amplitude, float width) = ImpactProfile(Vector3.down);
                            if (amplitude <= floorWave)
                                continue;

                            floorWave = amplitude;
                            floorWidth = width;
                        }

                        float wallExtent = FerrofluidGrabPhysics.EvaluateSupportExtent(shape, Quaternion.identity, outward);
                        Vector3 besideWall = floorCenter + (outward * (enclosure.Radius - wallExtent - 0.07f)) + (Vector3.up * 1.5f);
                        ResetBody(besideWall, outward * 1.8f);
                        float wallWave = 0f;
                        for (float t = 0f; t < 0.28f; t += Time.fixedDeltaTime)
                        {
                            yield return t;
                            wallWave = Mathf.Max(wallWave, ImpactProfile(outward).Amplitude);
                        }

                        ResetBody(floorCenter + Vector3.up * 3.2f, Vector3.zero);
                        const float spin = 20f * 2f * Mathf.PI;
                        liquid.angularVelocity = Vector3.up * spin;
                        Vector2 previousCrest = CrestSample();
                        float wake = 0f;
                        int airRipples = 0;
                        for (float t = 0f; t < 0.42f; t += Time.fixedDeltaTime)
                        {
                            yield return t;
                            wake = Mathf.Max(wake, material.GetVector("_FluidSpinWake").w);
                            if (TakeNewCrest(ref previousCrest, out _))
                                airRipples++;
                        }

                        Quaternion groundPose = isSphere ? Quaternion.identity : Upright;
                        float extent = FerrofluidGrabPhysics.EvaluateSupportExtent(shape, groundPose, Vector3.down);
                        ResetBody(floorCenter + Vector3.up * extent, Vector3.zero);
                        liquid.rotation = groundPose;
                        liquid.angularVelocity = Vector3.up * spin;
                        previousCrest = CrestSample();
                        int spinRipples = 0;
                        float turns = 0f;
                        float lastRippleTurns = 0f;
                        float minimumTurns = float.PositiveInfinity;
                        float maximumTurns = 0f;
                        float peakSpinRipple = 0f;
                        float minimumSpinRippleWidth = float.PositiveInfinity;
                        for (float t = 0f; t < 0.90f; t += Time.fixedDeltaTime)
                        {
                            yield return t;
                            turns += liquid.angularVelocity.magnitude * (Time.fixedDeltaTime / (2f * Mathf.PI));
                            if (!TakeNewCrest(ref previousCrest, out Vector4 ripple)
                                || Vector3.Dot(effect.transform.TransformDirection(ripple), Vector3.down) < 0.85f)
                                continue;

                            spinRipples++;
                            float period = turns - lastRippleTurns;
                            minimumTurns = Mathf.Min(minimumTurns, period);
                            maximumTurns = Mathf.Max(maximumTurns, period);
                            lastRippleTurns = turns;
                            peakSpinRipple = Mathf.Max(peakSpinRipple, ripple.w);
                            minimumSpinRippleWidth = Mathf.Min(minimumSpinRippleWidth, 0.096f / material.GetVector("_FluidRippleWidths").x);
                        }

                        Check(phase, softFloorWave > 0.00025f && softFloorWave < floorWave * 0.35f
                            && softFloorWidth > floorWidth * 1.15f && floorWave > 0.009f && wallWave > 0.004f && wake > 0.001f
                            && airRipples == 0 && spinRipples >= 3 && minimumTurns >= 3f && maximumTurns <= 5f
                            && peakSpinRipple is > 0.0005f and < 0.002f && minimumSpinRippleWidth is > 0.26f and < 0.34f
                            && material.IsKeywordEnabled("FERROFLUID_DENSITY_ONLY") && effect._simulation._heightMap == null,
                            $"soft/hard floor waves={softFloorWave * 1000f:F2}/{floorWave * 1000f:F2} mm, widths={softFloorWidth * 100f:F1}/{floorWidth * 100f:F1} cm, wall wave={wallWave * 1000f:F2} mm, spin wake={wake * 1000f:F2} mm, spin waves={spinRipples} ground/{airRipples} air, {minimumTurns:F2}–{maximumTurns:F2} turns per wave, peak={peakSpinRipple * 1000f:F2} mm and width={minimumSpinRippleWidth * 100f:F1} cm");

                        void ResetBody(Vector3 position, Vector3 velocity)
                        {
                            liquid.position = position;
                            liquid.rotation = Quaternion.identity;
                            liquid.linearVelocity = velocity;
                            liquid.angularVelocity = Vector3.zero;
                            liquid.WakeUp();
                        }

                        (float Amplitude, float Width) ImpactProfile(Vector3 direction)
                        {
                            Vector4 recent = material.GetVector("_FluidRippleA");
                            Vector4 older = material.GetVector("_FluidRippleB");
                            float recentAmplitude = recent.w * Mathf.Max(0f, Vector3.Dot(effect.transform.TransformDirection(recent), direction));
                            float olderAmplitude = older.w * Mathf.Max(0f, Vector3.Dot(effect.transform.TransformDirection(older), direction));
                            Vector4 inverseWidthScales = material.GetVector("_FluidRippleWidths");
                            float amplitude = Mathf.Max(recentAmplitude, olderAmplitude);
                            float inverseWidth = recentAmplitude >= olderAmplitude ? inverseWidthScales.x : inverseWidthScales.y;
                            return (amplitude, amplitude > 0f ? 0.096f / inverseWidth : 0f);
                        }

                        Vector2 CrestSample()
                            => new Vector2(material.GetVector("_FluidRippleFronts").x, material.GetVector("_FluidRippleA").w);

                        bool TakeNewCrest(ref Vector2 previous, out Vector4 ripple)
                        {
                            ripple = material.GetVector("_FluidRippleA");
                            float front = material.GetVector("_FluidRippleFronts").x;
                            bool emitted = ripple.w > 0f && (previous.y <= 0f || front < previous.x);
                            previous = new Vector2(front, ripple.w);
                            return emitted;
                        }
                    }
                    finally
                    {
                        grabbable.BodyCollider.enabled = colliderEnabled;
                        liquid.position = originalPosition;
                        liquid.rotation = originalRotation;
                        liquid.linearVelocity = originalVelocity;
                        liquid.angularVelocity = originalSpin;
                        if (isSphere)
                            FerrofluidEnvironmentObjects.SetFluidSphereEnabled(wasEnabled);
                        else
                            FerrofluidEnvironmentObjects.SetFluidCubeEnabled(wasEnabled);
                    }
                }
            }
            finally
            {
                cube.BodyCollider.enabled = cubeCollider;
            }
        }

        private IEnumerator<float> RunGripRecoveryChecks()
        {
            Transform secondHand = new GameObject("Live test second grip").transform;
            secondHand.SetParent(transform);
            try
            {
                Vector3 oppositeTip = new Vector3(-localTip.x, localTip.y, localTip.z);
                foreach (bool promote in new[] { false, true })
                {
                    phase = promote ? "Promoted grip recovery" : "Primary grip recovery";
                    BeginGrab(localTip, 1.2f);
                    for (float time = 0f; time < 0.12f; time += Time.fixedDeltaTime)
                        yield return time;

                    secondHand.position = cube.transform.TransformPoint(oppositeTip);
                    cube.Acquire(secondHand, secondHand.position);
                    Vector3 primaryTarget = cube._grabOffset;
                    Vector3 secondaryTarget = secondHand.InverseTransformPoint(cube.transform.TransformPoint(oppositeTip));
                    secondHand.position += (secondHand.position - hand.position).normalized * 0.45f;
                    for (float time = 0f; time < 0.25f; time += Time.fixedDeltaTime)
                        yield return time;

                    Vector3 original = promote ? secondaryTarget : primaryTarget;
                    Vector3 velocity = body.linearVelocity;
                    Vector3 spin = body.angularVelocity;
                    cube.ReleaseGrip(promote ? hand : secondHand);
                    float imposedKick = (body.linearVelocity - velocity).magnitude + (body.angularVelocity - spin).magnitude;
                    float initial = Vector3.Distance(cube._grabOffset, original);
                    for (float time = 0f; time < 0.05f; time += Time.fixedDeltaTime)
                        yield return time;
                    float early = Vector3.Distance(cube._grabOffset, original);
                    for (float time = 0f; time < 0.24f; time += Time.fixedDeltaTime)
                        yield return time;

                    float settled = Vector3.Distance(cube._grabOffset, original);
                    Vector3 grabbed = cube.transform.TransformPoint(promote ? oppositeTip : localTip);
                    Vector3 cursor = (promote ? secondHand : hand).TransformPoint(original);
                    float gripError = Vector3.Distance(grabbed, cursor);
                    Check(phase, initial > 0.12f && early >= initial * 0.65f && settled < 0.007f
                        && gripError < 0.08f && imposedKick < 0.001f,
                        $"local offset initially={initial:F3} m, early={early:F3} m, settled={settled:F3} m, actual grip error={gripError:F3} m, release impulse={imposedKick:F3}");
                    cube.Release();
                }

                phase = "Fast spinning acquisition recovery";
                Place(floorCenter, Quaternion.identity, 1.5f, Vector3.zero, Vector3.zero);
                yield return 0f;
                cube.RenderPhysicsPose(1f);
                hand.position = cube.transform.TransformPoint(localTip);
                body.rotation = Quaternion.AngleAxis(80f, Vector3.up);
                Vector3 angularVelocity = Vector3.up * (15f * 2f * Mathf.PI);
                body.angularVelocity = angularVelocity;
                cube.Acquire(hand, hand.position);
                float offset = cube._grabOffset.magnitude;
                float spinChange = (body.angularVelocity - angularVelocity).magnitude;
                for (float time = 0f; time < 0.30f; time += Time.fixedDeltaTime)
                    yield return time;

                Check(phase, offset > 0.1f && cube._grabOffset.magnitude < 0.007f && spinChange < 0.01f,
                    $"initial offset={offset:F3} m, settled offset={cube._grabOffset.magnitude:F3} m, acquisition spin change={spinChange:F3} rad/s");
                cube.Release();
            }
            finally
            {
                if (cube != null && cube.IsHeld)
                    cube.Release();
                Object.Destroy(secondHand.gameObject);
            }
        }

        private IEnumerator<float> RunHeldSweepContact()
        {
            FerrofluidGrabbable sphere = FindMenuSphere();
            Rigidbody struck = sphere.PhysicsBody;
            Vector3 originalPosition = struck.position;
            Quaternion originalRotation = struck.rotation;
            Vector3 originalVelocity = struck.linearVelocity;
            Vector3 originalSpin = struck.angularVelocity;
            bool originalColliderEnabled = sphere.BodyCollider.enabled;
            try
            {
                Vector3 top = new Vector3(0f, localTip.y, 0f);
                foreach (bool grounded in new[] { false, true })
                {
                    phase = grounded ? "Held sweep into a grounded sphere" : "Held sweep contact and spike inertia";
                    Place(floorCenter + (Vector3.left * 1.05f), Quaternion.identity, grounded ? 0.002f : 1.1f, Vector3.zero, Vector3.zero);
                    yield return 0f;
                    cube.RenderPhysicsPose(1f);
                    hand.position = cube.transform.TransformPoint(top);
                    cube.AcquirePivot(hand, top);
                    Vector3 start = body.position;
                    float radius = sphere.GrabShape.Radius;
                    float separation = grounded ? cube.GrabShape.HalfExtents.x + radius + 0.05f : 1.0f;
                    Vector3 targetStart = start + (Vector3.right * separation);
                    if (grounded)
                        targetStart.y = floorY + radius;

                    struck.position = targetStart;
                    struck.rotation = Quaternion.identity;
                    struck.linearVelocity = Vector3.zero;
                    struck.angularVelocity = Vector3.zero;
                    struck.WakeUp();
                    sphere.BodyCollider.enabled = true;
                    cube.TryTakeSurfaceImpulse(out _, out _);
                    // Use both a complete crossing and a partial correction against a resting body.
                    hand.position += Vector3.right * (grounded ? 0.43f : 2.1f);
                    float sampleInterval = Time.fixedDeltaTime;
                    cube.SampleGrabTarget(sampleInterval, cube._grabSampleTime + sampleInterval);
                    float travel = body.position.x - start.x;
                    float expectedSpeed = travel / sampleInterval;
                    yield return 0f;
                    float spikeSpeed = cube.SurfaceBodyVelocity.x;
                    cube.TryTakeSurfaceImpulse(out Vector3 fluidKick, out _);
                    float targetSpeed = struck.linearVelocity.x;
                    Check(phase, travel > (grounded ? 0.14f : 2.0f) && targetSpeed >= expectedSpeed * 0.80f
                        && targetSpeed <= expectedSpeed * 1.15f && spikeSpeed > 0.5f && fluidKick.x < -0.25f,
                        $"source travel={travel:F3} m, sweep speed={expectedSpeed:F2} m/s, sphere speed={targetSpeed:F2} m/s, fluid motion={spikeSpeed:F2} m/s, fluid kick={fluidKick.x:F2} m/s");
                    cube.Release();
                }
            }
            finally
            {
                if (cube.IsHeld)
                    cube.Release();
                sphere.BodyCollider.enabled = originalColliderEnabled;
                struck.position = originalPosition;
                struck.rotation = originalRotation;
                struck.linearVelocity = originalVelocity;
                struck.angularVelocity = originalSpin;
            }
        }

        private FerrofluidGrabbable FindMenuSphere()
        {
            foreach (FerrofluidGrabbable candidate in Object.FindObjectsByType<FerrofluidGrabbable>(FindObjectsSortMode.None))
            {
                if (candidate._world == cube._world && candidate.name == "ChromaGLS Ferrofluid Sphere")
                    return candidate;
            }

            throw new InvalidOperationException("Enable the menu ferrofluid sphere for the live sphere scenarios.");
        }

        private sealed class SecondaryMagnetProbe
        {
            private readonly FerrofluidMagnetController input;
            private readonly FerrofluidPrimitiveEffect effect;
            private readonly VRController controller;
            private readonly Transform pointer;
            private readonly Quaternion aimRotation;
            private Pose savedPose;
            private bool posed;

            internal SecondaryMagnetProbe(FerrofluidMagnetController input, FerrofluidPrimitiveEffect effect, Vector3 aim)
            {
                this.input = input;
                this.effect = effect;
                VRController selected = FerrofluidMagnetController.GetSelectedController(input._vrPointer);
                controller = selected == input.LeftController ? input.RightController : input.LeftController;
                pointer = FerrofluidMagnetController.GetAttachTransform(controller);
                aimRotation = Quaternion.LookRotation(aim, Vector3.up);
            }

            internal int Hits;
            internal float Strength;
            internal float Error;

            internal void Aim()
            {
                savedPose = new Pose(pointer.position, pointer.rotation);
                posed = true;
                Vector3 position = effect.transform.position + (aimRotation * new Vector3(0.09f, 0f, -1.25f));
                pointer.SetPositionAndRotation(position, aimRotation);
            }

            internal void Sample()
            {
                try
                {
                    if (!posed || !input.TryGetPointerState(controller, out _, out var hit) || hit.gameObject != effect.gameObject)
                        return;

                    Hits++;
                    Material material = effect._simulation._surfaceMaterial;
                    Strength = material.GetFloat("_SecondaryMagneticFieldStrength");
                    Vector3 field = material.GetVector("_SecondaryMagneticFieldPosition");
                    Error = Vector3.Distance(field, hit.worldPosition);
                }
                finally
                {
                    Restore();
                }
            }

            internal void Restore()
            {
                if (!posed)
                    return;

                pointer.SetPositionAndRotation(savedPose.position, savedPose.rotation);
                posed = false;
            }
        }

        private IEnumerator RunSphereWallCases()
        {
            wallSphere = FindMenuSphere();

            Rigidbody sphereBody = wallSphere.PhysicsBody;
            Vector3 savedPosition = sphereBody.position;
            Quaternion savedRotation = sphereBody.rotation;
            Vector3 savedVelocity = sphereBody.linearVelocity;
            Vector3 savedSpin = sphereBody.angularVelocity;
            bool colliderEnabled = wallSphere.BodyCollider.enabled;
            wallSphere.BodyCollider.enabled = true;
            cube.BodyCollider.enabled = false;
            try
            {
                float radius = wallSphere._grabShape.Radius;
                var enclosure = wallSphere._enclosure;
                foreach ((string label, float radialSpeed, float sideSpeed, float extraRoll, float yaw, float wallLoad, float angle) in new[]
                {
                    ("Sphere slow wall roll", 0.22f, 0f, 0f, 0f, 0f, 11f),
                    ("Sphere slow oblique wall roll", 0.09f, 0.45f, 0f, 0f, 0f, 11f),
                    ("Sphere spinning wall bump", 0.22f, 0f, 40f, 80f, 0f, 11f),
                    ("Sphere spinning oblique wall bump", 0.09f, 0.45f, 0f, -120f, 0.7f, 89f),
                })
                {
                    phase = label;
                    Vector3 outward = Quaternion.AngleAxis(angle, Vector3.up) * enclosure.RearNormal;
                    Vector3 tangent = Vector3.Cross(Vector3.up, outward);
                    Vector3 position = floorCenter + (outward * (enclosure.Radius - radius - 0.004f));
                    position.y = enclosure.FloorY + radius;
                    Vector3 velocity = (outward * radialSpeed) + (tangent * sideSpeed);
                    Vector3 spin = (Vector3.Cross(Vector3.up, velocity) / radius)
                        + (tangent * extraRoll) + (Vector3.up * yaw);
                    sphereBody.position = position;
                    sphereBody.rotation = Quaternion.identity;
                    sphereBody.linearVelocity = velocity;
                    sphereBody.angularVelocity = spin;
                    sphereBody.WakeUp();
                    sphereWallRun = new SphereWallRun(enclosure, radius, position, velocity);
                    for (float time = 0f; time < 0.6f; time += Time.fixedDeltaTime)
                    {
                        if (wallLoad > 0f)
                            sphereBody.AddForce(outward * wallLoad, ForceMode.Acceleration);
                        yield return null;
                    }

                    SphereWallRun result = sphereWallRun;
                    sphereWallRun = null;
                    Check(phase, result.FloorContacts > 0 && result.WallContacts > 0
                        && result.Penetration <= 0.003f && result.PositionCorrection <= 0.008f
                        && result.InitialRebound <= 0.13f && result.InitialSideKick <= 0.085f,
                        $"floor/wall contacts={result.FloorContacts}/{result.WallContacts}, penetration={result.Penetration * 1000f:F2} mm, position correction={result.PositionCorrection * 1000f:F2} mm, initial rebound={result.InitialRebound:F3} m/s, sideways kick={result.InitialSideKick:F3} m/s, peak speed={result.PeakSpeed:F2} m/s");
                }
            }
            finally
            {
                sphereWallRun = null;
                wallSphere.BodyCollider.enabled = colliderEnabled;
                cube.BodyCollider.enabled = true;
                sphereBody.position = savedPosition;
                sphereBody.rotation = savedRotation;
                sphereBody.linearVelocity = savedVelocity;
                sphereBody.angularVelocity = savedSpin;
                wallSphere = null;
            }
        }

        private sealed class SphereWallRun
        {
            private readonly FerrofluidGrabEnclosure enclosure;
            private readonly float radius;
            private Vector3 previousPosition;
            private Vector3 previousVelocity;
            private float elapsed;
            private float firstWallTime = float.PositiveInfinity;

            internal SphereWallRun(FerrofluidGrabEnclosure enclosure, float radius, Vector3 position, Vector3 velocity)
            {
                this.enclosure = enclosure;
                this.radius = radius;
                previousPosition = position;
                previousVelocity = velocity;
            }

            internal int WallContacts;
            internal int FloorContacts;
            internal float Penetration;
            internal float PositionCorrection;
            internal float PeakSpeed;
            internal float InitialRebound;
            internal float InitialSideKick;

            internal void Sample(string label, Rigidbody sphere, float dt, StringBuilder trace)
            {
                Vector3 position = sphere.position;
                Vector3 velocity = sphere.linearVelocity;
                FerrofluidGrabPhysics.EvaluateSphereEnclosureWallContact(enclosure, position, radius, out _, out Vector3 inward, out float gap);
                Vector3 correction = position - previousPosition - ((previousVelocity + velocity) * (0.5f * dt));
                Penetration = Mathf.Max(Penetration, -gap);
                PositionCorrection = Mathf.Max(PositionCorrection, correction.magnitude);
                PeakSpeed = Mathf.Max(PeakSpeed, velocity.magnitude);
                elapsed += dt;
                if (WallContacts > 0)
                {
                    firstWallTime = Mathf.Min(firstWallTime, elapsed);
                    if (elapsed - firstWallTime <= 0.05f)
                    {
                        Vector3 tangent = Vector3.Cross(Vector3.up, inward);
                        InitialRebound = Mathf.Max(InitialRebound, Vector3.Dot(velocity, inward));
                        InitialSideKick = Mathf.Max(InitialSideKick, Mathf.Abs(Vector3.Dot(velocity - previousVelocity, tangent)));
                    }
                }

                if (trace != null)
                {
                    Vector3 spin = sphere.angularVelocity;
                    trace.AppendLine(FormattableString.Invariant(
                        $"{label},{elapsed:R},{dt:R},{position.x:R},{position.y:R},{position.z:R},{velocity.x:R},{velocity.y:R},{velocity.z:R},{spin.x:R},{spin.y:R},{spin.z:R},{gap:R}"));
                }

                previousPosition = position;
                previousVelocity = velocity;
            }
        }

        private bool Includes(Scenario scenario) => requested == Scenario.All || requested == scenario;

        internal void RecordAxis(FerrofluidGrabbable grabbable, float dt)
        {
            if (sphereWallRun != null && grabbable == wallSphere)
                sphereWallRun.Sample(phase, grabbable.PhysicsBody, dt, Output != null ? sphereWallTrace : null);

            if (grabbable != cube || sweepMotion == null)
                return;
            Vector3 spin = body.angularVelocity;
            sweepMotion.Sample(spin, dt);
            sweepTime += dt;
            if (Output != null)
                axisTrace.AppendLine(FormattableString.Invariant($"{phase},{sweepTime:R},{dt:R},{spin.x:R},{spin.y:R},{spin.z:R}"));
        }

        private Vector3 GetPivot()
            => body.position + (body.rotation * Vector3.Scale(localTip, body.transform.lossyScale));

        private void BeginGrab(Vector3 localAnchor, float clearance = 0.25f)
        {
            Quaternion hanging = Quaternion.FromToRotation(localAnchor.normalized, Vector3.up);
            Place(floorCenter, hanging, clearance, Vector3.zero, Vector3.zero);
            hand.position = body.position + (body.rotation * Vector3.Scale(localAnchor, body.transform.lossyScale));
            cube.AcquirePivot(hand, localAnchor);
        }

        private IEnumerator SpinUp(float target)
        {
            spinRequested = true;
            for (float t = 0; t < 7f && body.angularVelocity.y < target; t += Time.fixedDeltaTime)
                yield return null;
            spinRequested = false;
            cube.SetControllerInput(Vector2.zero, Vector2.zero, Quaternion.identity, Vector3.right);
        }

        internal void ApplySpinInput(FerrofluidPhysicsWorld world)
        {
            if (spinRequested && cube._world == world)
                cube.SetControllerInput(Vector2.zero, Vector2.left, Quaternion.identity, Vector3.right);
        }

        private void Place(Vector3 position, Quaternion rotation, float gap, Vector3 velocity, Vector3 angular)
        {
            floorHits = wallHits = 0;
            cube.SetControllerInput(Vector2.zero, Vector2.zero, Quaternion.identity, Vector3.right);
            if (gap >= 0f)
                position.y = floorY + gap + FerrofluidGrabPhysics.EvaluateSupportExtent(cube._grabShape, rotation, Vector3.down);
            body.position = position;
            body.rotation = rotation;
            body.linearVelocity = velocity;
            body.angularVelocity = angular;
            body.WakeUp();
            Record("seed", 0, Vector3.zero, Vector3.zero, 0);
        }

        private void IsolateContacts()
        {
            // The real floor and wall remain active. Menu objects and the FPFC head must not
            // supply the impulse attributed to the floor, wall, or virtual hand in these cases.
            foreach (GameObject root in body.gameObject.scene.GetRootGameObjects())
            {
                foreach (Collider collider in root.GetComponentsInChildren<Collider>())
                {
                    int id = collider.GetInstanceID();
                    if (!collider.enabled || id == floorId || id == wallId || collider.attachedRigidbody == body)
                        continue;
                    suspendedColliders.Add(collider);
                    collider.enabled = false;
                }
            }
        }

        private static Vector3 Horizontal(Vector3 vector) => Vector3.ProjectOnPlane(vector, Vector3.up);
        private float AxisError() => Vector3.Angle(body.rotation * Diagonal, body.angularVelocity);
        private Vector3 TipPosition() => body.position - (body.rotation * Vector3.Scale(localTip, body.transform.lossyScale));

        internal void RecordContact(FerrofluidGrabbable grabbable, Collision collision)
        {
            int id = collision.collider.GetInstanceID();
            if (sphereWallRun != null && grabbable == wallSphere)
            {
                if (id == floorId)
                    sphereWallRun.FloorContacts += collision.contactCount;
                else if (id == wallId)
                    sphereWallRun.WallContacts += collision.contactCount;

                return;
            }

            if (grabbable != cube || phase == null)
                return;
            for (int i = 0; i < collision.contactCount; i++)
            {
                ContactPoint contact = collision.GetContact(i);
                if (contact.separation > 0.002f)
                    continue;
                if (id == floorId && contact.normal.y > 0.9f)
                    floorHits++;
                else if (id == wallId)
                    wallHits++;
                Record("contact", id, contact.point, contact.normal, contact.separation);
            }
        }

        private void Record(string kind, int id, Vector3 point, Vector3 normal, float separation)
        {
            if (Output == null)
                return;
            Vector3 p = body.position;
            Vector3 v = body.linearVelocity;
            Vector3 w = body.angularVelocity;
            Quaternion q = body.rotation;
            trace.AppendLine(FormattableString.Invariant(
                $"{phase},{Time.fixedTime:R},{kind},{p.x:R},{p.y:R},{p.z:R},{v.x:R},{v.y:R},{v.z:R},{w.x:R},{w.y:R},{w.z:R},{q.x:R},{q.y:R},{q.z:R},{q.w:R},{id},{point.x:R},{point.y:R},{point.z:R},{normal.x:R},{normal.y:R},{normal.z:R},{separation:R}"));
        }

        private void Check(string name, bool pass, string measurements)
        {
            failed |= !pass;
            if (Output == null)
            {
                Debug.Log($"[ChromaGLS Live Tests] {name} {(pass ? "PASS" : "FAIL")} {measurements}");
                return;
            }
            results.Append(name).Append('\t').Append(pass ? "PASS" : "FAIL").Append('\t').AppendLine(measurements);
        }

        private void WriteIdentity()
        {
            var assembly = typeof(FerrofluidGrabbable).Assembly;
            using SHA256 sha = SHA256.Create();
            using var stream = File.OpenRead(assembly.Location);
            string hash = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", string.Empty);
            File.WriteAllLines(Path.Combine(Output, "runtime.txt"), new[]
            {
                $"Beat Saber {Application.version}, Unity {Application.unityVersion}, Development Player {Debug.isDebugBuild}",
                $"ChromaGLS {assembly.Location}, SHA256 {hash}, MVID {assembly.ManifestModule.ModuleVersionId}",
                $"Physics scene {body.gameObject.scene.name}, cube {cube.name}, floor ID {floorId}, wall ID {wallId}",
                $"Fixed dt {Time.fixedDeltaTime.ToString("R", Invariant)}, inertia {body.inertiaTensor}",
            });
        }

        private void OnDestroy()
        {
            if (Active == this)
                RestoreScenario();
        }

        private void RestoreScenario()
        {
            Active = null;
            (cases as IDisposable)?.Dispose();
            cases = null;
            requested = null;
            spinRequested = false;
            sweepMotion = null;
            foreach (Collider collider in suspendedColliders)
            {
                if (collider != null)
                    collider.enabled = true;
            }
            suspendedColliders.Clear();
            if (cube != null && hand != null && cube._attachTransform == hand)
                cube.Release();
            if (hand != null)
                Object.Destroy(hand.gameObject);
            phase = null;
        }

        private void Finish(Exception exception)
        {
            if (exception != null)
                Check("Harness", false, exception.ToString().Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' '));
            RestoreScenario();
            if (Output == null)
            {
                failed = false;
                return;
            }
            File.WriteAllText(Path.Combine(Output, "physics.csv"), trace.ToString());
            File.WriteAllText(Path.Combine(Output, "sphere-wall.csv"), sphereWallTrace.ToString());
            File.WriteAllText(Path.Combine(Output, "sweep-axis.csv"), axisTrace.ToString());
            File.WriteAllText(Path.Combine(Output, "result.tsv"), results.ToString());
            enabled = false;
            Application.Quit(failed ? 1 : 0);
        }
    }
}
