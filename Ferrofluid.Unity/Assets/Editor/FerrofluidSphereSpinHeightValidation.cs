using System;
using System.Reflection;
using UnityEngine;

namespace ChromaGLS.FerrofluidBundle
{
    internal static class FerrofluidSphereSpinHeightValidation
    {
        private const float Delta = 1f / 120f;
        private const float MaximumSpin = 30f * 2f * Mathf.PI;
        private const float Diameter = 0.55f;

        public static void Run() => FerrofluidValidationRunner.Run(typeof(FerrofluidSphereSpinHeightValidation));

        private static void RunRuntime()
        {
            object config = FerrofluidValidationRuntime.CreateConfig();
            PropertyInfo passes = config.GetType().GetProperty("SimulationSteps")!;
            passes.SetValue(config, 1);
            using FerrofluidValidationRuntime runtime = new("Sphere", config);
            Transform root = ((Component)runtime.Get("_renderer")).transform;
            root.localScale = Vector3.one * Diameter;
            runtime.Invoke("ApplyWorldScaleParameters", Diameter);

            Vector3 localAxis = new Vector3(-0.91f, -0.34f, 0.23f).normalized;
            Vector3 spinAxis = Vector3.down;
            Quaternion initialRotation = Quaternion.FromToRotation(localAxis, spinAxis);
            root.rotation = initialRotation;
            runtime.Invoke("SetPrimitiveManualHold", true);
            for (int i = 0; i < 60; i++)
                Advance(runtime, Vector3.zero, Vector3.zero, Vector3.zero, Vector3.zero);

            Color[] initial = ReadHeights(runtime);
            HeightTrace rising = new(initial, runtime.Count);
            HeightTrace plateau = new(initial, runtime.Count);
            HeightTrace maximum = new(initial, runtime.Count);
            float idleHeight = rising.Mean;
            float angle = 0f;
            float previousSpin = 0f;
            for (int frame = 1; frame <= 600; frame++)
            {
                float spinFraction = (0.76f * Mathf.Min(frame / 150f, 1f)) + (0.24f * Mathf.Clamp01((frame - 360f) / 90f));
                float spin = MaximumSpin * spinFraction;
                float elapsed = DisplayInterval(frame);
                angle += (previousSpin + spin) * (0.5f * elapsed * Mathf.Rad2Deg);
                root.rotation = Quaternion.AngleAxis(angle, spinAxis) * initialRotation;
                Advance(runtime, Vector3.zero, spinAxis * spin, Vector3.zero, spinAxis * (previousSpin - spin), elapsed);
                Color[] sites = ReadHeights(runtime);
                rising.Sample(sites, elapsed, includeInContinuity: frame <= 150 || (frame > 360 && frame <= 450));
                plateau.Sample(sites, elapsed, includeInContinuity: frame is > 180 and <= 360);
                maximum.Sample(sites, elapsed, includeInContinuity: frame > 480);

                previousSpin = spin;
            }

            float heightBeforeDrop = maximum.Mean;
            runtime.Invoke("SetPrimitiveManualHold", false);
            (HeightTrace falling, HeightTrace floorSpin, int impacts, float finalSpin) = Drop(runtime, root, config.GetType().Assembly, spinAxis, 0.65f);

            Debug.Log($"[Sphere spin height] idle={idleHeight:F3}, rising={rising}, plateau={plateau}, maximum={maximum}, falling={falling}, floor={floorSpin}, impacts={impacts}, final spin={finalSpin / (2f * Mathf.PI):F3} rps");
            Require(heightBeforeDrop > idleHeight + 0.65f, "Full spin must visibly extend the sphere's spikes before release.");
            Require(impacts > 0 && floorSpin.Samples > 100 && finalSpin < MaximumSpin * 0.6f,
                "The drop must bounce and follow the sphere as it slows on the floor.");
            Require(floorSpin.Mean < heightBeforeDrop - 0.25f, "The spinning spikes must gradually shorten as the sphere loses spin on the floor.");
            foreach ((string phase, HeightTrace trace) in new[] { ("spin-up", rising), ("steady spin", plateau), ("max spin", maximum), ("airborne drop", falling), ("after rebound", floorSpin) })
            {
                Require(trace.WorstMeanStep < 0.05f && trace.WorstSiteStep < 0.20f,
                    $"A one-pass sphere jumps in height during {phase}: {trace}");
            }

            Require(plateau.WorstDrop < 0.25f && maximum.WorstDrop < 0.25f,
                $"At a constant spin speed spikes must not repeatedly collapse and regrow: 22.8 rps ({plateau}), 30 rps ({maximum}).");
            Require(rising.WorstDrop < 0.25f, $"The sphere must keep its increasing height trend during spin-up: {rising}");
            Debug.Log("[Sphere spin height] PASS: one-pass spin-up, constant spin, and floor release have continuous tip heights.");

            ValidateObliqueImpact(config);
            ValidateSmallSpinBrake(config);
            ValidateGroundedSpinAndDensity(config);
        }

