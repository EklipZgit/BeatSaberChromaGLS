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
        All, CenteredDrop, OffCornerDrop, Tilted3, Tilted9, HeldSlow, HeldFast, FloorRoll, WallRoll, CornerGrip,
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
        private Scenario? requested;
        private float startAfter;
        private AxisMotion sweepMotion;
        private float sweepTime;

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

        private bool Includes(Scenario scenario) => requested == Scenario.All || requested == scenario;

        internal void RecordAxis(FerrofluidGrabbable grabbable, float dt)
        {
            if (grabbable != cube || sweepMotion == null)
                return;
            Vector3 spin = body.angularVelocity;
            sweepMotion.Sample(spin, dt);
            sweepTime += dt;
            if (Output != null)
                axisTrace.AppendLine(FormattableString.Invariant($"{phase},{sweepTime:R},{dt:R},{spin.x:R},{spin.y:R},{spin.z:R}"));
        }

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
            if (grabbable != cube || phase == null)
                return;
            int id = collision.collider.GetInstanceID();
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
            File.WriteAllText(Path.Combine(Output, "sweep-axis.csv"), axisTrace.ToString());
            File.WriteAllText(Path.Combine(Output, "result.tsv"), results.ToString());
            enabled = false;
            Application.Quit(failed ? 1 : 0);
        }
    }
}
