using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ChromaGLS.FerrofluidBundle
{
    internal static class FerrofluidCubeLandingValidation
    {
        private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
        private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
        private const float FixedDelta = 0.02f;
        private const float LandingWindow = 0.12f;
        private const float MaximumSideSpeedFraction = 0.25f;
        private const float ReproRestitution = 0.574062f;
        private const float ReproFloorFriction = 0.168f;

        private static readonly LandingReplay[] Replays =
        {
            // Capture step 460 starts just after release, 260 ms before the recorded impact.
            new(
                "first recorded landing",
                new Vector3(-0.872907f, 0.364134f, 0.992173f),
                new Quaternion(0.086622f, -0.479045f, -0.243448f, 0.838895f),
                new Vector3(1.215172f, 1.468779f, 1.227257f),
                new Vector3(2.883750f, -0.197216f, -2.855785f)),
            // Capture step 2321 starts 40 ms before the leading corner takes the impact.
            new(
                "recorded rolling approach",
                new Vector3(-0.341727f, 0.313893f, 0.954156f),
                new Quaternion(-0.391909f, -0.396143f, 0.478004f, 0.678963f),
                new Vector3(-0.400573f, -0.751716f, -1.209676f),
                new Vector3(-3.378956f, -0.013004f, 2.194355f)),
        };

        public static void Run() => FerrofluidValidationRunner.Run(typeof(FerrofluidCubeLandingValidation));

        private static IEnumerator RunRuntime()
        {
            List<string> failures = new();
            foreach (LandingReplay replay in Replays)
            {
                foreach (float heading in new[] { 0f, 90f })
                {
                    LandingResult result = ReplayLanding(replay, heading);
                    string measurements =
                        $"{replay.Name} heading={heading:F0} landing={result.LandingTime:F3}s entryV={result.EntryVelocity:F4} " +
                        $"peakSideV={result.PeakSideSpeed:F4}m/s at {result.PeakSideTime:F3}s " +
                        $"outgoingV={result.PeakSideVelocity:F4} restV={result.RestSpeed:F4}m/s restTilt={result.RestTilt:F3}deg";
                    Debug.Log($"[FerrofluidCubeLandingValidation] {measurements}");
                    if (result.LandingTime < 0f || !result.SettledOnFace)
                    {
                        failures.Add($"Replay must land and settle on a floor face. {measurements}");
                    }
                    else if (result.PeakSideSpeed > result.MaximumSideSpeed)
                        failures.Add($"Floor landing kicked the cube sideways. Limit={result.MaximumSideSpeed:F4}m/s. {measurements}");

                    yield return null;
                }
            }

            if (failures.Count > 0)
                throw new InvalidOperationException(string.Join("\n", failures));

            Debug.Log("[FerrofluidCubeLandingValidation] PASS: rolling cube lands and settles without a sideways kick.");
        }

        private static LandingResult ReplayLanding(LandingReplay replay, float heading)
        {
            object config = FerrofluidValidationRuntime.CreateConfig();
            Type configType = config.GetType();
            configType.GetProperty("FerrofluidCubeRestitution")!.SetValue(config, ReproRestitution);
            configType.GetProperty("FerrofluidCubeFloorFriction")!.SetValue(config, ReproFloorFriction);
            configType.GetProperty("FerrofluidCubeFloorStaticFriction")!.SetValue(config, ReproFloorFriction);
            Assembly plugin = configType.Assembly;
            Type environmentType = plugin.GetType("ChromaGLS.Settings.FerrofluidEnvironmentObjects", true)!;
            Type worldType = plugin.GetType("ChromaGLS.Settings.FerrofluidPhysicsWorld", true)!;
            Type bodyType = plugin.GetType("ChromaGLS.Settings.FerrofluidGrabbable", true)!;
            Type enclosureType = plugin.GetType("ChromaGLS.Settings.FerrofluidGrabEnclosure", true)!;
            Type ownershipType = plugin.GetType("ChromaGLS.Settings.FerrofluidGrabOwnership", true)!;
            using IDisposable world = (IDisposable)Activator.CreateInstance(worldType, nonPublic: true)!;

            MethodInfo materialFactory = environmentType.GetMethod("CreateContactMaterial", Static)!;
            PhysicsMaterial bodyMaterial = (PhysicsMaterial)materialFactory.Invoke(null, new object[] { false })!;
            PhysicsMaterial floorMaterial = (PhysicsMaterial)materialFactory.Invoke(null, new object[] { true })!;
            bodyMaterial.bounciness = floorMaterial.bounciness = ReproRestitution;
            GameObject floor = new("Cube landing floor") { layer = 3 };
            GameObject cube = new("Rolling cube");
            float previousBounceThreshold = Physics.bounceThreshold;
            try
            {
                Physics.bounceThreshold = 2f;
                worldType.GetMethod("MoveRootToScene", Instance)!.Invoke(world, new object[] { floor });
                floor.transform.position = Vector3.down * 0.5f;
                Collider floorCollider = (Collider)environmentType.GetMethod("AddFloorContactCollider", Static)!
                    .Invoke(null, new object[] { floor, new Vector3(12f, 1f, 12f), floorMaterial })!;
                object enclosure = Activator.CreateInstance(
                    enclosureType,
                    Instance,
                    null,
                    new object[] { Vector3.zero, 5f, Vector3.back * 5f, Vector3.forward, 0f },
                    null)!;
                object ownership = Activator.CreateInstance(ownershipType, nonPublic: true)!;

                Quaternion turn = Quaternion.AngleAxis(heading, Vector3.up);
                cube.transform.SetPositionAndRotation(turn * replay.Position, turn * replay.Rotation.normalized);
                cube.transform.localScale = Vector3.one * 0.55f;
                Component grabbable = cube.AddComponent(bodyType);
                bodyType.GetMethod("ConfigurePhysicsWorld", Instance)!.Invoke(grabbable, new object[] { world });
                bodyType.GetMethod("Initialize", Instance)!.Invoke(grabbable, new[] { enclosure, false, bodyMaterial, ownership });
                bodyType.GetMethod("ConfigureFloorContact", Instance)!.Invoke(grabbable, new object[] { floorCollider });
                bodyType.GetMethod("ConfigureCubeRoundness", Instance)!.Invoke(grabbable, new object[] { 0.48f });
                bodyType.GetMethod("ConfigureContactPhysics", Instance)!.Invoke(grabbable, new[] { config });

                Rigidbody body = (Rigidbody)bodyType.GetProperty("PhysicsBody", Instance)!.GetValue(grabbable)!;
                body.linearVelocity = turn * replay.LinearVelocity;
                body.angularVelocity = turn * replay.AngularVelocity;
                Physics.SyncTransforms();
                return MeasureLanding(body, world, worldType.GetMethod("Step", Instance)!);
            }
            finally
            {
                cube.SetActive(false);
                floor.SetActive(false);
                Object.Destroy(cube);
                Object.Destroy(floor);
                Object.Destroy(bodyMaterial);
                Object.Destroy(floorMaterial);
                Physics.bounceThreshold = previousBounceThreshold;
            }
        }

        private static LandingResult MeasureLanding(Rigidbody body, IDisposable world, MethodInfo step)
        {
            Vector3 acrossApproach = Vector3.Cross(Vector3.up, body.linearVelocity);
            Vector3 sideways = acrossApproach.normalized;
            LandingResult result = new()
            {
                LandingTime = -1f,
                MaximumSideSpeed = acrossApproach.magnitude * MaximumSideSpeedFraction,
            };
            bool descended = false;
            for (int frame = 1; frame <= 100; frame++)
            {
                float time = frame * FixedDelta;
                Vector3 before = body.linearVelocity;
                step.Invoke(world, new object[] { FixedDelta, FixedDelta, time });
                Vector3 after = body.linearVelocity;
                descended |= before.y < -0.5f;
                if (descended && result.LandingTime < 0f && after.y > before.y + 0.05f)
                {
                    result.LandingTime = time;
                    result.EntryVelocity = before;
                }

                // Include the descent because an early contact can deflect the cube before its velocity turns upward.
                if (!descended || (result.LandingTime >= 0f && time - result.LandingTime > LandingWindow))
                    continue;

                float sideSpeed = Mathf.Abs(Vector3.Dot(sideways, after));
                if (sideSpeed > result.PeakSideSpeed)
                {
                    result.PeakSideSpeed = sideSpeed;
                    result.PeakSideVelocity = after;
                    result.PeakSideTime = time;
                }
            }

            Vector3 localUp = Quaternion.Inverse(body.rotation) * Vector3.up;
            float upAlignment = Mathf.Max(Mathf.Abs(localUp.x), Mathf.Max(Mathf.Abs(localUp.y), Mathf.Abs(localUp.z)));
            result.RestTilt = Mathf.Acos(Mathf.Clamp01(upAlignment)) * Mathf.Rad2Deg;
            result.RestSpeed = body.linearVelocity.magnitude;
            result.SettledOnFace = result.RestTilt < 5f
                && result.RestSpeed < 0.05f
                && body.angularVelocity.magnitude < 0.2f
                && body.position.y > 0.15f
                && body.position.y < 0.4f;
            return result;
        }

        private readonly struct LandingReplay
        {
            internal LandingReplay(string name, Vector3 position, Quaternion rotation, Vector3 linearVelocity, Vector3 angularVelocity)
            {
                Name = name;
                Position = position;
                Rotation = rotation;
                LinearVelocity = linearVelocity;
                AngularVelocity = angularVelocity;
            }

            internal string Name { get; }

            internal Vector3 Position { get; }

            internal Quaternion Rotation { get; }

            internal Vector3 LinearVelocity { get; }

            internal Vector3 AngularVelocity { get; }
        }

        private struct LandingResult
        {
            internal float LandingTime;
            internal Vector3 EntryVelocity;
            internal float MaximumSideSpeed;
            internal float PeakSideSpeed;
            internal float PeakSideTime;
            internal Vector3 PeakSideVelocity;
            internal float RestSpeed;
            internal float RestTilt;
            internal bool SettledOnFace;
        }
    }
}