        private static void ValidateGroundedSpinAndDensity(object config)
        {
            using FerrofluidValidationRuntime runtime = new("Sphere", config);
            Transform root = ((Component)runtime.Get("_renderer")).transform;
            root.localScale = Vector3.one * Diameter;
            root.position = Vector3.up * (Diameter * 0.5f);
            runtime.Invoke("ApplyWorldScaleParameters", Diameter);
            Vector3 axis = new Vector3(-0.008f, -1f, 0.012f).normalized;
            Vector3 localAxis = new Vector3(0.410f, 0.718f, -0.562f).normalized;
            Quaternion initial = Quaternion.FromToRotation(localAxis, axis);
            Vector3 magnet = root.position + new Vector3(-0.143f, 0.189f, 0.211f);
            var surfaceMaterial = (Material)runtime.Get("_surfaceMaterial");
            var simulationMaterial = (Material)runtime.Get("_simulationMaterial");
            surfaceMaterial.SetVector("_MagneticFieldPosition", magnet);
            surfaceMaterial.SetFloat("_MagneticFieldStrength", 0.95f);
            simulationMaterial.SetFloat("_PointerStrength", 0.95f);
            float angle = 0f;
            int[] latitudeBands = new int[5];
            float highest = 0f;
            int worstFrame = 0;
            for (int frame = 0; frame < 1260; frame++)
            {
                float elapsed = DisplayInterval(frame);
                float speed = MaximumSpin * Mathf.Min(1f, (frame + 1) / 100f);
                if (frame > 330)
                    speed = Mathf.Lerp(MaximumSpin, 15.3f * 2f * Mathf.PI, Mathf.Clamp01((frame - 330) / 420f));

                angle += speed * elapsed * Mathf.Rad2Deg;
                root.rotation = Quaternion.AngleAxis(angle, axis) * initial;
                simulationMaterial.SetVector("_PrimitiveMagnetPosition", root.InverseTransformPoint(magnet));
                Advance(runtime, Vector3.zero, axis * speed, Vector3.zero, Vector3.zero, elapsed);
                if (frame is >= 225 and <= 330 && frame % 5 == 0)
                {
                    foreach (Vector3 point in runtime.ReadSitePositions())
                    {
                        float absoluteSineLatitude = Mathf.Abs(Vector3.Dot(point, localAxis)) * 2f;
                        latitudeBands[Mathf.Min(4, (int)(absoluteSineLatitude * 5f))]++;
                    }
                }

                Color[] heights = ReadHeights(runtime);
                for (int i = 0; i < runtime.Count; i++)
                {
                    float height = heights[i].r;
                    if (height > highest || float.IsNaN(height))
                    {
                        highest = height;
                        worstFrame = frame;
                    }
                }
            }

            Debug.Log($"[Sphere spin height] ground spin maximum={highest:F3} at frame {worstFrame}, equal-area latitude bands={string.Join(", ", latitudeBands)}.");
            Require(highest < 4f, $"Ordinary grounded spin must not launch a single tip (scale={highest:F3}).");
            int sampleCount = 0;
            foreach (int band in latitudeBands)
                sampleCount += band;

            Require(latitudeBands[0] > latitudeBands[1] && latitudeBands[1] > latitudeBands[2] &&
                latitudeBands[2] > sampleCount * 0.10f &&
                (latitudeBands[3] + latitudeBands[4]) > sampleCount * 0.015f,
                "Fast spin must keep a dense equator and a gradual, populated shoulder towards the poles.");
            Debug.Log("[Sphere spin height] PASS: grounded spin keeps tip heights bounded and has a populated latitude gradient.");
        }

