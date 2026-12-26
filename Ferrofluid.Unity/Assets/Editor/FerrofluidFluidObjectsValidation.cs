#nullable enable annotations

using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ChromaGLS.FerrofluidBundle
{
    internal static class FerrofluidFluidObjectsValidation
    {
        private static void AssertTrue(bool condition, string message)
        {
            if (!condition)
                throw new Exception(message);
        }

        public static void Run()
            => FerrofluidValidationRunner.Run(typeof(FerrofluidFluidObjectsValidation));

        public static void RunPerformance()
            => FerrofluidValidationRunner.Run(typeof(PerformanceValidation));

        public static void RunRipples()
            => FerrofluidValidationRunner.Run(typeof(RippleValidation));

        public static void RunGroundSpinRipples()
            => FerrofluidValidationRunner.Run(typeof(GroundSpinRippleValidation));

        private static class GroundSpinRippleValidation
        {
            private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
            private const float StepSeconds = 1f / 120f;

            private static void RunRuntime()
            {
                object config = FerrofluidValidationRuntime.CreateConfig();
                Assembly plugin = config.GetType().Assembly;
                Type worldType = plugin.GetType("ChromaGLS.Settings.FerrofluidPhysicsWorld", true)!;
                Type bodyType = plugin.GetType("ChromaGLS.Settings.FerrofluidGrabbable", true)!;
                Type enclosureType = plugin.GetType("ChromaGLS.Settings.FerrofluidGrabEnclosure", true)!;
                Type grabPhysicsType = plugin.GetType("ChromaGLS.Settings.FerrofluidGrabPhysics", true)!;
                using IDisposable world = (IDisposable)Activator.CreateInstance(worldType, nonPublic: true)!;
                object enclosure = Activator.CreateInstance(enclosureType, Instance, null,
                    new object[] { Vector3.zero, 5f, Vector3.back * 5f, Vector3.forward, 0f }, null)!;
                var floor = new GameObject("Ground spin ripple validation floor");
                var material = new PhysicsMaterial("Ground spin ripple validation material");
                try
                {
                    BoxCollider floorCollider = floor.AddComponent<BoxCollider>();
                    floorCollider.center = Vector3.down * 0.1f;
                    floorCollider.size = new Vector3(8f, 0.2f, 8f);
                    floorCollider.sharedMaterial = material;
                    worldType.GetMethod("MoveRootToScene", Instance)!.Invoke(world, new object[] { floor });
                    MethodInfo step = worldType.GetMethod("Step", Instance)!;
                    MethodInfo takeImpact = bodyType.GetMethod("TakeRippleContact", Instance)!;
                    MethodInfo? takeSpin = bodyType.GetMethod("TakeGroundSpinRipple", Instance);
                    var failures = new List<string>();
                    foreach (string shape in new[] { "RoundedCube", "Sphere" })
                    {
                        using var fluid = new FerrofluidValidationRuntime(shape, config, spikesAllowed: false);
                        var root = new GameObject("Ground spin ripple validation toy");
                        try
                        {
                            root.transform.localScale = Vector3.one * 0.55f;
                            ((MeshRenderer)fluid.Get("_renderer")).transform.localScale = root.transform.localScale;
                            root.transform.position = Vector3.up * 3f;
                            var toy = root.AddComponent(bodyType);
                            bodyType.GetMethod("ConfigurePhysicsWorld", Instance)!.Invoke(toy, new object[] { world });
                            bodyType.GetMethod("Initialize", Instance)!.Invoke(toy, new[] { enclosure, shape == "Sphere", material, null });
                            bodyType.GetMethod("ConfigureFloorContact", Instance)!.Invoke(toy, new object[] { floorCollider });
                            bodyType.GetProperty("TrackRippleContacts", Instance)!.SetValue(toy, true);
                            Rigidbody body = (Rigidbody)bodyType.GetProperty("PhysicsBody", Instance)!.GetValue(toy)!;
                            Material surface = (Material)fluid.Get("_surfaceMaterial");
                            float time = 0f;
                            float spinRate = 20f * 2f * Mathf.PI;
                            body.angularVelocity = Vector3.up * spinRate;
                            List<Vector3> airborne = Observe(55);

                            Quaternion groundPose = shape == "Sphere"
                                ? Quaternion.identity
                                : Quaternion.FromToRotation(Vector3.one.normalized, Vector3.up);
                            object grabShape = bodyType.GetProperty("GrabShape", Instance)!.GetValue(toy)!;
                            float extent = (float)grabPhysicsType.GetMethod("EvaluateSupportExtent", BindingFlags.Static | BindingFlags.NonPublic)!
                                .Invoke(null, new[] { grabShape, groundPose, Vector3.down })!;
                            body.position = Vector3.up * extent;
                            body.rotation = groundPose;
                            body.linearVelocity = Vector3.zero;
                            body.angularVelocity = Vector3.up * spinRate;
                            List<Vector3> grounded = Observe(115);
                            if (airborne.Count != 0 || grounded.Count < 3 || grounded[0].x is < 3.7f or > 4.4f)
                                failures.Add($"{shape}: expected a light wave every four grounded turns, got {grounded.Count} ground and {airborne.Count} air waves.");

                            for (int i = 0; i < grounded.Count; i++)
                            {
                                float turns = grounded[i].x - (i > 0 ? grounded[i - 1].x : 0f);
                                float height = grounded[i].y;
                                float width = grounded[i].z;
                                string message = $"{shape}: wave after {turns:F2} turns, crest={height * 1000f:F2} mm, width={width * 100f:F1} cm";
                                if (turns is < 3.7f or > 4.4f || height is < 0.0005f or > 0.002f || width is < 0.26f or > 0.33f)
                                    failures.Add(message);
                                else
                                    Debug.Log($"[GroundSpinRippleValidation] {message}");
                            }

                            List<Vector3> Observe(int steps)
                            {
                                var pulses = new List<Vector3>();
                                float turns = 0f;
                                for (int i = 0; i < steps; i++)
                                {
                                    time += StepSeconds;
                                    step.Invoke(world, new object[] { StepSeconds, StepSeconds, time });
                                    turns += body.angularVelocity.magnitude * (StepSeconds / (2f * Mathf.PI));
                                    fluid.Invoke("RecordFluidContact", takeImpact.Invoke(toy, null)!);
                                    Vector3 spin = takeSpin?.Invoke(toy, null) is Vector3 pulse ? pulse : Vector3.zero;
                                    if (spin != Vector3.zero)
                                        fluid.Invoke("RecordGroundSpinRipple", spin);

                                    fluid.Invoke("AdvancePrimitiveSimulation", StepSeconds);
                                    if (spin != Vector3.zero)
                                    {
                                        float width = 0.096f / surface.GetVector("_FluidRippleWidths").x;
                                        pulses.Add(new Vector3(turns, surface.GetVector("_FluidRippleA").w, width));
                                    }
                                }

                                return pulses;
                            }
                        }
                        finally
                        {
                            Object.DestroyImmediate(root);
                        }
                    }

                    AssertTrue(failures.Count == 0, string.Join(" | ", failures));
                    Debug.Log("[GroundSpinRippleValidation] PASS: both shapes emit light ground spin ripples and stay quiet in midair.");
                }
                finally
                {
                    Object.DestroyImmediate(floor);
                    Object.DestroyImmediate(material);
                }
            }
        }

        private static class RippleValidation
        {
            private static void RunRuntime()
            {
                var samples = new Vector2[81];
                for (int i = 0; i < samples.Length; i++)
                    samples[i] = new Vector2(((i % 9) + 0.5f) / 9f, ((i / 9) + 0.5f) / 9f);

                var failures = new List<string>();
                foreach (string shape in new[] { "RoundedCube", "Sphere" })
                {
                    object config = FerrofluidValidationRuntime.CreateConfig();
                    using var fluid = new FerrofluidValidationRuntime(shape, config, spikesAllowed: false);
                    var material = (Material)fluid.Get("_surfaceMaterial");
                    var renderer = (MeshRenderer)fluid.Get("_renderer");
                    renderer.transform.localScale = Vector3.one * 0.55f;
                    Matrix4x4 objectToWorld = renderer.localToWorldMatrix;
                    Color[] rest = FerrofluidSurfaceProbe.Sample(material, samples, 0, objectToWorld);
                    Color[] normals = FerrofluidSurfaceProbe.Sample(material, samples, 1, objectToWorld);
                    fluid.Invoke("SetPrimitiveMotion", Vector3.zero, Vector3.zero);
                    fluid.Invoke("RecordPrimitivePhysicsImpulse", Vector3.right * 1.5f, Vector3.zero);
                    fluid.Invoke("AdvancePrimitiveSimulation", 1f / 480f);
                    float launchFront = material.GetVector("_FluidRippleFronts").x;
                    float peak = ReadCrestHeights(fluid, config, material, objectToWorld, 1)[0];
                    float oppositePeak = ReadCrestHeights(fluid, config, material, objectToWorld, 1, opposite: true)[0];
                    string peakHeight = $"{shape}: first-frame crests={peak * 1000f:F2} mm at impact and {oppositePeak * 1000f:F2} mm opposite after a 1.5 m/s impact";
                    if (Mathf.Abs(peak - 0.01f) > 0.001f || oppositePeak is < 0.007f or > 0.0115f)
                        failures.Add(peakHeight);
                    else
                        Debug.Log($"[FerrofluidRippleValidation] {peakHeight}");

                    Color[] firstFrame = FerrofluidSurfaceProbe.Sample(material, samples, 0, objectToWorld);
                    int moved = 0;
                    int distant = 0;
                    float minimum = 0f;
                    float maximum = 0f;
                    for (int i = 0; i < rest.Length; i++)
                    {
                        Vector3 origin = (Vector4)rest[i];
                        if (origin.normalized.x is < -0.94f or > 0.25f)
                            continue;

                        distant++;
                        Vector3 normal = ((Vector4)normals[i]).normalized;
                        float height = Vector3.Dot(((Vector4)firstFrame[i]) - (Vector4)rest[i], normal);
                        if (Mathf.Abs(height) > 0.0002f)
                            moved++;

                        minimum = Mathf.Min(minimum, height);
                        maximum = Mathf.Max(maximum, height);
                    }

                    string shudder = $"{shape}: immediate motion at {moved}/{distant} distant samples, {minimum * 1000f:F2} to {maximum * 1000f:F2} mm";
                    if (moved * 2 < distant || minimum > -0.0004f || maximum < 0.0004f
                        || minimum < -0.004f || maximum > 0.004f)
                        failures.Add(shudder);
                    else
                        Debug.Log($"[FerrofluidRippleValidation] {shudder}");

                    Advance(12);
                    float travel = material.GetVector("_FluidRippleFronts").x - launchFront;
                    float travelingCrest = ReadCrestHeights(fluid, config, material, objectToWorld, 1)[0];
                    float oppositeCrest = ReadCrestHeights(fluid, config, material, objectToWorld, 1, opposite: true)[0];
                    string progress = $"{shape}: wavefronts traveled {travel:P1} of the pole-to-pole arc in 100 ms with crests of {travelingCrest * 1000f:F2}/{oppositeCrest * 1000f:F2} mm";
                    if (travel is < 0.100f or > 0.115f || travelingCrest < 0.005f || oppositeCrest < 0.003f)
                        failures.Add(progress);
                    else
                        Debug.Log($"[FerrofluidRippleValidation] {progress}");

                    Advance(28);
                    CheckSpacing(opposite: false);
                    CheckSpacing(opposite: true);

                    float shoulder = ReadCrestHeights(fluid, config, material, objectToWorld, 1, arcOffset: -0.055f)[0];
                    if (shoulder < 0.0005f)
                        failures.Add($"{shape}: a spreading crest must move the surface 5.5 cm from its peak (motion={shoulder * 1000f:F2} mm).");

                    Advance(116);
                    CheckTravel(1.3f, 0.70f);
                    Advance(96);
                    CheckTravel(2.1f, 1.13f);
                    Advance(96);
                    CheckTravel(2.9f, 1.56f);
                    Advance(6);
                    CheckTravel(2.95f, 1.59f);

                    Advance(12);
                    float impactResidual = MaximumMotion(rest, FerrofluidSurfaceProbe.Sample(material, samples, 0, objectToWorld));
                    if (impactResidual > 0.00002f)
                        failures.Add($"{shape}: impact ripples must settle (residual={impactResidual * 1000f:F3} mm).");

                    (float softPeak, float softShoulder) = ContactCrest(0.5f);
                    (float hardPeak, float hardShoulder) = ContactCrest(2.5f);
                    string contactProfile = $"{shape}: soft/hard contact crests={softPeak * 1000f:F2}/{hardPeak * 1000f:F2} mm with relative shoulders {softShoulder / softPeak:P1}/{hardShoulder / hardPeak:P1} at 5.5 cm";
                    if (softPeak < 0.0008f || softPeak > hardPeak * 0.25f || hardPeak < 0.013f
                        || softShoulder < softPeak * 0.055f || hardShoulder > hardPeak * 0.035f)
                        failures.Add(contactProfile);
                    else
                        Debug.Log($"[FerrofluidRippleValidation] {contactProfile}");

                    CheckInterference();
                    CheckContactRetention();

                    fluid.Invoke("SetPrimitiveMotion", Vector3.zero, Vector3.up * (20f * 2f * Mathf.PI));
                    Advance(120);
                    Color[] spun = FerrofluidSurfaceProbe.Sample(material, samples, 0, objectToWorld);
                    Advance(8);
                    float spinMotion = MaximumMotion(spun, FerrofluidSurfaceProbe.Sample(material, samples, 0, objectToWorld));
                    if (spinMotion < 0.001f)
                        failures.Add($"{shape}: steady 20 RPS must keep the height pattern moving (motion={spinMotion * 1000f:F2} mm).");

                    fluid.Invoke("SetPrimitiveMotion", Vector3.zero, Vector3.zero);
                    Advance(180);
                    float spinResidual = MaximumMotion(rest, FerrofluidSurfaceProbe.Sample(material, samples, 0, objectToWorld));
                    if (spinResidual > 0.00002f)
                        failures.Add($"{shape}: the wake must settle after spin stops (residual={spinResidual * 1000f:F3} mm).");

                    Debug.Log($"[FerrofluidRippleValidation] {shape}: spin motion={spinMotion * 1000f:F2} mm.");

                    void Advance(int ticks)
                    {
                        for (int tick = 0; tick < ticks; tick++)
                            fluid.Invoke("AdvancePrimitiveSimulation", 1f / 120f);
                    }

                    void CheckSpacing(bool opposite)
                    {
                        float[] crests = ReadCrestHeights(fluid, config, material, objectToWorld, 3, opposite: opposite);
                        float lead = crests[0];
                        float second = crests[1];
                        float third = crests[2];
                        string end = opposite ? "opposite" : "impact";
                        string heights = $"{shape}: {end} crest heights={lead * 1000f:F2}, {second * 1000f:F2}, {third * 1000f:F2} mm at 15 cm arc spacing";
                        if (lead < 0.0015f || Mathf.Abs(second - (lead * 0.5f)) > lead * 0.06f
                            || Mathf.Abs(third - (lead * 0.25f)) > lead * 0.04f)
                            failures.Add(heights);
                        else
                            Debug.Log($"[FerrofluidRippleValidation] {heights}");
                    }

                    void CheckTravel(float seconds, float expectedLaps)
                    {
                        float laps = (material.GetVector("_FluidRippleFronts").x - launchFront) * 0.5f;
                        float impact = ReadCrestHeights(fluid, config, material, objectToWorld, 1)[0];
                        float opposite = ReadCrestHeights(fluid, config, material, objectToWorld, 1, opposite: true)[0];
                        float widthScale = 1f / material.GetVector("_FluidRippleWidths").x;
                        float expectedWidth = 1f + (4f * laps / 1.625f);
                        float maximumHeight = peak * (expectedLaps >= 1.5f ? 0.08f : 0.65f);
                        string lap = $"{shape}: after {seconds:F2} s, at lap {laps:F2}, impact/opposite crests={impact * 1000f:F2}/{opposite * 1000f:F2} mm, width={9.6f * widthScale:F1} cm";
                        if (Mathf.Abs(laps - expectedLaps) > 0.04f || Mathf.Abs(widthScale - expectedWidth) > 0.02f
                            || impact > maximumHeight || opposite > maximumHeight)
                            failures.Add(lap);
                        else
                            Debug.Log($"[FerrofluidRippleValidation] {lap}");
                    }

                    (float Peak, float Shoulder) ContactCrest(float speed)
                    {
                        fluid.Invoke("RecordPrimitivePhysicsImpulse", Vector3.right * 3f, Vector3.zero);
                        fluid.Invoke("RecordFluidContact", Vector3.right * speed);
                        Advance(1);
                        float height = ReadCrestHeights(fluid, config, material, objectToWorld, 1)[0];
                        float width = ReadCrestHeights(fluid, config, material, objectToWorld, 1, arcOffset: 0.055f)[0];
                        fluid.Invoke("AdvancePrimitiveSimulation", 5f);
                        return (height, width);
                    }

                    void CheckInterference()
                    {
                        Vector3 kick = Vector3.right * 1.5f;
                        fluid.Invoke("RecordPrimitivePhysicsImpulse", kick, Vector3.zero);
                        Advance(11);
                        fluid.Invoke("RecordPrimitivePhysicsImpulse", kick, Vector3.zero);
                        Advance(85);
                        Vector4 fronts = material.GetVector("_FluidRippleFronts");
                        Vector2[] probes = MapWaveAngles(fluid, config, new[]
                        {
                            (fronts.x + fronts.y) * 0.5f * Mathf.PI,
                            Mathf.Lerp(fronts.x, fronts.y, 0.15f) * Mathf.PI,
                        });
                        Color[] combined = FerrofluidSurfaceProbe.Sample(material, probes, 0, objectToWorld);
                        Vector4 newer = material.GetVector("_FluidRippleA");
                        Vector4 older = material.GetVector("_FluidRippleB");
                        material.SetVector("_FluidRippleA", Vector4.zero);
                        Color[] earlier = FerrofluidSurfaceProbe.Sample(material, probes, 0, objectToWorld);
                        material.SetVector("_FluidRippleB", Vector4.zero);
                        Color[] baseline = FerrofluidSurfaceProbe.Sample(material, probes, 0, objectToWorld);
                        material.SetVector("_FluidRippleA", newer);
                        Color[] later = FerrofluidSurfaceProbe.Sample(material, probes, 0, objectToWorld);
                        material.SetVector("_FluidRippleB", older);

                        float reinforcement = 0f;
                        float cancellation = 0f;
                        for (int i = 0; i < probes.Length; i++)
                        {
                            Vector4 first = (Vector4)earlier[i] - (Vector4)baseline[i];
                            Vector4 second = (Vector4)later[i] - (Vector4)baseline[i];
                            Vector4 sum = (Vector4)combined[i] - (Vector4)baseline[i];
                            if ((sum - first - second).magnitude > 0.00005f)
                                failures.Add($"{shape}: ripple displacements must add at overlap sample {i}.");

                            float larger = Mathf.Max(first.magnitude, second.magnitude);
                            if (i == 0)
                                reinforcement = sum.magnitude - larger;
                            else
                                cancellation = larger - sum.magnitude;
                        }

                        string interference = $"{shape}: overlapping ripples reinforce by {reinforcement * 1000f:F2} mm and cancel by {cancellation * 1000f:F2} mm";
                        if (reinforcement < 0.0005f || cancellation < 0.0002f)
                            failures.Add(interference);
                        else
                            Debug.Log($"[FerrofluidRippleValidation] {interference}");

                        fluid.Invoke("AdvancePrimitiveSimulation", 5f);
                    }

                    void CheckContactRetention()
                    {
                        fluid.Invoke("RecordFluidContact", Vector3.right * 2.5f);
                        Advance(15);
                        fluid.Invoke("RecordFluidContact", Vector3.right * 0.5f);
                        Advance(15);
                        float firstAngle = material.GetVector("_FluidRippleFronts").y * Mathf.PI;
                        Vector2[] probes = MapWaveAngles(fluid, config, new[] { firstAngle });
                        Vector4 later = material.GetVector("_FluidRippleA");
                        Vector4 first = material.GetVector("_FluidRippleB");
                        material.SetVector("_FluidRippleA", Vector4.zero);
                        Color before = FerrofluidSurfaceProbe.Sample(material, probes, 0, objectToWorld)[0];
                        material.SetVector("_FluidRippleB", Vector4.zero);
                        Color baseline = FerrofluidSurfaceProbe.Sample(material, probes, 0, objectToWorld)[0];
                        material.SetVector("_FluidRippleA", later);
                        material.SetVector("_FluidRippleB", first);

                        fluid.Invoke("RecordFluidContact", Vector3.right * 0.4f);
                        Advance(1);
                        later = material.GetVector("_FluidRippleA");
                        Vector4 second = material.GetVector("_FluidRippleB");
                        material.SetVector("_FluidRippleA", Vector4.zero);
                        material.SetVector("_FluidRippleB", Vector4.zero);
                        Color after = FerrofluidSurfaceProbe.Sample(material, probes, 0, objectToWorld)[0];
                        material.SetVector("_FluidRippleA", later);
                        material.SetVector("_FluidRippleB", second);

                        float beforeHeight = Vector4.Distance(before, baseline);
                        float afterHeight = Vector4.Distance(after, baseline);
                        string retention = $"{shape}: first contact crest before/after two weaker rebounds={beforeHeight * 1000f:F2}/{afterHeight * 1000f:F2} mm";
                        if (beforeHeight < 0.006f || afterHeight < beforeHeight * 0.85f)
                            failures.Add(retention);
                        else
                            Debug.Log($"[FerrofluidRippleValidation] {retention}");

                        fluid.Invoke("AdvancePrimitiveSimulation", 5f);
                    }
                }

                if (failures.Count > 0)
                    throw new Exception(string.Join(" | ", failures));

                Debug.Log("[FerrofluidRippleValidation] PASS: impact waves travel and settle, and steady spin animates both fluid surfaces.");
            }

            private static float[] ReadCrestHeights(
                FerrofluidValidationRuntime fluid, object config, Material material, Matrix4x4 objectToWorld, int count,
                float arcOffset = 0f, bool opposite = false)
            {
                float radius = 0.5f * objectToWorld.lossyScale.x;
                float front = material.GetVector("_FluidRippleFronts").x * Mathf.PI;
                var angles = new float[count];
                for (int i = 0; i < angles.Length; i++)
                    angles[i] = front + ((arcOffset - (i * 0.15f)) / radius);

                Vector2[] crests = MapWaveAngles(fluid, config, angles, opposite);
                Color[] raised = FerrofluidSurfaceProbe.Sample(material, crests, 0, objectToWorld);
                Vector4 ripple = material.GetVector("_FluidRippleA");
                material.SetVector("_FluidRippleA", Vector4.zero);
                Color[] rest = FerrofluidSurfaceProbe.Sample(material, crests, 0, objectToWorld);
                material.SetVector("_FluidRippleA", ripple);

                var heights = new float[count];
                for (int i = 0; i < heights.Length; i++)
                    heights[i] = Vector4.Distance(raised[i], rest[i]);

                return heights;
            }

            private static Vector2[] MapWaveAngles(FerrofluidValidationRuntime fluid, object config, float[] angles, bool opposite = false)
            {
                const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
                Type environment = config.GetType().Assembly.GetType("ChromaGLS.Settings.FerrofluidEnvironmentObjects", true)!;
                MethodInfo map = environment.GetMethod("EvaluateSurfaceUv", flags)!;
                float yaw = (float)environment.GetMethod("EvaluateChartYawDegrees", flags)!.Invoke(null, new[] { fluid.Get("_shape"), config });
                var samples = new Vector2[angles.Length];
                for (int i = 0; i < samples.Length; i++)
                {
                    float angle = angles[i];
                    var direction = new Vector3(Mathf.Cos(angle) * (opposite ? -1f : 1f), Mathf.Sin(angle), 0f);
                    samples[i] = (Vector2)map.Invoke(null, new object[] { direction, yaw });
                }

                return samples;
            }

            private static float MaximumMotion(Color[] before, Color[] after)
            {
                float maximum = 0f;
                for (int i = 0; i < before.Length; i++)
                    maximum = Mathf.Max(maximum, Vector4.Distance(before[i], after[i]));
                return maximum;
            }
        }

        private static IEnumerator RunRuntime()
        {
            object config = FerrofluidValidationRuntime.CreateConfig();
            Assembly plugin = config.GetType().Assembly;
            Type envType = plugin.GetType("ChromaGLS.Settings.FerrofluidEnvironmentObjects", true)!;
            Type managerType = envType.GetNestedType("FerrofluidEnvironmentManager", BindingFlags.NonPublic)!;
            Type pluginType = plugin.GetType("ChromaGLS.Plugin", true)!;
            Type effectType = plugin.GetType("ChromaGLS.Settings.FerrofluidPrimitiveEffect", true)!;
            Type grabbableType = plugin.GetType("ChromaGLS.Settings.FerrofluidGrabbable", true)!;
            Type ownershipType = plugin.GetType("ChromaGLS.Settings.FerrofluidGrabOwnership", true)!;
            Type controllerType = plugin.GetType("ChromaGLS.Settings.FerrofluidMagnetController", true)!;
            MethodInfo setCube = pluginType.GetMethod("SetFerrofluidCubeEnabled", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!;
            MethodInfo setSphere = pluginType.GetMethod("SetFerrofluidSphereEnabled", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!;
            MethodInfo setFluidCube = pluginType.GetMethod("SetFluidCubeEnabled", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!;
            MethodInfo setFluidSphere = pluginType.GetMethod("SetFluidSphereEnabled", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!;

            SimulationMode previousMode = Physics.simulationMode;
            float previousDelta = Time.fixedDeltaTime;
            RenderTexture previousTarget = RenderTexture.active;
            Physics.simulationMode = SimulationMode.Script;
            Time.fixedDeltaTime = 0.02f;
            GameObject anchor = new("fluid fixture anchor");
            GameObject managerObject = new("fluid fixture manager");
            object[] captured = new object[7];
            string[] staticNames = { "_config", "_manager", "_menuActive", "_cubeEnabled", "_sphereEnabled", "_fluidCubeEnabled", "_fluidSphereEnabled" };
            List<GameObject> ownedRoots = new();
            List<Material> ownedMaterials = new();
            Component manager = null!;
            try
            {
                for (int index = 0; index < staticNames.Length; index++)
                    captured[index] = envType.GetField(staticNames[index], BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;

                envType.GetField("_config", BindingFlags.Static | BindingFlags.NonPublic)!.SetValue(null, config);
                managerObject.SetActive(false);
                manager = managerObject.AddComponent(managerType);
                managerObject.transform.SetParent(anchor.transform, false);
                managerType.GetField("_playerAnchor", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(manager, anchor.transform);
                managerType.GetField("_enclosureResolved", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(manager, true);
                Type enclosureType = plugin.GetType("ChromaGLS.Settings.FerrofluidGrabEnclosure", true)!;
                object enclosure = Activator.CreateInstance(
                    enclosureType,
                    BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public,
                    null,
                    new object[] { Vector3.zero, 4.2f, new Vector3(0f, 0f, -4.2f), Vector3.forward, 0f },
                    null)!;
                managerType.GetField("_enclosure", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(manager, enclosure);
                MethodInfo contactMaterial = envType.GetMethod("CreateContactMaterial", BindingFlags.Static | BindingFlags.NonPublic)!;
                managerType.GetField("_enclosureMaterial", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(manager, contactMaterial.Invoke(null, new object[] { false }));
                managerType.GetField("_floorMaterial", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(manager, contactMaterial.Invoke(null, new object[] { true }));
                managerType.GetField("_grabOwnership", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(manager, Activator.CreateInstance(ownershipType, true));
                managerType.GetField("_grabInput", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(
                    manager, controllerType.GetMethod("CreateForGrab", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!.Invoke(null, null));
                managerType.GetMethod("CreateEnclosureFloor", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(manager, null);

                foreach (string flag in new[] { "_cubeEnabled", "_sphereEnabled", "_fluidCubeEnabled", "_fluidSphereEnabled" })
                    envType.GetField(flag, BindingFlags.Static | BindingFlags.NonPublic)!.SetValue(null, false);
                envType.GetField("_manager", BindingFlags.Static | BindingFlags.NonPublic)!.SetValue(null, manager);
                envType.GetField("_menuActive", BindingFlags.Static | BindingFlags.NonPublic)!.SetValue(null, true);
                managerObject.SetActive(true);

                FieldInfo Effect(string name) => managerType.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!;
                object? GrabbableOf(object? effect) => effect == null ? null : effectType.GetProperty("Grabbable", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(effect);

                // CASE A: placement and independence.
                setCube.Invoke(null, new object[] { true });
                setSphere.Invoke(null, new object[] { true });
                object? cube = Effect("_cube").GetValue(manager);
                object? sphere = Effect("_sphere").GetValue(manager);
                AssertTrue(cube != null && sphere != null, "originals must spawn");
                AssertTrue(Effect("_fluidCube").GetValue(manager) == null && Effect("_fluidSphere").GetValue(manager) == null, "fluids must stay off");
                setFluidCube.Invoke(null, new object[] { true });
                setFluidSphere.Invoke(null, new object[] { true });
                object? fluidCube = Effect("_fluidCube").GetValue(manager);
                object? fluidSphere = Effect("_fluidSphere").GetValue(manager);
                AssertTrue(fluidCube != null && fluidSphere != null, "fluid extras must spawn");
                AssertTrue(Effect("_cube").GetValue(manager) == cube && Effect("_sphere").GetValue(manager) == sphere, "original references must stay");
                object?[] effects = { cube, sphere, fluidCube, fluidSphere };
                Vector3[] expected =
                {
                    new(-1f, 0.275f, 1f), new(1f, 0.275f, 1f), new(-1f, 0.275f, 0f), new(1f, 0.275f, 0f),
                };
                for (int index = 0; index < 4; index++)
                {
                    for (int other = index + 1; other < 4; other++)
                    {
                        AssertTrue(effects[index] != effects[other], "effects are distinct");
                        AssertTrue(GrabbableOf(effects[index]) != GrabbableOf(effects[other]), "grabbables are distinct");
                        AssertTrue(((Component)effects[index]!).GetComponent<Renderer>().sharedMaterial
                            != ((Component)effects[other]!).GetComponent<Renderer>().sharedMaterial, "materials are distinct");
                    }

                    AssertTrue(GrabbableOf(effects[index]) != null, $"slot {index} grabbable attached");
                    AssertTrue(((Component)effects[index]!).GetComponent<Rigidbody>() != null, $"slot {index} rigidbody exists");
                    AssertTrue(((Component)effects[index]!).GetComponentInChildren<Collider>() != null, $"slot {index} collider exists");
                    Component effect = (Component)effects[index]!;
                    AssertTrue(Vector3.Distance(effect.transform.position, expected[index]) < 0.001f, $"slot {index} placement");
                    AssertTrue(Vector3.Distance(effect.transform.localScale, Vector3.one * 0.55f) < 0.001f, $"slot {index} scale");
                    ownedRoots.Add(effect.gameObject);
                    ownedMaterials.Add(effect.GetComponent<Renderer>().sharedMaterial);
                }

                foreach ((object? original, object? fluid) in new[] { (cube, fluidCube), (sphere, fluidSphere) })
                {
                    Rigidbody originalBody = ((Component)original!).GetComponent<Rigidbody>();
                    Rigidbody fluidBody = ((Component)fluid!).GetComponent<Rigidbody>();
                    AssertTrue(Mathf.Approximately(originalBody.mass, fluidBody.mass), "matching shape mass");
                    AssertTrue(Mathf.Approximately(originalBody.maxAngularVelocity, fluidBody.maxAngularVelocity), "matching angular cap");
                    AssertTrue(originalBody.interpolation == fluidBody.interpolation, "matching interpolation");
                    AssertTrue(originalBody.collisionDetectionMode == fluidBody.collisionDetectionMode, "matching collision mode");
                    AssertTrue(Mathf.Approximately(originalBody.linearDamping, fluidBody.linearDamping), "matching linear damping");
                    AssertTrue(Mathf.Approximately(originalBody.angularDamping, fluidBody.angularDamping), "matching angular damping");
                    AssertTrue(originalBody.useGravity == fluidBody.useGravity, "matching gravity");
                    AssertTrue(((Component)original).GetComponentInChildren<Collider>().GetType()
                        == ((Component)fluid).GetComponentInChildren<Collider>().GetType(), "matching collider type");
                    // Spheres clone the shared enclosure material per grabbable, so compare
                    // the contact behavior rather than object identity.
                    PhysicsMaterial? originalMaterial = ((Component)original).GetComponentInChildren<Collider>().sharedMaterial;
                    PhysicsMaterial? fluidMaterial = ((Component)fluid).GetComponentInChildren<Collider>().sharedMaterial;
                    AssertTrue(originalMaterial != null && fluidMaterial != null
                        && Mathf.Approximately(originalMaterial.dynamicFriction, fluidMaterial.dynamicFriction)
                        && Mathf.Approximately(originalMaterial.staticFriction, fluidMaterial.staticFriction)
                        && originalMaterial.frictionCombine == fluidMaterial.frictionCombine
                        && Mathf.Approximately(originalMaterial.bounciness, fluidMaterial.bounciness)
                        && originalMaterial.bounceCombine == fluidMaterial.bounceCombine,
                        $"matching contact material ({(originalMaterial == null ? "none" : originalMaterial.name)} vs {(fluidMaterial == null ? "none" : fluidMaterial.name)})");
                }

                Debug.Log("[FerrofluidFluidObjectsValidation] CASE placement/shape equivalence PASS");

                // CASE B: hover resolves each root AND its child to the same grabbable.
                MethodInfo resolve = managerType.GetMethod("ResolveHovered", BindingFlags.Instance | BindingFlags.NonPublic)!;
                foreach (object? effect in effects)
                {
                    Transform root = ((Component)effect!).transform;
                    AssertTrue(resolve.Invoke(manager, new object[] { root.gameObject }) == GrabbableOf(effect), "root hover resolves");
                    GameObject child = new("hover child");
                    child.transform.SetParent(root, false);
                    AssertTrue(resolve.Invoke(manager, new object[] { child }) == GrabbableOf(effect), "child hover resolves");
                    Object.Destroy(child);
                }

                Debug.Log("[FerrofluidFluidObjectsValidation] CASE hover PASS");

                // CASE C: per-instance spike suppression across the shared global toggle.
                PropertyInfo spikes = config.GetType().GetProperty("FerrofluidSpikesEnabled")!;
                MethodInfo apply = managerType.GetMethod("ApplyConfiguration", BindingFlags.Instance | BindingFlags.NonPublic)!;
                float SpikeOf(object? effect) => ((Component)effect!).GetComponent<Renderer>().sharedMaterial.GetFloat("_SpikesEnabled");
                spikes.SetValue(config, true);
                apply.Invoke(manager, new object[] { config });
                float[] on = { SpikeOf(cube), SpikeOf(sphere), SpikeOf(fluidCube), SpikeOf(fluidSphere) };
                AssertTrue(on[0] == 1f && on[1] == 1f && on[2] == 0f && on[3] == 0f, $"global on {string.Join(",", on)}");
                spikes.SetValue(config, false);
                apply.Invoke(manager, new object[] { config });
                AssertTrue(SpikeOf(cube) == 0f && SpikeOf(sphere) == 0f && SpikeOf(fluidCube) == 0f && SpikeOf(fluidSphere) == 0f, "global off clears all");
                spikes.SetValue(config, true);
                apply.Invoke(manager, new object[] { config });
                AssertTrue(SpikeOf(cube) == 1f && SpikeOf(sphere) == 1f && SpikeOf(fluidCube) == 0f && SpikeOf(fluidSphere) == 0f, "global on restores originals only");
                AssertTrue((bool)spikes.GetValue(config)!, "shared config stays true");
                Debug.Log("[FerrofluidFluidObjectsValidation] CASE spike suppression PASS");

                // CASE D: shared controller input drives each extra like its shape counterpart.
                MethodInfo setInput = grabbableType.GetMethod("SetControllerInput", BindingFlags.Instance | BindingFlags.NonPublic)!;
                MethodInfo advance = grabbableType.GetMethod("AdvancePhysics", BindingFlags.Instance | BindingFlags.NonPublic)!;
                foreach (object? effect in effects)
                {
                    object? grabbable = GrabbableOf(effect);
                    if (grabbable == null)
                        continue;
                    setInput.Invoke(grabbable, new object[] { Vector2.right, Vector2.up, Quaternion.identity, Vector3.right });
                    advance.Invoke(grabbable, new object[] { Time.fixedDeltaTime, Time.unscaledTime });
                }

                Physics.Simulate(Time.fixedDeltaTime);
                foreach ((object? original, object? fluid) in new[] { (cube, fluidCube), (sphere, fluidSphere) })
                {
                    Rigidbody originalBody = ((Component)original!).GetComponent<Rigidbody>();
                    Rigidbody fluidBody = ((Component)fluid!).GetComponent<Rigidbody>();
                    float originalV = originalBody.linearVelocity.magnitude;
                    float fluidV = fluidBody.linearVelocity.magnitude;
                    float originalW = originalBody.angularVelocity.magnitude;
                    float fluidW = fluidBody.angularVelocity.magnitude;
                    AssertTrue(!float.IsNaN(fluidV) && !float.IsInfinity(fluidV) && fluidV > 0.001f, $"fluid velocity {fluidV}");
                    AssertTrue(!float.IsNaN(fluidW) && !float.IsInfinity(fluidW) && fluidW > 1e-6f, $"fluid angular {fluidW}");
                    AssertTrue(fluidBody.linearVelocity.x > 0.001f, "force must move the extra in the input direction");
                    AssertTrue(Vector3.Distance(fluidBody.linearVelocity, originalBody.linearVelocity) < 0.005f, "matching shape linear velocity");
                    AssertTrue(Vector3.Distance(fluidBody.angularVelocity, originalBody.angularVelocity) < 0.005f, "matching shape angular velocity");
                    Debug.Log($"[FerrofluidFluidObjectsValidation] input pair v={originalV:F4}/{fluidV:F4} w={originalW:F4}/{fluidW:F4}");
                }

                Debug.Log("[FerrofluidFluidObjectsValidation] CASE input delivery PASS");

                ValidateCubeFaceDamping(plugin, config, manager, effects);

                // CASE E: independent toggles and lifecycle cleanup.
                setFluidCube.Invoke(null, new object[] { false });
                AssertTrue(Effect("_fluidCube").GetValue(manager) == null, "fluid cube disables alone");
                AssertTrue(Effect("_sphere").GetValue(manager) == sphere && Effect("_fluidSphere").GetValue(manager) == fluidSphere, "others survive fluid cube off");
                setFluidSphere.Invoke(null, new object[] { false });
                AssertTrue(Effect("_fluidSphere").GetValue(manager) == null, "fluid sphere disables alone");
                AssertTrue(Effect("_cube").GetValue(manager) == cube && Effect("_sphere").GetValue(manager) == sphere, "originals survive both extras off");
                setFluidCube.Invoke(null, new object[] { true });
                setFluidSphere.Invoke(null, new object[] { true });
                object? newFluidCube = Effect("_fluidCube").GetValue(manager);
                AssertTrue(newFluidCube != null && newFluidCube != fluidCube, "replacement is a new instance");
                setFluidCube.Invoke(null, new object[] { true });
                AssertTrue(Effect("_fluidCube").GetValue(manager) == newFluidCube, "re-enable must not duplicate");
                setCube.Invoke(null, new object[] { false });
                setSphere.Invoke(null, new object[] { false });
                AssertTrue(Effect("_cube").GetValue(manager) == null && Effect("_sphere").GetValue(manager) == null, "originals off");
                AssertTrue(Effect("_fluidCube").GetValue(manager) != null && Effect("_fluidSphere").GetValue(manager) != null, "fluids survive without originals");
                Debug.Log("[FerrofluidFluidObjectsValidation] CASE toggle independence PASS");

                setCube.Invoke(null, new object[] { true });
                setSphere.Invoke(null, new object[] { true });
                foreach (string field in new[] { "_cube", "_sphere", "_fluidCube", "_fluidSphere" })
                {
                    Component effect = (Component)Effect(field).GetValue(manager)!;
                    ownedRoots.Add(effect.gameObject);
                    ownedMaterials.Add(effect.GetComponent<Renderer>().sharedMaterial);
                }

                RenderTexture.active = previousTarget;
                managerObject.SetActive(false);
                foreach (string field in new[] { "_cube", "_sphere", "_fluidCube", "_fluidSphere" })
                    AssertTrue(Effect(field).GetValue(manager) == null, $"{field} must clear on disable");

                foreach (GameObject root in ownedRoots)
                    AssertTrue(root == null || !root.activeInHierarchy, "disabled roots must stop immediately");

                yield return null;
                yield return null;
                foreach (GameObject root in ownedRoots)
                    AssertTrue(root == null, "owned roots must be destroyed with the manager");

                foreach (Material material in ownedMaterials)
                    AssertTrue(material == null, "owned surface materials must be destroyed with their roots");

                Debug.Log("[FerrofluidFluidObjectsValidation] CASE manager cleanup PASS");
            }
            finally
            {
                RenderTexture.active = previousTarget;
                managerObject.SetActive(false);
                Object.Destroy(managerObject);
                Object.Destroy(anchor);
                Physics.simulationMode = previousMode;
                Time.fixedDeltaTime = previousDelta;
                for (int index = 0; index < staticNames.Length; index++)
                    envType.GetField(staticNames[index], BindingFlags.Static | BindingFlags.NonPublic)!.SetValue(null, captured[index]);
            }

            yield return null;
            Debug.Log("[FerrofluidFluidObjectsValidation] PASS: placement, hover, spikes, input, toggles, cleanup verified.");
        }

        // Isolated density-only resource, resolution-resize, and GPU-parity checks on bare
        // runtimes; no manager or contact-physics setup is involved.
        private static class PerformanceValidation
        {
            private const string DensityOnlyKeyword = "FERROFLUID_DENSITY_ONLY";

            private static void RunRuntime()
            {
                var failures = new List<string>();
                foreach (string shapeName in new[] { "RoundedCube", "Sphere" })
                {
                    object config = FerrofluidValidationRuntime.CreateConfig();
                    using var fluid = new FerrofluidValidationRuntime(shapeName, config, spikesAllowed: false);
                    using var ferro = new FerrofluidValidationRuntime(shapeName, config);
                    ValidateResources(shapeName, fluid, ferro, failures);
                    ValidateGeometryAndHeightMap(shapeName, config, fluid, ferro, failures);
                    ValidateCandidateParity(shapeName, "ferro", ferro, failures);
                    ValidateAnalyticFluidSpin(shapeName, fluid, failures);
                    ValidateCameraBounds(shapeName, config, fluid, failures);
                    ValidateMeshLod(shapeName, config, fluid, failures);
                    ValidateFluidMeshCache(shapeName, fluid, failures);
                    FerrofluidSurfaceNormalCacheValidation.ValidateAdaptiveBakes(shapeName, ferro, config, failures);
                }

                ValidateSpherePerturbationStability(failures);
                ValidateBarrierThresholdContinuity(failures);

                if (failures.Count != 0)
                    throw new Exception($"[FerrofluidPerformanceValidation] {string.Join("; ", failures)}");

                Debug.Log("[FerrofluidPerformanceValidation] PASS: density-only resources, resolution resize, height-map parity, camera bounds, mesh LOD, and mesh and surface cache bakes verified.");
            }

            // Strong impacts and frame hitches must not leave the sphere locked in a permanent
            // oscillation: after settling, every site has to come to rest instead of bouncing
            // between its neighbors every substep.
            private static void ValidateSpherePerturbationStability(List<string> failures)
            {
                foreach (string shapeName in new[] { "Sphere", "RoundedCube" })
                {
                    using (var runtime = new FerrofluidValidationRuntime(shapeName, FerrofluidValidationRuntime.CreateConfig()))
                    {
                        PerturbCluster(runtime, 12, 13, 20f);
                        PerturbCluster(runtime, 80, 81, 20f);
                        AdvanceQuiet(runtime, 180, 1f / 120f);
                        (float maxSpeed, float maxForce) = MeasurePeak(runtime);
                        if (maxSpeed > 0.1f || maxForce > 10f)
                            failures.Add($"{shapeName} impact stability: sites keep oscillating after a strong impact (maxSpeed={maxSpeed:F3}, maxForce={maxForce:F1}).");
                    }

                    using (var runtime = new FerrofluidValidationRuntime(shapeName, FerrofluidValidationRuntime.CreateConfig()))
                    {
                        PerturbCluster(runtime, 12, 13, 50f);
                        PerturbCluster(runtime, 80, 81, 50f);
                        AdvanceQuiet(runtime, 180, 1f / 120f);
                        (float maxSpeed, float maxForce) = MeasurePeak(runtime);
                        if (maxSpeed > 0.1f || maxForce > 10f)
                            failures.Add($"{shapeName} extreme impact stability: sites keep oscillating after an extreme impact (maxSpeed={maxSpeed:F3}, maxForce={maxForce:F1}).");
                    }
                }

                using (var runtime = new FerrofluidValidationRuntime("Sphere", FerrofluidValidationRuntime.CreateConfig()))
                {
                    var surfaceMaterial = (Material)runtime.Get("_surfaceMaterial");
                    var simulationMaterial = (Material)runtime.Get("_simulationMaterial");
                    surfaceMaterial.SetVector("_MagneticFieldPosition", new Vector3(0f, 0.5f, 0f));
                    surfaceMaterial.SetFloat("_MagneticFieldStrength", 0.95f);
                    simulationMaterial.SetVector("_PrimitiveMagnetPosition", new Vector3(0f, 0.5f, 0f));
                    simulationMaterial.SetFloat("_PointerStrength", 0.95f);
                    AdvanceQuiet(runtime, 30, 1f / 120f);
                    runtime.Invoke("AdvancePrimitiveSimulation", 0.05f);
                    surfaceMaterial.SetFloat("_MagneticFieldStrength", 0f);
                    simulationMaterial.SetFloat("_PointerStrength", 0f);
                    AdvanceQuiet(runtime, 180, 1f / 120f);
                    (float maxSpeed, float maxForce) = MeasurePeak(runtime);
                    if (maxSpeed > 0.1f || maxForce > 10f)
                        failures.Add($"Sphere hitch stability: sites keep oscillating after a 50 ms hitch during magnet pull (maxSpeed={maxSpeed:F3}, maxForce={maxForce:F1}).");
                }
            }

            // A site resting a hair past _PrimitiveHomeSoftRange must step smoothly: the
            // barrier-spring integrator must not let float32 cancellation in its 1/extraElasticity
            // form teleport it sideways on a single 8.33 ms frame.
            private static void ValidateBarrierThresholdContinuity(List<string> failures)
            {
                int[] sites = { 40, 60, 90, 120, 150, 200 };
                float[] displacements = { 0.08003f, 0.08005f, 0.08008f, 0.08012f, 0.0802f, 0.04f };
                foreach (string shapeName in new[] { "Sphere", "RoundedCube" })
                {
                    // Compression resolves real overlaps in a single step; disable it so the
                    // measured displacement comes only from the barrier-spring integrator.
                    object config = FerrofluidValidationRuntime.CreateConfig();
                    FerrofluidValidationRuntime.SetConfig(config, "FerrofluidSphereCompressionStrength", 0f);
                    using var runtime = new FerrofluidValidationRuntime(shapeName, config);
                    Color[] states = FerrofluidValidationRuntime.Read((Texture)runtime.Get("_currentState"));
                    Color[] homes = FerrofluidValidationRuntime.Read((Texture)runtime.Get("_restSurface"));

                    // Measure the local chart -> surface Jacobian at a probe site so each
                    // displacement lands at its exact physical distance past the soft range.
                    float chartProbe = 0.05f;
                    Color probe = states[sites[0]];
                    states[sites[0]] = new Color(probe.r + chartProbe, probe.g, 0f, 0f);
                    runtime.WriteState(states);
                    RefreshSiteSurface(runtime);
                    Color[] measured = FerrofluidValidationRuntime.Read((Texture)runtime.Get("_siteSurface"));
                    float chartScale = Vector3.Distance(
                        new Vector3(measured[sites[0]].r, measured[sites[0]].g, measured[sites[0]].b),
                        new Vector3(homes[sites[0]].r, homes[sites[0]].g, homes[sites[0]].b)) / chartProbe;
                    if (chartScale < 0.0001f)
                    {
                        failures.Add($"{shapeName} barrier continuity: site surface did not respond to a chart displacement.");
                        continue;
                    }

                    var simulationMaterial = (Material)runtime.Get("_simulationMaterial");
                    for (int index = 0; index < sites.Length; index++)
                    {
                        int site = sites[index];
                        Color home = homes[site];
                        Color original = states[site];
                        float target = displacements[index];

                        // Try each chart axis direction and keep the displacement that lands
                        // closest to the target without crossing a chart fold.
                        float bestError = float.MaxValue;
                        Color bestState = original;
                        float bestMoved = 0f;
                        Vector2 bestDirection = Vector2.zero;
                        foreach ((float dx, float dy) in new[] { (1f, 0f), (-1f, 0f), (0f, 1f), (0f, -1f) })
                        {
                            states[site] = new Color(original.r + (dx * target / chartScale), original.g + (dy * target / chartScale), 0.05f, 0f);
                            runtime.WriteState(states);
                            RefreshSiteSurface(runtime);
                            Color[] probed = FerrofluidValidationRuntime.Read((Texture)runtime.Get("_siteSurface"));
                            float moved = Vector3.Distance(
                                new Vector3(probed[site].r, probed[site].g, probed[site].b),
                                new Vector3(home.r, home.g, home.b));
                            float error = Mathf.Abs(moved - target);
                            if (error < bestError)
                            {
                                bestError = error;
                                bestState = states[site];
                                bestMoved = moved;
                                bestDirection = new Vector2(dx, dy);
                            }
                        }

                        // Refine once along the winning direction: the local Jacobian is linear,
                        // so scaling by target/landed lands within a few tenths of a millimeter.
                        for (int refine = 0; refine < 3 && bestMoved > 0.0001f; refine++)
                        {
                            float scale = target / bestMoved;
                            states[site] = new Color(original.r + (bestDirection.x * target * scale / chartScale), original.g + (bestDirection.y * target * scale / chartScale), 0.05f, 0f);
                            runtime.WriteState(states);
                            RefreshSiteSurface(runtime);
                            Color[] probed = FerrofluidValidationRuntime.Read((Texture)runtime.Get("_siteSurface"));
                            float moved = Vector3.Distance(
                                new Vector3(probed[site].r, probed[site].g, probed[site].b),
                                new Vector3(home.r, home.g, home.b));
                            float error = Mathf.Abs(moved - target);
                            if (error >= bestError)
                                break;

                            bestError = error;
                            bestState = states[site];
                            bestMoved = moved;
                        }

                        states[site] = bestState;
                        if (index == 0)
                        {
                            simulationMaterial.SetVector("_PrimitiveMagnetPosition", new Vector4(home.r, home.g + 0.15f, home.b));
                            simulationMaterial.SetFloat("_PointerStrength", 0.95f);
                        }
                    }

                    runtime.WriteState(states);

                    // Absorb the first-step frame/motion initialization before measuring.
                    runtime.Invoke("SetPrimitiveMotion", Vector3.zero, Vector3.zero);
                    for (int warmup = 0; warmup < 3; warmup++)
                        runtime.Invoke("AdvancePrimitiveSimulation", 1f / 120f);

                    // Re-apply the calibrated perturbation so the measured step starts at the
                    // exact soft-range displacement with the authored small velocity.
                    runtime.WriteState(states);
                    RefreshSiteSurface(runtime);
                    Color[] before = FerrofluidValidationRuntime.Read((Texture)runtime.Get("_siteSurface"));
                    runtime.Invoke("AdvancePrimitiveSimulation", 1f / 120f);
                    Color[] after = FerrofluidValidationRuntime.Read((Texture)runtime.Get("_siteSurface"));
                    Color[] afterState = FerrofluidValidationRuntime.Read((Texture)runtime.Get("_currentState"));
                    Color[] afterForce = FerrofluidValidationRuntime.Read((Texture)runtime.Get("_force"));
                    RefreshSiteSurface(runtime);
                    Color[] reproj = FerrofluidValidationRuntime.Read((Texture)runtime.Get("_siteSurface"));
                    Color[] densityPressure = FerrofluidValidationRuntime.Read((Texture)runtime.Get("_densityPressure"));
                    for (int index = 0; index < sites.Length; index++)
                    {
                        int site = sites[index];
                        float stepDistance = Vector3.Distance(
                            new Vector3(before[site].r, before[site].g, before[site].b),
                            new Vector3(after[site].r, after[site].g, after[site].b));
                        float reprojDelta = Vector3.Distance(
                            new Vector3(after[site].r, after[site].g, after[site].b),
                            new Vector3(reproj[site].r, reproj[site].g, reproj[site].b));
                        float chartVelocity = new Vector2(afterState[site].b, afterState[site].a).magnitude;
                        float force = new Vector2(afterForce[site].r, afterForce[site].g).magnitude;
                        if (!float.IsFinite(stepDistance) || stepDistance > 0.005f)
                            failures.Add($"{shapeName} barrier continuity: site {site} at soft-range threshold ({displacements[index]:F5} m) warped {stepDistance:F4} m in one 8.33 ms step (chartV={chartVelocity:F3}, force={force:F1}, density={densityPressure[site].r:F3}, state=({afterState[site].r:F4},{afterState[site].g:F4}), reprojDelta={reprojDelta:F4}).");
                    }
                }
            }

            private static void RefreshSiteSurface(FerrofluidValidationRuntime runtime)
            {
                runtime.Set("_siteKinematicsFresh", false);
                runtime.Invoke("RenderSiteKinematics");
            }

            private static void PerturbCluster(FerrofluidValidationRuntime runtime, int lowIndex, int highIndex, float speed)
            {
                Color[] pixels = FerrofluidValidationRuntime.Read((Texture)runtime.Get("_currentState"));
                Color anchor = pixels[highIndex];
                pixels[lowIndex] = new Color(anchor.r + 0.03f, anchor.g, speed, 0f);
                pixels[highIndex] = new Color(anchor.r, anchor.g, -speed, 0f);
                runtime.WriteState(pixels);
            }

            private static void AdvanceQuiet(FerrofluidValidationRuntime runtime, int frames, float elapsed)
            {
                runtime.Invoke("SetPrimitiveMotion", Vector3.zero, Vector3.zero);
                for (int frame = 0; frame < frames; frame++)
                    runtime.Invoke("AdvancePrimitiveSimulation", elapsed);
            }

            private static (float MaxSpeed, float MaxForce) MeasurePeak(FerrofluidValidationRuntime runtime)
            {
                Color[] states = FerrofluidValidationRuntime.Read((Texture)runtime.Get("_currentState"));
                Color[] forces = FerrofluidValidationRuntime.Read((Texture)runtime.Get("_force"));
                float maxSpeed = 0f;
                float maxForce = 0f;
                for (int index = 0; index < runtime.Count; index++)
                {
                    maxSpeed = Mathf.Max(maxSpeed, new Vector2(states[index].b, states[index].a).magnitude);
                    maxForce = Mathf.Max(maxForce, new Vector2(forces[index].r, forces[index].g).magnitude);
                }

                return (maxSpeed, maxForce);
            }

            private static void ValidateFluidMeshCache(string shapeName, FerrofluidValidationRuntime fluid, List<string> failures)
            {
                const string meshCacheKeyword = "FERROFLUID_MESH_POSITIONS";
                if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Direct3D11)
                    return;

                var surface = (Material)fluid.Get("_surfaceMaterial");
                var renderer = (MeshRenderer)fluid.Get("_renderer");
                renderer.transform.SetPositionAndRotation(new Vector3(-0.2f, 0.6f, 1.2f), Quaternion.Euler(22f, 31f, -16f));

                const int resolution = 448;
                var queries = new Vector2[41];
                var indices = new int[queries.Length];
                int side = resolution + 1;
                for (int sample = 0; sample < queries.Length; sample++)
                {
                    int x = sample * 103 % side;
                    int y = sample * 71 % side;
                    queries[sample] = new Vector2((float)x / resolution, (float)y / resolution);
                    indices[sample] = x + y * side;
                }

                surface.SetFloat("_BulgeFieldStrength", 0f);
                Color[] neutralPositions = FerrofluidSurfaceProbe.Sample(surface, queries, 0, renderer.localToWorldMatrix);
                surface.SetFloat("_BulgeFieldStrength", 0.62f);
                surface.SetFloat("_BulgeAmplification", 1f);
                surface.SetFloat("_BulgeHeight", 0.1f);
                surface.SetVector("_MagneticFieldPosition", renderer.transform.TransformPoint(new Vector3(0.14f, 0.08f, -0.55f)));
                fluid.Invoke("PrepareMeshPositions");
                if (!surface.IsKeywordEnabled(meshCacheKeyword)
                    || fluid.Get("_meshPositionTexture") is not RenderTexture positions
                    || fluid.Get("_meshNormalTexture") is not RenderTexture normals)
                {
                    failures.Add($"{shapeName} fluid: the close mesh must cache its positions and shading inputs.");
                    return;
                }

                Color[] expectedPositions = FerrofluidSurfaceProbe.Sample(surface, queries, 0, renderer.localToWorldMatrix);
                Color[] expectedNormals = FerrofluidSurfaceProbe.Sample(surface, queries, 1, renderer.localToWorldMatrix);
                Color[] cachedPositions = FerrofluidValidationRuntime.Read(positions);
                Color[] cachedNormals = FerrofluidValidationRuntime.Read(normals);
                Matrix4x4 worldToLocal = renderer.worldToLocalMatrix;
                Bounds sampledSurface = new(worldToLocal.MultiplyPoint3x4((Vector4)expectedPositions[0]), Vector3.zero);
                foreach (Color position in expectedPositions)
                    sampledSurface.Encapsulate(worldToLocal.MultiplyPoint3x4((Vector4)position));
                if (sampledSurface.size.x < 0.5f || sampledSurface.size.y < 0.5f || sampledSurface.size.z < 0.5f)
                    failures.Add($"{shapeName} fluid: the probe must sample the full three-dimensional surface.");

                float maximumBulge = 0f;
                for (int sample = 0; sample < queries.Length; sample++)
                {
                    maximumBulge = Mathf.Max(maximumBulge, Vector4.Distance(expectedPositions[sample], neutralPositions[sample]));
                    int index = indices[sample];
                    float positionError = Vector4.Distance(expectedPositions[sample], cachedPositions[index]);
                    float normalError = Vector4.Distance(expectedNormals[sample], cachedNormals[index]);
                    if (!float.IsFinite(positionError) || positionError > 0.000002f
                        || !float.IsFinite(normalError) || normalError > 0.00002f)
                    {
                        failures.Add($"{shapeName} fluid: cached grid sample at {queries[sample]} differs from direct vertex shading.");
                        break;
                    }
                }
                if (maximumBulge < 0.005f)
                    failures.Add($"{shapeName} fluid: the magnet must visibly deform the surface in sampled positions.");

                fluid.Invoke("UpdatePrimitiveMeshLod", 0.05f);
                fluid.Invoke("PrepareMeshPositions");
                if (surface.IsKeywordEnabled(meshCacheKeyword))
                    failures.Add($"{shapeName} fluid: small meshes must use direct displacement.");

                fluid.Invoke("UpdatePrimitiveMeshLod", 0.75f);
                fluid.Invoke("PrepareMeshPositions");
                if (!surface.IsKeywordEnabled(meshCacheKeyword) || !ReferenceEquals(fluid.Get("_meshNormalTexture"), normals))
                    failures.Add($"{shapeName} fluid: zooming back in must reuse the same cache textures.");

                fluid.Invoke("ReleaseMeshPositions");
                if (surface.IsKeywordEnabled(meshCacheKeyword) || positions.IsCreated() || normals.IsCreated())
                    failures.Add($"{shapeName} fluid: releasing the mesh cache must free both targets and disable the shader variant.");
            }

            private static void ValidateMeshLod(string shapeName, object config, FerrofluidValidationRuntime fluid, List<string> failures)
            {
                config.GetType().GetProperty("FluidMeshResolution")!.SetValue(config, 448);
                fluid.Apply(config);
                fluid.Invoke("SetPrimitiveMeshLodEnabled", true);
                var filter = ((MeshRenderer)fluid.Get("_renderer")).GetComponent<MeshFilter>();
                Mesh fullMesh = filter.sharedMesh;
                fluid.Invoke("UpdatePrimitiveMeshLod", 0.30f);
                if (filter.sharedMesh.vertexCount != 385 * 385)
                    failures.Add($"{shapeName} fluid: shrinking on screen must select the 384-quad mesh.");

                fluid.Invoke("UpdatePrimitiveMeshLod", 0.133f);
                if (filter.sharedMesh.vertexCount != 321 * 321)
                    failures.Add($"{shapeName} fluid: the menu viewing distance must select the 320-quad mesh.");

                FerrofluidValidationRuntime.SetConfig(config, "FluidMeshScreenScale", 0.5f);
                fluid.Apply(config);
                fluid.Invoke("UpdatePrimitiveMeshLod", 0.133f);
                if (filter.sharedMesh.vertexCount != 193 * 193)
                    failures.Add($"{shapeName} fluid: lowering screen scale must select the 192-quad mesh at the same apparent height.");

                FerrofluidValidationRuntime.SetConfig(config, "FluidMeshScreenScale", 2f);
                fluid.Apply(config);
                fluid.Invoke("UpdatePrimitiveMeshLod", 0.30f);
                if (!ReferenceEquals(filter.sharedMesh, fullMesh))
                    failures.Add($"{shapeName} fluid: raising screen scale must restore the original mesh.");

                FerrofluidValidationRuntime.SetConfig(config, "FluidMeshScreenScale", 1f);
                fluid.Apply(config);
            }

            private struct CandidateTile
            {
                public uint Ids01;
                public uint Ids23;
                public uint Ids45;
                public uint Ids67;
                public uint Ids89;
                public uint Ids1011;
                public uint Ids1213;
                public uint Ids1415;
                public float BoundX;
                public float BoundY;
            }

            // The compute candidate search must reproduce the raster PRIMITIVE_CANDIDATE_TILES
            // output exactly: all 16 ascending IDs plus the rank-17 distance bound per tile.
            private static void ValidateCandidateParity(string shapeName, string label, FerrofluidValidationRuntime runtime, List<string> failures)
            {
                if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Direct3D11)
                    return;
                if (runtime.Get("_primitiveCandidateBuffer") is not ComputeBuffer buffer)
                {
                    failures.Add($"{shapeName} {label}: the compute candidate buffer must exist on a compute-capable device.");
                    return;
                }

                Material simulation = (Material)runtime.Get("_simulationMaterial");
                runtime.Invoke("RenderHeightMap", 16f);
                int size = (int)Mathf.Sqrt(buffer.count);
                CandidateTile[] tiles = new CandidateTile[buffer.count];
                buffer.GetData(tiles);

                RenderTexture[] references = new RenderTexture[5];
                CommandBuffer? commands = null;
                try
                {
                    RenderTargetIdentifier[] targets = new RenderTargetIdentifier[5];
                    for (int index = 0; index < references.Length; index++)
                    {
                        references[index] = new RenderTexture(size, size, 0, RenderTextureFormat.ARGBFloat)
                        {
                            filterMode = FilterMode.Point,
                            wrapMode = TextureWrapMode.Clamp,
                        };
                        references[index].Create();
                        targets[index] = (RenderTargetIdentifier)references[index];
                    }

                    commands = new CommandBuffer { name = "Candidate parity reference" };
                    commands.SetRenderTarget(targets, BuiltinRenderTextureType.None);
                    commands.DrawProcedural(
                        Matrix4x4.identity,
                        simulation,
                        simulation.FindPass("PRIMITIVE_CANDIDATE_TILES"),
                        MeshTopology.Triangles,
                        3);
                    Graphics.ExecuteCommandBuffer(commands);
                }
                finally
                {
                    commands?.Release();
                }

                Color[][] referencePixels = new Color[5][];
                for (int index = 0; index < references.Length; index++)
                {
                    referencePixels[index] = FerrofluidValidationRuntime.Read(references[index]);
                    references[index].Release();
                    Object.DestroyImmediate(references[index]);
                }

                int mismatches = 0;
                float maxBoundDelta = 0f;
                int firstMismatch = -1;
                for (int tile = 0; tile < tiles.Length; tile++)
                {
                    CandidateTile actual = tiles[tile];
                    uint[] packed =
                    {
                        actual.Ids01, actual.Ids23, actual.Ids45, actual.Ids67,
                        actual.Ids89, actual.Ids1011, actual.Ids1213, actual.Ids1415,
                    };
                    bool mismatch = false;
                    for (int rank = 0; rank < 16; rank++)
                    {
                        int expected = (int)Mathf.Round(referencePixels[rank / 4][tile][rank % 4]);
                        uint packedId = (packed[rank / 2] >> ((rank % 2) * 16)) & 0xFFFFu;
                        int id = packedId == 0xFFFFu ? -1 : (int)packedId;
                        if (id != expected)
                        {
                            mismatch = true;
                            break;
                        }
                    }

                    float boundDelta = Mathf.Abs(referencePixels[4][tile].r - actual.BoundX)
                        + Mathf.Abs(referencePixels[4][tile].g - actual.BoundY);
                    if (boundDelta > maxBoundDelta)
                        maxBoundDelta = boundDelta;
                    if (boundDelta > 0.0001f)
                        mismatch = true;
                    if (mismatch)
                    {
                        mismatches++;
                        if (firstMismatch < 0)
                            firstMismatch = tile;
                    }
                }

                if (mismatches != 0)
                {
                    CandidateTile first = tiles[firstMismatch];
                    var expectedIds = new List<int>();
                    for (int rank = 0; rank < 16; rank++)
                        expectedIds.Add((int)Mathf.Round(referencePixels[rank / 4][firstMismatch][rank % 4]));
                    failures.Add($"{shapeName} {label}: compute candidates diverge from raster tiles in {mismatches}/{tiles.Length} tiles (maxBoundDelta={maxBoundDelta:F6}, firstTile={firstMismatch}, " +
                        $"actual=({first.Ids01:X8},{first.Ids23:X8},{first.Ids45:X8},{first.Ids67:X8},{first.Ids89:X8},{first.Ids1011:X8},{first.Ids1213:X8},{first.Ids1415:X8},b={first.BoundX:F4}/{first.BoundY:F4}), " +
                        $"expected=({string.Join(",", expectedIds)},b={referencePixels[4][firstMismatch].r:F4}/{referencePixels[4][firstMismatch].g:F4})).");
                }
            }

            private static void ValidateCameraBounds(string shapeName, object config, FerrofluidValidationRuntime fluid, List<string> failures)
            {
                fluid.Invoke("EnableCameraPresentation");
                var renderer = (MeshRenderer)fluid.Get("_renderer");
                var cameraObject = new GameObject("Fluid frustum test");
                try
                {
                    Camera camera = cameraObject.AddComponent<Camera>();
                    camera.enabled = false;
                    Plane[] planes = GeometryUtility.CalculateFrustumPlanes(camera);
                    renderer.transform.localScale = Vector3.one * 0.55f;
                    renderer.transform.position = Vector3.back * 4f;
                    if (GeometryUtility.TestPlanesAABB(planes, renderer.bounds))
                        failures.Add($"{shapeName} fluid: a toy fully behind the camera must be culled.");

                    config.GetType().GetProperty("FluidMeshResolution")!.SetValue(config, 224);
                    fluid.Apply(config);
                    if (GeometryUtility.TestPlanesAABB(planes, renderer.bounds))
                        failures.Add($"{shapeName} fluid: resizing the mesh must retain cullable bounds.");

                    renderer.transform.position = Vector3.forward * 4f;
                    if (!GeometryUtility.TestPlanesAABB(planes, renderer.bounds) || !renderer.bounds.Contains(renderer.transform.position))
                        failures.Add($"{shapeName} fluid: the front-facing toy and its center must be inside the visible bounds.");
                    if (fluid.Get("_surfaceNormalCache") != null || fluid.Get("_meshPositionTexture") != null)
                        failures.Add($"{shapeName} fluid: camera presentation must preserve the density-only resource path.");
                }
                finally
                {
                    Object.DestroyImmediate(cameraObject);
                }
            }

            private static void ValidateResources(string shapeName, FerrofluidValidationRuntime fluid, FerrofluidValidationRuntime ferro, List<string> failures)
            {
                Material fluidSurface = (Material)fluid.Get("_surfaceMaterial");
                if (!fluidSurface.IsKeywordEnabled(DensityOnlyKeyword))
                    failures.Add($"{shapeName} fluid: surface density-only keyword must be enabled.");
                foreach (string field in new[]
                {
                    "_simulationMaterial", "_stateA", "_stateB", "_currentState", "_densityPressure",
                    "_force", "_heightMap", "_coarseCandidates", "_restPositionTexture", "_siteSurface",
                    "_restSurface", "_siteBulge", "_springCurrent", "_siteDeformation", "_neighborSlabs",
                    "_primitiveCandidateBuffer", "_surfaceDisplacementBounds",
                })
                {
                    if (fluid.Get(field) != null)
                        failures.Add($"{shapeName} fluid: {field} must stay unallocated.");
                }

                Material ferroSurface = (Material)ferro.Get("_surfaceMaterial");
                Material ferroSimulation = (Material)ferro.Get("_simulationMaterial");
                if (ferroSurface.IsKeywordEnabled(DensityOnlyKeyword))
                    failures.Add($"{shapeName} ferro: surface density-only keyword must stay disabled.");
                if (ferroSimulation == null)
                    failures.Add($"{shapeName} ferro: _simulationMaterial must exist.");
                foreach (string field in new[] { "_springCurrent", "_siteDeformation", "_siteBulge", "_heightMap" })
                {
                    if (ferro.Get(field) is not RenderTexture)
                        failures.Add($"{shapeName} ferro: {field} must exist.");
                }
            }

            private static void ValidateGeometryAndHeightMap(string shapeName, object config, FerrofluidValidationRuntime fluid, FerrofluidValidationRuntime ferro, List<string> failures)
            {
                const int defaultResolution = 448;
                int defaultVertices = (defaultResolution + 1) * (defaultResolution + 1);
                Mesh fluidMesh = (Mesh)fluid.Get("_surfaceMesh");
                Mesh ferroMesh = (Mesh)ferro.Get("_surfaceMesh");
                MeshFilter fluidFilter = ((MeshRenderer)fluid.Get("_renderer")).GetComponent<MeshFilter>();
                MeshFilter ferroFilter = ((MeshRenderer)ferro.Get("_renderer")).GetComponent<MeshFilter>();
                if (!ReferenceEquals(fluidMesh, fluidFilter.sharedMesh))
                    failures.Add($"{shapeName} fluid: _surfaceMesh must be the MeshFilter sharedMesh.");
                if (!ReferenceEquals(ferroMesh, ferroFilter.sharedMesh))
                    failures.Add($"{shapeName} ferro: _surfaceMesh must be the MeshFilter sharedMesh.");
                if (fluidMesh.vertexCount != defaultVertices || ferroMesh.vertexCount != defaultVertices)
                    failures.Add($"{shapeName}: default meshes must hold {(defaultResolution + 1)} squared vertices, got {fluidMesh.vertexCount}/{ferroMesh.vertexCount}.");

                CheckMapSize("default", 384, 192);
                if (fluid.Get("_heightMap") != null)
                    failures.Add($"{shapeName} fluid: _heightMap must stay unallocated.");

                Type configType = config.GetType();
                configType.GetProperty("FluidMeshResolution")!.SetValue(config, 224);
                fluid.Apply(config);
                ferro.Apply(config);
                if (!ReferenceEquals(ferroMesh, ferroFilter.sharedMesh))
                    failures.Add($"{shapeName} ferro: Apply must not rebuild the ferro mesh.");
                Mesh resizedMesh = (Mesh)fluid.Get("_surfaceMesh");
                if (resizedMesh.vertexCount != 225 * 225)
                    failures.Add($"{shapeName} fluid: 224 resolution must produce 225 squared vertices, got {resizedMesh.vertexCount}.");
                if (!ReferenceEquals(resizedMesh, fluidFilter.sharedMesh))
                    failures.Add($"{shapeName} fluid: resized mesh must reach the MeshFilter.");
                if (ferroMesh.vertexCount != defaultVertices)
                    failures.Add($"{shapeName} ferro: mesh must not follow the fluid-only resolution.");
                CheckMapSize("queued resize", 384, 192);

                RenderTexture ferroMap = (RenderTexture)ferro.Get("_heightMap");
                Step(fluid);
                if (fluid.Get("_heightMap") != null)
                    failures.Add($"{shapeName} fluid: stepping must not allocate a height map.");
                Step(ferro);
                if (!ReferenceEquals(ferroMap, ferro.Get("_heightMap")))
                    failures.Add($"{shapeName} ferro: step must not resize the ferro height map.");

                configType.GetProperty("FluidMeshResolution")!.SetValue(config, defaultResolution);
                fluid.Apply(config);
                if (((Mesh)fluid.Get("_surfaceMesh")).vertexCount != defaultVertices)
                    failures.Add($"{shapeName} fluid: restored mesh must return to 449 squared vertices.");
                Step(fluid);
                if (fluid.Get("_heightMap") != null)
                    failures.Add($"{shapeName} fluid: restored mesh must not allocate a height map.");
                CheckMapSize("restored", 384, 192);

                void CheckMapSize(string phase, int width, int height)
                {
                    RenderTexture map = (RenderTexture)ferro.Get("_heightMap");
                    if (map.width != width || map.height != height)
                        failures.Add($"{shapeName} ferro: {phase} height map must be {width}×{height}, got {map.width}×{map.height}.");
                }
            }

            // Plain fluid carries no height map; centrifugal spin must thin the spin poles,
            // thicken the equator, conserve volume, and keep the analytic normal accurate.
            private static void ValidateAnalyticFluidSpin(string shapeName, FerrofluidValidationRuntime fluid, List<string> failures)
            {
                var surface = (Material)fluid.Get("_surfaceMaterial");
                var renderer = (MeshRenderer)fluid.Get("_renderer");
                Transform transform = renderer.transform;
                transform.localScale = Vector3.one * 0.55f;
                transform.rotation = Quaternion.identity;
                transform.position = new Vector3(1.7f, 0.9f, -1.3f);
                surface.SetFloat("_BulgeFieldStrength", 0f);
                surface.SetFloat("_BulgeSecondaryFieldStrength", 0f);
                surface.SetVector("_FluidSpinDeformation", Vector4.zero);
                Matrix4x4 objectToWorld = transform.localToWorldMatrix;

                const int side = 9;
                var uvs = new Vector2[side * side];
                for (int y = 0; y < side; y++)
                for (int x = 0; x < side; x++)
                    uvs[y * side + x] = new Vector2((x + 0.5f) / side, (y + 0.5f) / side);

                if (surface.GetVector("_FluidSpinDeformation").w != 0f)
                    failures.Add($"{shapeName} fluid: resting spin deformation must be zero.");

                Color[] baselinePositions = FerrofluidSurfaceProbe.Sample(surface, uvs, 0, objectToWorld);
                Color[] baselineNormals = FerrofluidSurfaceProbe.Sample(surface, uvs, 1, objectToWorld);

                var spinAxis = new Vector3(0f, 1f, 0f);
                fluid.Invoke("SetPrimitiveMotion", Vector3.zero, Vector3.zero);
                fluid.Invoke("SetPrimitiveMotion", Vector3.zero, spinAxis * 20f * 2f * Mathf.PI);
                for (int tick = 0; tick < 60; tick++)
                    fluid.Invoke("AdvancePrimitiveSimulation", 1f / 120f);

                float amplitude = surface.GetVector("_FluidSpinDeformation").w;
                if (amplitude <= 0f)
                    failures.Add($"{shapeName} fluid: sustained spin must raise a nonzero deformation amplitude.");

                Color[] spunPositions = FerrofluidSurfaceProbe.Sample(surface, uvs, 0, objectToWorld);
                Color[] spunNormals = FerrofluidSurfaceProbe.Sample(surface, uvs, 1, objectToWorld);

                float polarMin = float.MaxValue;
                float equatorMax = float.MinValue;
                float displacementSum = 0f;
                int polarCount = 0;
                int equatorCount = 0;
                for (int index = 0; index < uvs.Length; index++)
                {
                    Vector3 baseline = (Vector4)baselinePositions[index];
                    Vector3 baselineNormal = ((Vector4)baselineNormals[index]).normalized;
                    Vector3 spun = (Vector4)spunPositions[index];
                    Vector3 local = transform.InverseTransformPoint(baseline);
                    float axial = Vector3.Dot(local.normalized, spinAxis);
                    float offset = Vector3.Dot(spun - baseline, baselineNormal);
                    displacementSum += offset;
                    if (Mathf.Abs(axial) >= 0.7f)
                    {
                        polarMin = Mathf.Min(polarMin, offset);
                        polarCount++;
                    }
                    else if (Mathf.Abs(axial) <= 0.25f)
                    {
                        equatorMax = Mathf.Max(equatorMax, offset);
                        equatorCount++;
                    }
                }

                if (polarCount == 0 || polarMin > -0.001f)
                    failures.Add($"{shapeName} fluid: spin poles must thin (deepest polar offset {polarMin:F5} over {polarCount} samples).");
                if (equatorCount == 0 || equatorMax < 0.0005f)
                    failures.Add($"{shapeName} fluid: spin equator must thicken (largest equatorial offset {equatorMax:F5} over {equatorCount} samples).");
                float meanOffset = displacementSum / uvs.Length;
                if (Mathf.Abs(meanOffset) > 0.0015f)
                    failures.Add($"{shapeName} fluid: spin deformation must conserve volume (mean normal offset {meanOffset:F5}).");

                // Mid-latitudes carry the steepest spin slope; the analytic normal must match a
                // finite-difference normal of the displaced surface there.
                const float uvStep = 0.002f;
                float worstDot = 1f;
                int checked_ = 0;
                for (int index = 0; index < uvs.Length; index++)
                {
                    Vector3 local = transform.InverseTransformPoint((Vector4)baselinePositions[index]);
                    float axial = Mathf.Abs(Vector3.Dot(local.normalized, spinAxis));
                    if (axial < 0.35f || axial > 0.65f)
                        continue;
                    Vector2 uv = uvs[index];
                    Color[] neighbors = FerrofluidSurfaceProbe.Sample(
                        surface,
                        new[]
                        {
                            uv - new Vector2(uvStep, 0f), uv + new Vector2(uvStep, 0f),
                            uv - new Vector2(0f, uvStep), uv + new Vector2(0f, uvStep),
                        },
                        0,
                        objectToWorld);
                    Vector3 du = ((Vector4)neighbors[1]) - ((Vector4)neighbors[0]);
                    Vector3 dv = ((Vector4)neighbors[3]) - ((Vector4)neighbors[2]);
                    Vector3 finiteNormal = Vector3.Cross(du, dv);
                    if (finiteNormal.sqrMagnitude < 1e-12f)
                        continue;
                    finiteNormal.Normalize();
                    Vector3 shaderNormal = ((Vector4)spunNormals[index]).normalized;
                    float agreement = Mathf.Abs(Vector3.Dot(shaderNormal, finiteNormal));
                    worstDot = Mathf.Min(worstDot, agreement);
                    checked_++;
                }

                if (checked_ == 0 || worstDot < 0.9999f)
                    failures.Add($"{shapeName} fluid: spin surface normals diverge from the displaced geometry (worst dot {worstDot:F6} over {checked_} mid-latitude samples).");

                fluid.Invoke("SetPrimitiveMotion", Vector3.zero, Vector3.zero);
                for (int tick = 0; tick < 120; tick++)
                    fluid.Invoke("AdvancePrimitiveSimulation", 1f / 120f);

                if (surface.GetVector("_FluidSpinDeformation").w != 0f)
                    failures.Add($"{shapeName} fluid: stopping the spin must settle the deformation to zero.");

                Color[] restPositions = FerrofluidSurfaceProbe.Sample(surface, uvs, 0, objectToWorld);
                float restError = 0f;
                for (int index = 0; index < uvs.Length; index++)
                    restError = Mathf.Max(restError, Vector4.Distance(restPositions[index], baselinePositions[index]));
                if (restError > 1e-5f)
                    failures.Add($"{shapeName} fluid: the surface must return to its resting shape after the spin stops (max error {restError:F7}).");

                transform.localScale = Vector3.one;
                transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            }

            private static void Step(FerrofluidValidationRuntime runtime)
            {
                runtime.Invoke("SetPrimitiveMotion", Vector3.zero, Vector3.zero);
                runtime.Invoke("ApplyWorldScaleParameters", 1f);
                runtime.Invoke(
                    "UpdatePrimitiveFrame",
                    1f,
                    Vector3.up,
                    Vector3.up,
                    1f,
                    Vector3.zero,
                    0f,
                    Vector3.zero,
                    Vector3.zero,
                    1f);
                runtime.Invoke("AdvancePrimitiveSimulation", 1f / 60f);
                Material surface = (Material)runtime.Get("_surfaceMaterial");
                if (surface.GetFloat("_BulgeFieldStrength") <= 0f)
                    throw new Exception("performance step must leave a nonzero bulge field");
                if (!ReferenceEquals(surface.GetTexture("_HeightMapTex"), runtime.Get("_heightMap")))
                    throw new Exception("performance step must bind the current height map on the surface material");
            }
        }

        private static void ValidateCubeFaceDamping(Assembly plugin, object config, Component manager, object?[] effects)
        {
            const BindingFlags instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            Type effectType = effects[0]!.GetType();
            PropertyInfo grabbableProperty = effectType.GetProperty("Grabbable", instance)!;
            Type grabbableType = plugin.GetType("ChromaGLS.Settings.FerrofluidGrabbable", true)!;
            MethodInfo applyFace = grabbableType.GetMethod("ApplyCubeFaceSettling", instance)!;
            MethodInfo setInput = grabbableType.GetMethod("SetControllerInput", instance)!;
            FieldInfo incoming = grabbableType.GetField("_incomingYVelocity", instance)!;
            FieldInfo incomingContact = grabbableType.GetField("_incomingFloorContactYVelocity", instance)!;
            FieldInfo faceStrength = grabbableType.GetField("_faceDampingStrength", instance)!;
            PropertyInfo bodyVelocity = grabbableType.GetProperty("BodyVelocity", instance)!;
            FieldInfo shape = grabbableType.GetField("_grabShape", instance)!;
            MethodInfo support = plugin.GetType("ChromaGLS.Settings.FerrofluidGrabPhysics", true)!
                .GetMethod("EvaluateSupportExtent", BindingFlags.Static | BindingFlags.NonPublic)!;
            Collider floor = (Collider)manager.GetType().GetField("_floorCollider", instance)!.GetValue(manager)!;
            Component[] grabbables = new Component[4];
            Rigidbody[] bodies = new Rigidbody[4];
            for (int index = 0; index < effects.Length; index++)
            {
                grabbables[index] = (Component)grabbableProperty.GetValue(effects[index])!;
                bodies[index] = grabbables[index].GetComponent<Rigidbody>();
            }

            Type uiType = plugin.GetType("ChromaGLS.Settings.FerrofluidSettingsUI", true)!;
            Type actionType = typeof(Action<>).MakeGenericType(config.GetType());
            Delegate applyConfiguration = Delegate.CreateDelegate(
                actionType,
                manager,
                manager.GetType().GetMethod("ApplyConfiguration", instance)!);
            object ui = Activator.CreateInstance(
                uiType,
                instance,
                null,
                new object[] { config, applyConfiguration },
                null)!;
            object session = uiType.GetField("_session", instance)!.GetValue(ui)!;
            MethodInfo open = session.GetType().GetMethod("Open", instance)!;
            MethodInfo cancel = session.GetType().GetMethod("Cancel", instance)!;

            void SetSlider(string name, float value) => uiType.GetProperty(name)!.SetValue(ui, value);

            void Prepare(int index, float omega)
            {
                Rigidbody body = bodies[index];
                body.rotation = Quaternion.Euler(0f, 0f, 5f);
                float extent = (float)support.Invoke(
                    null,
                    new[] { shape.GetValue(grabbables[index])!, body.rotation, (object)Vector3.down })!;
                Vector3 position = body.position;
                position.y = floor.bounds.max.y + extent;
                body.position = position;
                body.angularVelocity = Vector3.forward * omega;
                body.linearVelocity = Vector3.right * 0.25f;
                incoming.SetValue(grabbables[index], 0f);
                incomingContact.SetValue(grabbables[index], 0f);
                setInput.Invoke(grabbables[index], new object[] { Vector2.zero, Vector2.zero, Quaternion.identity, Vector3.right });
            }

            Vector3 Apply(int index, float deltaTime = 0.02f, float gap = 0f)
            {
                Vector3 velocity = bodies[index].linearVelocity;
                applyFace.Invoke(grabbables[index], new object[] { gap, deltaTime });
                AssertTrue(
                    Vector3.Distance(velocity, bodies[index].linearVelocity) < 0.000001f,
                    "face damping must not change linear velocity");
                return bodies[index].angularVelocity;
            }

            void CheckCubes(float omega, float expected)
            {
                foreach (int index in new[] { 0, 2 })
                {
                    Prepare(index, omega);
                    Vector3 actual = Apply(index);
                    AssertTrue(
                        Vector3.Distance(actual, Vector3.forward * expected) < 0.0001f,
                        $"cube slot {index} post-contact omega {actual.z:F6}, expected {expected:F6}"
                        + $" strength={(float)faceStrength.GetValue(grabbables[index])!:F3}"
                        + $" bodyV={((Vector3)bodyVelocity.GetValue(grabbables[index])!).magnitude:F3}"
                        + $" contactY={(float)incomingContact.GetValue(grabbables[index])!:F3}"
                        + $" config={config.GetType().GetProperty("FerrofluidCubeFaceDampingStrength")!.GetValue(config):F3}");
                    Debug.Log($"[FerrofluidFluidObjectsValidation] cube damping slot={index} input={omega:F3} output={actual.z:F6} expected={expected:F6}");
                }
            }

            open.Invoke(session, null);
            try
            {
                SetSlider("CubeFaceDampingStrength", 0f);
                CheckCubes(0.5f, 0.5f);
                SetSlider("CubeFaceDampingStrength", 2f);
                CheckCubes(0.5f, 0.5f * Mathf.Exp(-8f * 0.02f));
                CheckCubes(-0.5f, -0.5f);
                SetSlider("CubeFaceDampingExponent", 3f);
                CheckCubes(0.5f, 0.5f * Mathf.Exp(-16f * 0.02f));
                SetSlider("CubeFaceDampingStartAngle", 4f);
                CheckCubes(0.5f, 0.5f);
                cancel.Invoke(session, null);
                CheckCubes(0.5f, 0.5f);
                Debug.Log("[FerrofluidFluidObjectsValidation] CASE live damping sliders and Cancel PASS");

                // The remaining applier checks need live damping; Cancel restored the default of 0.
                config.GetType().GetProperty("FerrofluidCubeFaceDampingStrength")!.SetValue(config, 2f);
                applyConfiguration.DynamicInvoke(config);

                foreach (int index in new[] { 0, 2 })
                {
                    Prepare(index, 0.5f);
                    Vector3 whole = Apply(index, 0.04f);
                    Prepare(index, 0.5f);
                    Apply(index);
                    Vector3 halves = Apply(index);
                    AssertTrue(Vector3.Distance(whole, halves) < 0.00001f, "production applier must be dt invariant");
                    AssertTrue(
                        Vector3.Distance(whole, Vector3.forward * (0.5f * Mathf.Exp(-8f * 0.04f))) < 0.0001f,
                        "production applier must use the exponential retention");

                    Prepare(index, 0.5f);
                    AssertTrue(Vector3.Distance(Apply(index, gap: 0.02f), Vector3.forward * 0.5f) < 0.00001f, "clearance must exclude damping");
                    Prepare(index, 0.5f);
                    incoming.SetValue(grabbables[index], -2f);
                    incomingContact.SetValue(grabbables[index], -2f);
                    AssertTrue(Vector3.Distance(Apply(index), Vector3.forward * 0.5f) < 0.00001f, "fast impact must exclude damping");
                    foreach ((Vector2 force, Vector2 spin) in new[] { (Vector2.right, Vector2.zero), (Vector2.zero, Vector2.up) })
                    {
                        Prepare(index, 0.5f);
                        setInput.Invoke(grabbables[index], new object[] { force, spin, Quaternion.identity, Vector3.right });
                        AssertTrue(Vector3.Distance(Apply(index), Vector3.forward * 0.5f) < 0.00001f, "controller input must exclude damping");
                    }
                }

                foreach (int index in new[] { 1, 3 })
                {
                    Prepare(index, 0.5f);
                    AssertTrue(Vector3.Distance(Apply(index), Vector3.forward * 0.5f) < 0.00001f, "spheres must not receive cube face damping");
                }

                Debug.Log("[FerrofluidFluidObjectsValidation] CASE damping dt invariance and exclusions PASS");
                object originalGrabbable = grabbableProperty.GetValue(effects[0])!;
                try
                {
                    grabbableProperty.SetValue(effects[0], null);
                    effectType.GetMethod("ApplyConfiguration", instance)!.Invoke(effects[0], new[] { config });
                }
                finally
                {
                    grabbableProperty.SetValue(effects[0], originalGrabbable);
                }

                Debug.Log("[FerrofluidFluidObjectsValidation] CASE deferred grabbable configuration PASS");
            }
            finally
            {
                cancel.Invoke(session, null);
                ((IDisposable)ui).Dispose();
                foreach (Component grabbable in grabbables)
                    setInput.Invoke(grabbable, new object[] { Vector2.zero, Vector2.zero, Quaternion.identity, Vector3.right });
            }
        }
    }
}
