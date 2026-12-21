using System;
using System.Collections;
using System.Reflection;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ChromaGLS.FerrofluidBundle
{
    internal static class FerrofluidCubeSurfaceMotionValidation
    {
        private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
        private const float Substep = 0.01f;

        public static void Run() => FerrofluidValidationRunner.Run(typeof(FerrofluidCubeSurfaceMotionValidation));

        private static IEnumerator RunRuntime()
        {
            Assembly plugin = FerrofluidValidationRuntime.CreateConfig().GetType().Assembly;
            Type worldType = plugin.GetType("ChromaGLS.Settings.FerrofluidPhysicsWorld", true)!;
            Type cubeType = plugin.GetType("ChromaGLS.Settings.FerrofluidGrabbable", true)!;
            Type enclosureType = plugin.GetType("ChromaGLS.Settings.FerrofluidGrabEnclosure", true)!;
            using IDisposable world = (IDisposable)Activator.CreateInstance(worldType, nonPublic: true)!;
            GameObject root = new("Surface impact timing cube");
            root.transform.position = Vector3.up;
            PhysicsMaterial material = new();
            try
            {
                object enclosure = Activator.CreateInstance(
                    enclosureType,
                    Instance,
                    null,
                    new object[] { Vector3.zero, 5f, Vector3.back * 5f, Vector3.forward, 0f },
                    null)!;
                Component cube = root.AddComponent(cubeType);
                cubeType.GetMethod("ConfigurePhysicsWorld", Instance)!.Invoke(cube, new object[] { world });
                cubeType.GetMethod("Initialize", Instance)!.Invoke(cube, new[] { enclosure, false, material, null });
                Rigidbody body = (Rigidbody)cubeType.GetProperty("PhysicsBody", Instance)!.GetValue(cube)!;
                MethodInfo begin = cubeType.GetMethod("CapturePreviousPhysicsPose", Instance)!;
                MethodInfo capture = cubeType.GetMethod("CaptureCurrentPhysicsPose", Instance)!;
                MethodInfo render = cubeType.GetMethod("RenderPhysicsPose", Instance)!;
                MethodInfo take = cubeType.GetMethod("TryTakeSurfaceImpulse", Instance)!;

                // Seed the rolling pose, then model the two velocity changes as the face lands.
                begin.Invoke(cube, null);
                body.angularVelocity = Vector3.forward * 8f;
                capture.Invoke(cube, new object[] { Substep });
                Sample(1f);
                begin.Invoke(cube, null);
                body.rotation = Quaternion.AngleAxis(3f, Vector3.forward);
                body.angularVelocity = Vector3.forward * 5f;
                capture.Invoke(cube, new object[] { Substep });
                body.rotation = Quaternion.AngleAxis(5f, Vector3.forward);
                body.angularVelocity = Vector3.zero;
                capture.Invoke(cube, new object[] { Substep });

                AssertAngularKick(Vector3.zero, Sample(0f), "before the rendered impact");
                AssertAngularKick(Vector3.forward * 3f, Sample(0.5f), "at the first impact");
                AssertAngularKick(Vector3.zero, Sample(0.5f), "on a repeated render of the first impact");
                AssertAngularKick(Vector3.forward * 5f, Sample(1f), "at the second impact");

                begin.Invoke(cube, null);
                body.angularVelocity = Vector3.right * 2f;
                capture.Invoke(cube, new object[] { Substep });
                AssertAngularKick(Vector3.left, Sample(0.5f), "halfway through an impact");
                begin.Invoke(cube, null);
                capture.Invoke(cube, new object[] { Substep });
                AssertAngularKick(Vector3.left, Sample(0f), "after the previous interval ended between renders");
                AssertAngularKick(Vector3.zero, Sample(1f), "in the following interval at constant angular velocity");
                Debug.Log("[FerrofluidCubeSurfaceMotionValidation] PASS: cube tips receive the two angular impulses with their displayed poses.");

                Vector3 Sample(float alpha)
                {
                    render.Invoke(cube, new object[] { alpha });
                    object[] impulses = { Vector3.zero, Vector3.zero };
                    take.Invoke(cube, impulses);
                    return (Vector3)impulses[1];
                }
            }
            finally
            {
                root.SetActive(false);
                Object.Destroy(root);
                Object.Destroy(material);
            }

            yield return null;
        }

        private static void AssertAngularKick(Vector3 expected, Vector3 actual, string phase)
        {
            if (Vector3.Distance(actual, expected) > 0.0001f)
                throw new InvalidOperationException($"Cube tip angular kick {phase} was {actual:F4}. Expected {expected:F4}.");
        }
    }
}