        private static void ValidateObliqueImpact(object config)
        {
            using FerrofluidValidationRuntime runtime = new("Sphere", config);
            Transform root = ((Component)runtime.Get("_renderer")).transform;
            root.localScale = Vector3.one * Diameter;
            runtime.Invoke("ApplyWorldScaleParameters", Diameter);
            Vector3 axis = new Vector3(0.5f, -0.86f, 0.12f).normalized;
            Quaternion initial = Quaternion.FromToRotation(new Vector3(-0.91f, -0.34f, 0.23f).normalized, axis);
            float angle = 0f;
            for (int frame = 0; frame < 240; frame++)
            {
                float elapsed = DisplayInterval(frame);
                float spin = MaximumSpin * Mathf.Min(1f, (frame + 1) / 100f);
                angle += spin * elapsed * Mathf.Rad2Deg;
                root.rotation = Quaternion.AngleAxis(angle, axis) * initial;
                Advance(runtime, Vector3.zero, axis * spin, Vector3.zero, Vector3.zero, elapsed);
            }

            var (_, _, impacts, _) = Drop(runtime, root, config.GetType().Assembly, axis, 1.1f, checkImpactHeights: true);
            Require(impacts > 0, "The obliquely spinning sphere must bounce off the test floor.");
        }

        private static void ValidateSmallSpinBrake(object config)
        {
            using FerrofluidValidationRuntime runtime = new("Sphere", config);
            Transform root = ((Component)runtime.Get("_renderer")).transform;
            root.localScale = Vector3.one * Diameter;
            runtime.Invoke("ApplyWorldScaleParameters", Diameter);
            float angle = 0f;
            for (int frame = 0; frame < 240; frame++)
            {
                float spin = MaximumSpin * Mathf.Min(1f, (frame + 1) / 100f);
                angle += spin * Delta * Mathf.Rad2Deg;
                root.rotation = Quaternion.AngleAxis(angle, Vector3.down);
                Advance(runtime, Vector3.zero, Vector3.down * spin, Vector3.zero, Vector3.zero);
            }

            float initial = MeanEquatorHeight();
            float minimum = initial;
            float final = initial;
            float reducedSpin = 0.95f * MaximumSpin;
            for (int frame = 0; frame < 90; frame++)
            {
                angle += (frame == 0 ? (MaximumSpin + reducedSpin) * 0.5f : reducedSpin) * Delta * Mathf.Rad2Deg;
                root.rotation = Quaternion.AngleAxis(angle, Vector3.down);
                Vector3 angularKick = frame == 0 ? Vector3.down * (MaximumSpin - reducedSpin) : Vector3.zero;
                Advance(runtime, Vector3.zero, Vector3.down * reducedSpin, Vector3.zero, angularKick);
                final = MeanEquatorHeight();
                minimum = Mathf.Min(minimum, final);
            }

            Debug.Log($"[Sphere spin height] pure spin brake at 30 to 28.5 rps: initial={initial:F3}, minimum={minimum:F3}, final={final:F3}.");
            Require(final < initial && minimum > final - 0.08f,
                $"A small same-axis spin brake should gently reduce the equator height (initial={initial:F3}, minimum={minimum:F3}, final={final:F3}).");

            float MeanEquatorHeight()
            {
                Color[] heights = ReadHeights(runtime);
                Vector3[] bases = runtime.ReadSitePositions();
                float sum = 0f;
                int count = 0;
                for (int i = 0; i < bases.Length; i++)
                {
                    if (Mathf.Abs(bases[i].y) >= 0.075f)
                        continue;

                    sum += heights[i].r;
                    count++;
                }

                return sum / count;
            }
        }

        private static (HeightTrace falling, HeightTrace floorSpin, int impacts, float finalSpin) Drop(
            FerrofluidValidationRuntime runtime, Transform root, Assembly plugin, Vector3 spinAxis, float dropHeight, bool checkImpactHeights = false)
        {
            GameObject floor = new("Floor");
            Vector3 dropCenter = new(20f, 0f, 0f);
            floor.transform.position = dropCenter + (Vector3.down * 0.5f);
            BoxCollider floorCollider = floor.AddComponent<BoxCollider>();
            floorCollider.size = new Vector3(200f, 1f, 200f);
            PhysicsMaterial material = new("Sphere bounce") { bounciness = 0.3f, bounceCombine = PhysicsMaterialCombine.Maximum };
            floorCollider.sharedMaterial = material;
            root.position = dropCenter + (Vector3.up * ((Diameter * 0.5f) + dropHeight));
            SphereCollider sphere = root.gameObject.AddComponent<SphereCollider>();
            sphere.radius = 0.5f;
            sphere.sharedMaterial = material;
            Rigidbody body = root.gameObject.AddComponent<Rigidbody>();
            body.angularDamping = 0f;
            body.maxAngularVelocity = MaximumSpin;
            body.angularVelocity = spinAxis * MaximumSpin;
            body.sleepThreshold = 0f;
            MethodInfo floorBrake = plugin.GetType("ChromaGLS.Settings.FerrofluidGrabPhysics", true)!
                .GetMethod("EvaluateSphereFloorSpinAngularAcceleration", BindingFlags.Static | BindingFlags.NonPublic)!;
            MethodInfo fluidAcceleration = plugin.GetType("ChromaGLS.Settings.FerrofluidGpuSimulation", true)!
                .GetMethod("EvaluatePrimitiveFluidAcceleration", BindingFlags.Static | BindingFlags.NonPublic)!;

            Color[] initial = ReadHeights(runtime);
            HeightTrace falling = new(initial, runtime.Count);
            HeightTrace floorSpin = new(initial, runtime.Count);
            int impacts = 0;
            int reboundEnd = -1;
            int firstImpact = -1;
            Color[] lastAirborne = initial;
            float leastRetained = 1f;
            float recoveredHeight = 1f;
            int recoverySamples = 0;
            float highestUnderside = 0f;
            int weakestFrame = -1;
            int tallestFrame = -1;
            SimulationMode previousMode = Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script;
            Physics.SyncTransforms();
            try
            {
                for (int frame = 0; frame < 1200; frame++)
                {
                    float elapsed = DisplayInterval(frame);
                    Vector3 previousLinear = body.linearVelocity;
                    Vector3 previousAngular = body.angularVelocity;
                    if (body.position.y < (Diameter * 0.5f) + 0.003f && Mathf.Abs(body.linearVelocity.y) < 0.2f)
                    {
                        float brake = (float)floorBrake.Invoke(null, new object[] { previousAngular.y, elapsed });
                        body.AddTorque(Vector3.up * brake, ForceMode.Acceleration);
                    }

                    Physics.Simulate(elapsed);
                    Vector3 specificAcceleration = (Vector3)fluidAcceleration.Invoke(null, new object[] { (body.linearVelocity - previousLinear) / elapsed });
                    Vector3 linearKick = -specificAcceleration * elapsed;
                    if (linearKick.y < -0.20f)
                    {
                        impacts++;
                        reboundEnd = frame + 18;
                        if (firstImpact < 0)
                            firstImpact = frame;
                    }

                    Advance(runtime, body.linearVelocity, body.angularVelocity, linearKick, previousAngular - body.angularVelocity, elapsed);
                    Color[] sites = ReadHeights(runtime);
                    if (impacts == 0)
                    {
                        falling.Sample(sites, elapsed);
                        lastAirborne = sites;
                    }
                    else
                    {
                        floorSpin.Sample(sites, elapsed, includeInContinuity: frame > reboundEnd);
                        if (checkImpactHeights && frame - firstImpact < 360)
                        {
                            Vector3[] bases = runtime.ReadSitePositions();
                            for (int i = 0; i < bases.Length; i++)
                            {
                                Vector3 normal = root.rotation * bases[i].normalized;
                                if (normal.y < -0.15f && sites[i].r > highestUnderside)
                                {
                                    highestUnderside = sites[i].r;
                                    tallestFrame = frame - firstImpact;
                                }

                                if (frame - firstImpact < 18 && lastAirborne[i].r > falling.Mean &&
                                    Mathf.Abs(Vector3.Dot(normal, body.angularVelocity.normalized)) < 0.3f)
                                {
                                    float retained = sites[i].r / lastAirborne[i].r;
                                    if (frame - firstImpact == 17)
                                    {
                                        recoveredHeight = Mathf.Min(recoveredHeight, retained);
                                        recoverySamples++;
                                    }

                                    if (retained < leastRetained)
                                    {
                                        leastRetained = retained;
                                        weakestFrame = frame - firstImpact;
                                    }
                                }
                            }
                        }
                    }
                }

                Debug.Log($"[Sphere spin height] floor endpoint position={body.position:F3}, velocity={body.linearVelocity:F3}");
                if (checkImpactHeights)
                {
                    Debug.Log($"[Sphere spin height] oblique impact retained={leastRetained:P1} at +{weakestFrame} frames, recovered={recoveredHeight:P1} after 17 frames, tallest underside={highestUnderside:F3} at +{tallestFrame} frames, airborne mean={falling.Mean:F3}");
                    Require(leastRetained > 0.65f && highestUnderside < falling.Mean * 1.8f,
                        $"Fast contact collapses the loaded tips or erupts underneath (retained={leastRetained:P1}, underside={highestUnderside:F3}).");
                    Require(recoverySamples > 0 && recoveredHeight > 0.75f,
                        $"The loaded tips should recover promptly after a fast bounce ({recoveredHeight:P1} after 17 frames).");
                    Debug.Log("[Sphere spin height] PASS: loaded tips recover promptly and underside height stays bounded after an oblique impact.");
                }

                return (falling, floorSpin, impacts, body.angularVelocity.magnitude);
            }
            finally
            {
                Physics.simulationMode = previousMode;
                UnityEngine.Object.DestroyImmediate(floor);
                UnityEngine.Object.DestroyImmediate(material);
            }
        }

        // The capture includes short frames that miss a tick and longer frames that then span both pose samples.
        private static float DisplayInterval(int frame)
            => (frame % 32) switch { 0 => 0.62f * Delta, 1 => 1.35f * Delta, _ => Delta };

        private static void Advance(FerrofluidValidationRuntime runtime, Vector3 velocity, Vector3 spin, Vector3 linearKick, Vector3 angularKick, float elapsed = Delta)
        {
            runtime.Invoke("SetPrimitiveMotion", velocity, spin);
            runtime.Invoke("RecordPrimitivePhysicsImpulse", linearKick, angularKick);
            runtime.Invoke("AdvancePrimitiveSimulation", elapsed);
        }

        private static Color[] ReadHeights(FerrofluidValidationRuntime runtime)
            => FerrofluidValidationRuntime.Read((Texture)runtime.Get("_springCurrent"));

        private static void Require(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }

        private sealed class HeightTrace
        {
            private readonly float[] _previous;
            private readonly float[] _steps;
            private float _minimum = float.PositiveInfinity;
            private float _maximum = float.NegativeInfinity;
            private float _sampleSeconds;

            internal HeightTrace(Color[] initial, int count)
            {
                _previous = new float[count];
                _steps = new float[count];
                Sample(initial, Delta, includeInContinuity: false);
            }

            internal float Mean { get; private set; }
            internal float Range => _maximum - _minimum;
            internal int Samples { get; private set; }
            internal float WorstMeanStep { get; private set; }
            internal float WorstSiteStep { get; private set; }
            internal float WorstDrop { get; private set; }

            internal void Sample(Color[] sites, float elapsed, bool includeInContinuity = true)
            {
                float total = 0f;
                bool changed = false;
                for (int i = 0; i < _previous.Length; i++)
                {
                    float height = sites[i].r;
                    Require(!float.IsNaN(height) && !float.IsInfinity(height), $"Non-finite spike height at site {i}.");
                    _steps[i] = Mathf.Abs(height - _previous[i]);
                    changed |= _steps[i] > 0.000001f;
                    _previous[i] = height;
                    total += height;
                }

                float mean = total / _previous.Length;
                _sampleSeconds += elapsed;
                if (includeInContinuity)
                {
                    Array.Sort(_steps);
                    // Compare height rates on the 120 Hz scale even when a short frame deferred the last update.
                    float stepScale = Delta / Mathf.Clamp(_sampleSeconds, Delta, 2f * Delta);
                    WorstMeanStep = Mathf.Max(WorstMeanStep, Mathf.Abs(mean - Mean) * stepScale);
                    WorstSiteStep = Mathf.Max(WorstSiteStep, _steps[(_steps.Length * 9) / 10] * stepScale);
                    _maximum = Mathf.Max(_maximum, mean);
                    _minimum = Mathf.Min(_minimum, mean);
                    WorstDrop = Mathf.Max(WorstDrop, _maximum - mean);
                    Samples++;
                }

                if (changed || !includeInContinuity)
                    _sampleSeconds = 0f;

                Mean = mean;
            }

            public override string ToString()
                => $"mean={Mean:F3}, range={Range:F3}, peak drop={WorstDrop:F3}, max mean step={WorstMeanStep:F3}, max p90 site step={WorstSiteStep:F3}, samples={Samples}";
        }
    }
}
