using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace ChromaGLS.FerrofluidBundle
{
    // Surface-momentum inertia: per-frame rotation plus linear/angular velocity deltas must carry
    // tangential spike-base momentum through the integration passes. Every case runs even when a
    // sibling fails so the unchanged shader reports all expected failures at once.
    internal static class FerrofluidMomentumValidation
    {
        private const float DeltaTimeSeconds = 1f / 120f;
        private static readonly List<string> Failures = new();
        private static readonly List<FerrofluidValidationRuntime> RuntimeFixtures = new();

        public static void Run() => FerrofluidValidationRunner.RunImmediate(RunCore);

        private static void RunCore()
        {
            Failures.Clear();
            List<UnityEngine.Object> resources = new();
            try
            {
                Shader simShader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/FerrofluidSimulation.shader");
                if (ShaderUtil.ShaderHasError(simShader))
                {
                    throw new Exception("The simulation shader failed to compile.");
                }

                foreach (int shape in new[] { 1, 2 })
                {
                    string label = shape == 1 ? "cube" : "sphere";
                    RunCase($"{label} linear impulse direction", () => CaseLinearImpulse(simShader, shape, resources));
                    RunCase($"{label} momentum persists zero input", () => CasePersistence(simShader, shape, resources));
                    RunCase($"{label} top/bottom normal response", () => CaseTopBottom(simShader, shape, resources));
                    RunCase($"{label} roll transport + stop momentum", () => CaseRoll(simShader, shape, resources));
                    RunCase($"{label} freefall vs impact response", () => CaseFreefallImpact(simShader, shape, resources));
                    RunCase($"{label} cadence subdivision", () => CaseCadence(simShader, shape, resources));
                    RunCase($"{label} spin start and stop direction", () => CaseSpinImpulse(simShader, shape, resources));
                    RunCase($"{label} surface containment and travel bound", () => CaseTravelBound(simShader, shape, resources));
                }

                RunCase("cube edge flow and pressure coupling", () => CaseEdgeFlow(simShader, resources));
                RunCase("angular/linear impulse equivalence", () => CaseAngularLinearEquivalence(simShader, resources));
                foreach (int shape in new[] { 1, 2 })
                {
                    RunCase($"shape {shape} moving-site frame velocity", () => CaseRotatingFrameCoriolis(simShader, shape, resources));
                    foreach (float speed in new[] { 2f, 8f })
                        RunCase($"shape {shape} {speed}rps coverage", () => CasePolarCoverage(simShader, shape, speed, resources));
                }
                RunCase("production API cadence", () => FerrofluidMomentumCadenceValidation.Validate(resources));
                RunCase("resolved physics kick reaches base and height", CaseResolvedPhysicsKick);
                RunCase("cube magnet sweep across chart folds", () => CasePrimitiveMagnetSweep("RoundedCube"));
                RunCase("sphere magnet sweep across chart folds", () => CasePrimitiveMagnetSweep("Sphere"));
                ValidateHeightResponse();
                ValidateTipMomentum();
                if (Failures.Count > 0)
                {
                    throw new Exception(
                        $"{Failures.Count} momentum cases failed: {string.Join(" | ", Failures)}");
                }

                Debug.Log("[FerrofluidMomentumValidation] PASS: surface momentum persists through the integrator.");
                return;
            }
            catch (Exception exception)
            {
                throw;
            }
            finally
            {
                RenderTexture.active = null;
                foreach (FerrofluidValidationRuntime fixture in RuntimeFixtures)
                    fixture.Dispose();
                RuntimeFixtures.Clear();
                foreach (UnityEngine.Object resource in resources)
                {
                    if (resource != null)
                        UnityEngine.Object.DestroyImmediate(resource);
                }
            }
        }

        private static void RunCase(string name, Action test)
        {
            try
            {
                test();
                Debug.Log($"[FerrofluidMomentumValidation] {name}: PASS");
            }
            catch (Exception exception)
            {
                Exception failure = exception.GetBaseException();
                Failures.Add($"{name}: {failure.GetType().Name}: {failure.Message}");
                Debug.LogException(exception);
            }
        }

        public static void RunHeight() => FerrofluidValidationRunner.RunImmediate(RunHeightCore);

        private static void RunHeightCore()
        {
            Failures.Clear();
            ValidateHeightResponse();
            if (Failures.Count > 0)
                throw new Exception($"{Failures.Count} height cases failed: {string.Join(" | ", Failures)}");
        }

        public static void RunTips() => FerrofluidValidationRunner.RunImmediate(RunTipsCore);

        private static void RunTipsCore()
        {
            Failures.Clear();
            ValidateTipMomentum();
            if (Failures.Count > 0)
                throw new Exception($"{Failures.Count} tip momentum cases failed: {string.Join(" | ", Failures)}");
        }

        private static void ValidateTipMomentum()
        {
            RunCase("sphere high-spin equatorial spikes stay tall and spread out", () =>
            {
                object config = FerrofluidValidationRuntime.CreateConfig();
                using FerrofluidValidationRuntime runtime = new("Sphere", config);
                runtime.Invoke("ApplyWorldScaleParameters", 1f);
                var renderer = (MeshRenderer)runtime.Get("_renderer");
                Vector3 spinAxis = new Vector3(0.97f, -0.04f, 0.25f).normalized;
                Vector3 omega = spinAxis * (30f * 2f * Mathf.PI);
                int spinStep = 0;
                void AdvanceSpin()
                {
                    for (int i = 0; i < 150; i++)
                    {
                        renderer.transform.rotation = Quaternion.AngleAxis(spinStep++ * 90f, spinAxis);
                        runtime.Invoke("SetPrimitiveMotion", Vector3.zero, omega);
                        Step(runtime, Vector3.zero);
                    }
                }

                AdvanceSpin();
                Vector3[] bases = runtime.ReadSitePositions();
                Vector3[] homes = runtime.ReadHomes();
                float minimumSpacingRatio = Mathf.Sqrt(ClosestPairDistanceSquared(bases) / ClosestPairDistanceSquared(homes));
                Color[] state = FerrofluidValidationRuntime.Read((Texture)runtime.Get("_springCurrent"));
                Color[] chart = FerrofluidValidationRuntime.Read((Texture)runtime.Get("_currentState"));
                var queries = new Vector2[bases.Length];
                for (int i = 0; i < bases.Length; i++)
                    queries[i] = (new Vector2(chart[i].r, chart[i].g) + Vector2.one) * 0.5f;

                var material = (Material)runtime.Get("_surfaceMaterial");
                Color[] rendered = FerrofluidSurfaceProbe.Sample(material, queries, 0, renderer.localToWorldMatrix);
                float centerline = Mathf.Sin(0.1f * Mathf.Deg2Rad);
                Vector3 worldSpinAxis = renderer.transform.rotation * spinAxis;
                Vector3 center = renderer.transform.position;
                int equatorCount = 0, homeEquatorCount = 0, centerlineCount = 0, renderedCenterlineCount = 0, shoulderCount = 0;
                float equator = 0f, shoulder = 0f;
                float equatorRendered = 0f, shoulderRendered = 0f;
                for (int i = 0; i < bases.Length; i++)
                {
                    float latitude = Mathf.Abs(Vector3.Dot(bases[i], spinAxis)) * 2f;
                    if (Mathf.Abs(Vector3.Dot(homes[i], spinAxis)) * 2f < 0.18f)
                        homeEquatorCount++;
                    if (latitude < centerline)
                        centerlineCount++;

                    Vector3 renderedPosition = Position(rendered[i]);
                    if (Mathf.Abs(Vector3.Dot((renderedPosition - center).normalized, worldSpinAxis)) < centerline)
                        renderedCenterlineCount++;

                    Vector3 worldRadial = renderer.transform.rotation * bases[i].normalized;
                    float shaft = Vector3.Dot(renderedPosition - renderer.transform.TransformPoint(bases[i]), worldRadial);
                    if (latitude < 0.18f)
                    {
                        equator += state[i].r;
                        equatorRendered += shaft;
                        equatorCount++;
                    }
                    else if (latitude < 0.55f)
                    {
                        shoulder += state[i].r;
                        shoulderRendered += shaft;
                        shoulderCount++;
                    }
                }

                equator /= equatorCount;
                shoulder /= shoulderCount;
                equatorRendered /= equatorCount;
                shoulderRendered /= shoulderCount;
                Debug.Log($"[FerrofluidMomentumValidation] Sphere 30 rps mean equator height={equator:F3}, shoulder height={shoulder:F3}.");
                Debug.Log($"[FerrofluidMomentumValidation] Sphere 30 rps rendered height: equator={equatorRendered:F4} m, shoulder={shoulderRendered:F4} m.");
                Debug.Log($"[FerrofluidMomentumValidation] Sphere 30 rps equator sites: rest={homeEquatorCount}, spun={equatorCount}, within 0.1 degrees={centerlineCount}/{bases.Length}.");
                Debug.Log($"[FerrofluidMomentumValidation] Sphere 30 rps closest pair is {minimumSpacingRatio:P1} of the closest pair at rest.");
                AssertTrue(equatorCount > homeEquatorCount && centerlineCount <= bases.Length / 20,
                    $"Max spin should compress a band without collapsing it to a line. Rest band={homeEquatorCount}, spun band={equatorCount}, on line={centerlineCount}.");
                AssertTrue(renderedCenterlineCount <= bases.Length / 20,
                    $"The displaced surface should preserve the spread of the equatorial spikes. On line={renderedCenterlineCount}/{bases.Length}.");
                AssertTrue(minimumSpacingRatio > 0.3f,
                    $"Neighbor pressure should keep even the closest pair distinct at max spin. Spacing relative to rest={minimumSpacingRatio:P1}.");
                AssertTrue(equatorCount > 10 && shoulderCount > 10 && equator > 1.8f && equator > shoulder + 0.04f,
                    "At max spin, the sphere equator should grow tall and exceed the neighboring band.");
                AssertTrue(equatorRendered > 0.08f && equatorRendered > shoulderRendered + 0.001f,
                    "The equator lift must show up on the displaced surface.");

                int SetCompressionAndCountCenterline(float strength)
                {
                    config.GetType().GetProperty("FerrofluidSphereCompressionStrength")!.SetValue(config, strength);
                    runtime.Invoke("ApplyConfiguration", config);
                    AdvanceSpin();
                    int count = 0;
                    foreach (Vector3 site in runtime.ReadSitePositions())
                    {
                        if (Mathf.Abs(Vector3.Dot(site, spinAxis)) * 2f < centerline)
                            count++;
                    }

                    return count;
                }

                int disabledCenterline = SetCompressionAndCountCenterline(0f);
                int halfStrengthCenterline = SetCompressionAndCountCenterline(0.5f);
                Debug.Log($"[FerrofluidMomentumValidation] Sphere 30 rps centerline by pressure: off={disabledCenterline}, half={halfStrengthCenterline}, full={centerlineCount}.");
                AssertTrue(disabledCenterline > centerlineCount + 20 && halfStrengthCenterline < disabledCenterline,
                    "Changing compression pressure live must change how much the sphere sites bunch up at the same spin rate.");
            });

            RunCase("sphere rebound does not throw the side tips back upward", () =>
            {
                using FerrofluidValidationRuntime runtime = new("Sphere", FerrofluidValidationRuntime.CreateConfig());
                const float scale = 0.55f;
                ((MeshRenderer)runtime.Get("_renderer")).transform.localScale = Vector3.one * scale;
                runtime.Invoke("ApplyWorldScaleParameters", scale);
                runtime.Invoke("SetPrimitiveMotion", Vector3.zero, Vector3.zero);
                for (int step = 0; step < 40; step++)
                    Step(runtime, Vector3.zero);

                Step(runtime, Vector3.down * 14f);
                float first = MeanSideLean();
                float rebound = float.NegativeInfinity;
                for (int step = 0; step < 30; step++)
                {
                    Step(runtime, Vector3.zero);
                    rebound = Mathf.Max(rebound, MeanSideLean());
                }

                Debug.Log($"[FerrofluidMomentumValidation] Sphere rebound side lean first={first:F4} m, upward peak={rebound:F4} m.");
                AssertTrue(first < -0.015f && rebound < 0.025f && rebound < -first * 0.75f,
                    "The sides should bend down first and recover without a large upward swing.");

                float MeanSideLean()
                {
                    Vector3[] bases = runtime.ReadSitePositions();
                    Color[] state = FerrofluidValidationRuntime.Read((Texture)runtime.Get("_springCurrent"));
                    float sum = 0f;
                    int count = 0;
                    for (int i = 0; i < bases.Length; i++)
                    {
                        Vector3 n = bases[i].normalized;
                        if (Mathf.Abs(n.y) >= 0.25f)
                            continue;

                        Vector3 offset = new(state[i].g, state[i].b, state[i].a);
                        sum += Vector3.ProjectOnPlane(offset, n).y;
                        count++;
                    }

                    return scale * sum / count;
                }
            });

            RunCase("a manual grab limits the lever arm while free motion keeps it", () =>
            {
                float held = MeasureTipKick(true);
                float free = MeasureTipKick(false);
                Debug.Log($"[FerrofluidMomentumValidation] Stretched tip angular kick speed held={held:F3}, free={free:F3}.");
                AssertTrue(held > 0.5f && held < 1.1f && free > held * 1.5f,
                    "A manual grab must use the base lever, while free motion still kicks the extended tip.");
            });

            static float MeasureTipKick(bool manualHold)
            {
                using FerrofluidValidationRuntime runtime = new("Sphere", FerrofluidValidationRuntime.CreateConfig());
                runtime.Invoke("ApplyWorldScaleParameters", 1f);
                runtime.Invoke("SetPrimitiveManualHold", manualHold);
                runtime.Invoke("SetPrimitiveMotion", Vector3.zero, Vector3.zero);
                Step(runtime, Vector3.zero);
                RenderTexture spring = (RenderTexture)runtime.Get("_springCurrent");
                Color[] sites = FerrofluidValidationRuntime.Read((Texture)runtime.Get("_siteSurface"));
                Texture2D stretched = new(spring.width, spring.height, TextureFormat.RGBAFloat, false, true);
                int site = 0;
                try
                {
                    for (int i = 0; i < runtime.Count; i++)
                    {
                        if (sites[i].r > sites[site].r)
                            site = i;

                        Vector3 offset = Position(sites[i]).normalized * 0.45f;
                        stretched.SetPixel(i % spring.width, i / spring.width, new Color(3f, offset.x, offset.y, offset.z));
                    }

                    stretched.Apply();
                    Graphics.Blit(stretched, spring);
                    runtime.Invoke("RecordPrimitivePhysicsImpulse", Vector3.zero, Vector3.up * 4f);
                    runtime.Invoke("AdvancePrimitiveSimulation", DeltaTimeSeconds);
                    Color velocity = FerrofluidValidationRuntime.Read((Texture)runtime.Get("_tipVelocityCurrent"))[site];
                    return Mathf.Abs(velocity.b);
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(stretched);
                }
            }

            RunCase("tip offset follows the base between spring steps", () =>
            {
                using FerrofluidValidationRuntime runtime = new("Sphere", FerrofluidValidationRuntime.CreateConfig());
                runtime.Invoke("ApplyWorldScaleParameters", 1f);
                runtime.Invoke("SetPrimitiveMotion", Vector3.zero, Vector3.zero);
                Step(runtime, Vector3.zero);
                Vector3 initialAxis = ReadTipAxes(runtime)[0];
                Color[] states = FerrofluidValidationRuntime.Read((Texture)runtime.Get("_currentState"));
                states[0].r = Mathf.Clamp(states[0].r + (states[0].r > 0.5f ? -0.15f : 0.15f), -0.99f, 0.99f);
                runtime.WriteState(states);
                runtime.ReadSitePositions();
                runtime.Invoke("RenderPrimitiveDeformation");
                float angle = Vector3.Angle(initialAxis, ReadTipAxes(runtime)[0]);
                Debug.Log($"[FerrofluidMomentumValidation] Moving only the base changed the cached shaft angle by {angle:F3} degrees.");
                AssertTrue(angle < 0.01f, "Carrier movement alone must preserve the simulated shaft offset.");
            });

            RunCase("cube tips point outward at the captured lower spin speed", () =>
            {
                using FerrofluidValidationRuntime runtime = new("RoundedCube", FerrofluidValidationRuntime.CreateConfig());
                runtime.Invoke("ApplyWorldScaleParameters", 1f);
                var renderer = (MeshRenderer)runtime.Get("_renderer");
                Vector3 localAxis = new Vector3(-0.562f, -0.573f, 0.597f).normalized;
                Quaternion tilt = Quaternion.FromToRotation(localAxis, Vector3.up);
                const float speed = 8.56f;
                Vector3 omega = Vector3.up * (speed * 2f * Mathf.PI);
                for (int step = 0; step < 120; step++)
                {
                    renderer.transform.rotation = Quaternion.AngleAxis(step * speed * 3f, Vector3.up) * tilt;
                    runtime.Invoke("SetPrimitiveMotion", Vector3.zero, omega);
                    Step(runtime, Vector3.zero);
                }

                Vector3[] bases = runtime.ReadSitePositions();
                Vector3[] axes = ReadTipAxes(runtime);
                int outer = 0;
                int inward = 0;
                for (int i = 0; i < bases.Length; i++)
                {
                    Vector3 p = bases[i];
                    Vector3 radial = Vector3.ProjectOnPlane(p, localAxis);
                    Vector3 normal = new(Mathf.Sign(p.x) * Mathf.Pow(Mathf.Abs(p.x), 4.12f),
                        Mathf.Sign(p.y) * Mathf.Pow(Mathf.Abs(p.y), 4.12f), Mathf.Sign(p.z) * Mathf.Pow(Mathf.Abs(p.z), 4.12f));
                    if (radial.magnitude < 0.48f || Vector3.Dot(radial.normalized, normal.normalized) < 0.5f)
                        continue;

                    outer++;
                    if (Vector3.Dot(renderer.transform.rotation * radial, axes[i]) < 0f)
                        inward++;
                }

                Debug.Log($"[FerrofluidMomentumValidation] At {speed:F2} rps, {inward}/{outer} outer tips point inward.");
                AssertTrue(outer > 30 && inward == 0, "Outer tips should point outward at the captured spin speed.");
            });

            RunCase("sphere underside tip momentum during a bounce", () =>
            {
                using FerrofluidValidationRuntime runtime = new("Sphere", FerrofluidValidationRuntime.CreateConfig());
                runtime.Invoke("ApplyWorldScaleParameters", 1f);
                runtime.Invoke("SetPrimitiveMotion", Vector3.zero, Vector3.zero);
                for (int step = 0; step < 100; step++)
                    Step(runtime, Vector3.zero);

                Vector3[] before = runtime.ReadSitePositions();
                int site = 0;
                float best = float.PositiveInfinity;
                for (int i = 0; i < before.Length; i++)
                {
                    float distance = (before[i] - new Vector3(0.8f, -0.6f, 0f) * 0.5f).sqrMagnitude;
                    if (distance < best)
                    {
                        site = i;
                        best = distance;
                    }
                }

                Vector3 initialAxis = ReadTipAxes(runtime)[site];
                Step(runtime, Vector3.down * 3f);
                Vector3 baseAfter = runtime.ReadSitePositions()[site];
                Vector3 axisAfter = ReadTipAxes(runtime)[site];
                float baseTurn = Vector3.Angle(before[site], baseAfter);
                float tipTurn = Vector3.Angle(initialAxis, axisAfter);
                Debug.Log($"[FerrofluidMomentumValidation] Sphere bounce turned base normal {baseTurn:F3} degrees and tip axis {tipTurn:F3} degrees.");
                AssertTrue(baseTurn > 0.5f && tipTurn > 0.1f,
                    "A rebound must move the base and transfer some momentum into the tip offset.");

                Color spring = FerrofluidValidationRuntime.Read((Texture)runtime.Get("_springCurrent"))[site];
                Vector3 shaft = new(spring.g, spring.b, spring.a);
                Color velocity = FerrofluidValidationRuntime.Read((Texture)runtime.Get("_tipVelocityCurrent"))[site];
                AssertTrue(Vector3.Dot(shaft, baseAfter) > 0f && Vector3.Angle(shaft, axisAfter) < 0.01f,
                    "Rendering must use the tip's simulated position above the base.");
                Debug.Log($"[FerrofluidMomentumValidation] Sphere tip offset rebound velocity={velocity.g:F3}.");
                AssertTrue(velocity.g < -1.1f && velocity.g > -1.6f, "The tip must receive half the collision kick, with spring damping.");

                Step(runtime, Vector3.down * 200f);
                Color strong = FerrofluidValidationRuntime.Read((Texture)runtime.Get("_springCurrent"))[site];
                Material material = (Material)runtime.Get("_surfaceMaterial");
                float heightUnit = material.GetFloat("_FluidHeightScale") * material.GetFloat("_HeightFactor");
                float raw = new Vector3(strong.g, strong.b, strong.a).magnitude / heightUnit;
                Debug.Log($"[FerrofluidMomentumValidation] Strong kick shaft scale raw={raw:F3}, rendered={strong.r:F3}.");
                AssertTrue(raw > 4f && strong.r > 1.37f && strong.r < raw * 0.8f,
                    "The visible shaft should keep growing sublinearly under a strong kick.");
            });

            RunCase("top tip compresses on an oblique impact", () =>
            {
                using FerrofluidValidationRuntime runtime = new("Sphere", FerrofluidValidationRuntime.CreateConfig());
                runtime.Invoke("ApplyWorldScaleParameters", 1f);
                runtime.Invoke("SetPrimitiveMotion", Vector3.zero, Vector3.zero);
                Step(runtime, Vector3.zero);
                Vector3[] bases = runtime.ReadSitePositions();
                int site = 0;
                for (int i = 1; i < bases.Length; i++)
                {
                    if (bases[i].y > bases[site].y)
                        site = i;
                }

                float before = FerrofluidValidationRuntime.Read((Texture)runtime.Get("_springCurrent"))[site].r;
                Step(runtime, new Vector3(26f, -16f, 0f));
                Color after = FerrofluidValidationRuntime.Read((Texture)runtime.Get("_springCurrent"))[site];
                Vector3 desired = runtime.ReadSitePositions()[site].normalized;
                float angle = Vector3.Angle(desired, ReadTipAxes(runtime)[site]);
                Debug.Log($"[FerrofluidMomentumValidation] Top tip oblique impact shaft scale {before:F3}->{after.r:F3}, lean {angle:F3} degrees.");
                AssertTrue(after.r < before && angle <= 45.01f,
                    "A top tip must shorten on compression and stay within 45 degrees of its desired axis.");
            });

            RunCase("cube corner tips extend away from the spin axis", () =>
            {
                using FerrofluidValidationRuntime runtime = new("RoundedCube", FerrofluidValidationRuntime.CreateConfig());
                runtime.Invoke("ApplyWorldScaleParameters", 1f);
                var renderer = (MeshRenderer)runtime.Get("_renderer");
                Vector3 omega = Vector3.up * (30f * 2f * Mathf.PI);
                for (int step = 0; step < 120; step++)
                {
                    renderer.transform.rotation = Quaternion.AngleAxis(step * 90f, Vector3.up);
                    runtime.Invoke("SetPrimitiveMotion", Vector3.zero, omega);
                    Step(runtime, Vector3.zero);
                }

                Vector3[] bases = runtime.ReadSitePositions();
                Vector3[] axes = ReadTipAxes(runtime);
                float sumAngle = 0f;
                int cornerCount = 0;
                for (int i = 0; i < bases.Length; i++)
                {
                    Vector3 p = bases[i];
                    if (Mathf.Abs(p.x) < 0.32f || Mathf.Abs(p.y) < 0.32f || Mathf.Abs(p.z) < 0.32f)
                        continue;

                    Vector3 radial = renderer.transform.rotation * new Vector3(p.x, 0f, p.z);
                    sumAngle += Vector3.Angle(radial, axes[i]);
                    cornerCount++;
                }

                float averageAngle = sumAngle / cornerCount;
                Debug.Log($"[FerrofluidMomentumValidation] Cube max spin {cornerCount} corner tips average {averageAngle:F3} degrees from the radial direction.");
                AssertTrue(cornerCount >= 4 && averageAngle < 17f, "At max spin, cube corner tips should point outward from the spin axis.");
            });

            RunCase("3D tip height rebounds under the magnet", () =>
            {
                using FerrofluidValidationRuntime runtime = new("Sphere", FerrofluidValidationRuntime.CreateConfig());
                runtime.Invoke("ApplyWorldScaleParameters", 1f);
                runtime.Invoke("SetPrimitiveMotion", Vector3.zero, Vector3.zero);
                for (int step = 0; step < 72; step++)
                    Step(runtime, Vector3.zero);

                Vector3 point = runtime.ReadSitePositions()[0];
                Material material = (Material)runtime.Get("_surfaceMaterial");
                material.SetVector("_MagneticFieldPosition", point + (point.normalized * 0.01f));
                float idle = ReadHeight();
                material.SetFloat("_MagneticFieldStrength", 1f);
                for (int step = 0; step < 26; step++)
                    Step(runtime, Vector3.zero);

                float hoverPeak = ReadHeight();
                for (int step = 0; step < 94; step++)
                    Step(runtime, Vector3.zero);

                float hoverTarget = ReadHeight();
                material.SetFloat("_MagneticFieldStrength", 0f);
                for (int step = 0; step < 26; step++)
                    Step(runtime, Vector3.zero);

                float releaseLow = ReadHeight();
                Debug.Log($"[FerrofluidMomentumValidation] Tip hover idle={idle:F3}, after 220 ms={hoverPeak:F3}, target={hoverTarget:F3}, release={releaseLow:F3}.");
                AssertTrue(hoverTarget > idle + 0.25f && hoverPeak > hoverTarget && releaseLow < idle,
                    "3D tips must keep an elastic height response when the magnet engages and releases.");

                float ReadHeight() => FerrofluidValidationRuntime.Read((Texture)runtime.Get("_springCurrent"))[0].r;
            });

            static void Step(FerrofluidValidationRuntime runtime, Vector3 kick)
            {
                runtime.Invoke("RecordPrimitivePhysicsImpulse", kick, Vector3.zero);
                runtime.Invoke("AdvancePrimitiveSimulation", DeltaTimeSeconds);
                runtime.Invoke("RenderPrimitiveDeformation");
            }

            static Vector3[] ReadTipAxes(FerrofluidValidationRuntime runtime)
                => Array.ConvertAll(FerrofluidValidationRuntime.Read((Texture)runtime.Get("_siteDeformation")), Position);
        }

        private static float ClosestPairDistanceSquared(Vector3[] positions)
        {
            float closest = float.PositiveInfinity;
            for (int i = 0; i < positions.Length; i++)
            {
                for (int j = i + 1; j < positions.Length; j++)
                    closest = Mathf.Min(closest, (positions[i] - positions[j]).sqrMagnitude);
            }

            return closest;
        }

        private static void ValidateHeightResponse()
        {
            foreach (string shape in new[] { "RoundedCube", "Sphere" })
                RunCase($"{shape} elastic hover and max-spin height", () => CaseHeightResponse(shape));
        }

        private static void CaseHeightResponse(string shape)
        {
            using FerrofluidValidationRuntime runtime = new(shape, FerrofluidValidationRuntime.CreateConfig());
            Material material = (Material)runtime.Get("_surfaceMaterial");
            bool cube = shape == "RoundedCube";
            Vector3 corner = cube ? Vector3.one.normalized : Vector3.right;
            Vector3 pole = cube ? new Vector3(1f, -1f, -1f).normalized : Vector3.up;
            float radius = cube ? 0.5f * Mathf.Sqrt(3f) / Mathf.Pow(3f, 1f / 5.12f) : 0.5f;
            Texture2D state = new(2, 2, TextureFormat.RGBAFloat, false, true) { filterMode = FilterMode.Point };
            Texture2D sites = new(2, 2, TextureFormat.RGBAFloat, false, true) { filterMode = FilterMode.Point };
            RenderTexture current = new(2, 2, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear) { filterMode = FilterMode.Point };
            RenderTexture next = new(2, 2, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear) { filterMode = FilterMode.Point };
            RenderTexture active = RenderTexture.active;
            try
            {
                state.SetPixels(new[] { Encode(corner), Encode(pole), Encode(Vector3.up), Color.clear });
                state.Apply();
                sites.SetPixels(new[] { Site(corner * radius), Site(pole * radius), Site(Vector3.up * 0.5f), Color.clear });
                sites.Apply();
                material.SetInt("_ParticleTextureSize", 2);
                material.SetInt("_ParticleCount", 3);
                material.SetVector("_PrimitiveYawCosSin", Vector2.right);
                material.SetMatrix("_FerrofluidObjectToWorld", Matrix4x4.identity);
                material.SetFloat("_DeltaTimeMilliseconds", DeltaTimeSeconds * 1000f);
                material.SetFloat("_FluidHeightScale", 0.42f);
                material.SetFloat("_HeightFactor", 1f);
                material.SetTexture("_StateTex", state);
                material.SetTexture("_SiteSurfaceTex", sites);
                material.SetTexture("_SiteVelocityTex", Texture2D.blackTexture);
                material.SetVector("_MagneticFieldPosition", corner * (radius + 0.01f));
                int pass = material.FindPass("FERROFLUID_HEIGHT_SPRING");

                Reset(false, 1f, Vector3.zero);
                Step(120);
                float hoverTarget = ReadHeight()[0].r;
                const float rest = 0.44f;
                float rise = hoverTarget - rest;
                Reset(true, 1f, Vector3.zero);
                Step(26);
                float hovered = ReadHeight()[0].r;
                Step(94);
                material.SetFloat("_MagneticFieldStrength", 0f);
                Step(26);
                float released = ReadHeight()[0].r;
                Step(94);
                float relaxed = ReadHeight()[0].r;

                Debug.Log($"[FerrofluidMomentumValidation] {shape} hover target={hoverTarget:F4}, at .22s={hovered:F4}, released at .22s={released:F4}, relaxed={relaxed:F4}.");
                AssertTrue(rise > 0.25f && hovered >= hoverTarget + 0.05f * rise, $"{shape} height should grow and rebound above the hover target within 0.22 seconds.");
                AssertTrue(released <= rest - 0.05f * rise && Mathf.Abs(relaxed - rest) < 0.01f, $"{shape} height should rebound below rest on release, then settle.");
                CheckSpin(pole, 1);
                if (cube)
                    CheckSpin(Vector3.up, 2);

                void CheckSpin(Vector3 axis, int poleIndex)
                {
                    // Compare fixed sites against the original steady-state centrifugal response.
                    Vector3 omega = axis * (30f * 2f * Mathf.PI);
                    Reset(false, 0f, omega);
                    Step(120);
                    float originalSpin = ReadHeight()[0].r;
                    Reset(true, 0f, omega);
                    Step(120);
                    Color[] spinning = ReadHeight();
                    Debug.Log($"[FerrofluidMomentumValidation] {shape} max spin axis={axis}, outer height {originalSpin:F4}->{spinning[0].r:F4}, pole={spinning[poleIndex].r:F4}.");
                    AssertTrue(spinning[0].r >= originalSpin * 1.75f, $"{shape} height at max spin must grow at least 75% at the largest radius.");
                    AssertClose(rest, spinning[poleIndex].r, 0.002f, $"{shape} spin-axis pole height");
                }

                void Reset(bool physicsImpulse, float strength, Vector3 omega)
                {
                    material.SetFloat("_PrimitivePhysicsImpulse", physicsImpulse ? 1f : 0f);
                    material.SetFloat("_MagneticFieldStrength", strength);
                    material.SetVector("_PrimitiveAngularVelocity", omega);
                    RenderTexture.active = current;
                    GL.Clear(false, true, new Color(rest, 0f, 0f, 0f));
                }

                void Step(int ticks)
                {
                    for (int i = 0; i < ticks; i++)
                    {
                        material.SetTexture("_SpringStateTex", current);
                        Graphics.Blit(Texture2D.blackTexture, next, material, pass);
                        (current, next) = (next, current);
                    }
                }

                Color[] ReadHeight() => FerrofluidValidationRuntime.Read(current);
            }
            finally
            {
                RenderTexture.active = active;
                UnityEngine.Object.DestroyImmediate(current);
                UnityEngine.Object.DestroyImmediate(next);
                UnityEngine.Object.DestroyImmediate(state);
                UnityEngine.Object.DestroyImmediate(sites);
            }

            static Color Site(Vector3 p) => new(p.x, p.y, p.z, 0.1f);

            static Color Encode(Vector3 n)
            {
                Vector2 chart = new Vector2(n.x, n.z) / (Mathf.Abs(n.x) + Mathf.Abs(n.y) + Mathf.Abs(n.z));
                if (n.y < 0f)
                    chart = new Vector2((1f - Mathf.Abs(chart.y)) * Mathf.Sign(chart.x), (1f - Mathf.Abs(chart.x)) * Mathf.Sign(chart.y));
                return new Color(chart.x, chart.y, 0f, 0f);
            }
        }

        private static void CaseResolvedPhysicsKick()
        {
            foreach (string shape in new[] { "RoundedCube", "Sphere" })
            {
                var baseline = Sample(shape, 0f, 0f);
                var small = Sample(shape, 0.2f, 0f);
                var large = Sample(shape, 0.8f, 0f);
                if (shape == "Sphere")
                {
                    var rotated = Sample(shape, 0.8f, 45f);
                    for (int i = 0; i < large.count; i++)
                    {
                        AssertTrue(Vector3.Distance(Position(large.velocity[i]), Position(rotated.velocity[i])) < 0.004f,
                            $"Sphere site {i} changes physical velocity when only the chart yaw moves.");
                    }
                }

                float topSmall = 0f, topLarge = 0f, bottomSmall = 0f, bottomLarge = 0f;
                float sideSmall = 0f, sideLarge = 0f;
                for (int i = 0; i < large.count; i++)
                {
                    float y = baseline.home[i].g;
                    if (y > 0.36f)
                    {
                        topSmall += small.height[i].r - baseline.height[i].r;
                        topLarge += large.height[i].r - baseline.height[i].r;
                    }
                    else if (y < -0.36f)
                    {
                        bottomSmall += small.height[i].r - baseline.height[i].r;
                        bottomLarge += large.height[i].r - baseline.height[i].r;
                    }
                    else if (Mathf.Abs(y) < 0.15f)
                    {
                        sideSmall += small.velocity[i].g - baseline.velocity[i].g;
                        sideLarge += large.velocity[i].g - baseline.velocity[i].g;
                    }
                }

                Debug.Log($"[FerrofluidMomentumValidation] {shape} physics kick totals: top={topSmall:F4}/{topLarge:F4}, bottom={bottomSmall:F4}/{bottomLarge:F4}, slide={sideSmall:F4}/{sideLarge:F4}");
                AssertTrue(topSmall < 0f && topLarge < 2f * topSmall, $"{shape} top must compress farther on a larger rebound.");
                AssertTrue(bottomSmall > 0f && bottomLarge > 2f * bottomSmall, $"{shape} underside must extend farther on a larger rebound.");
                AssertTrue(sideSmall < 0f && sideLarge < 2f * sideSmall, $"{shape} sides must slide down faster on a larger rebound.");
            }

            static (int count, Color[] home, Color[] velocity, Color[] height) Sample(string shape, float kick, float yaw)
            {
                object config = FerrofluidValidationRuntime.CreateConfig();
                FerrofluidValidationRuntime.SetConfig(config, "FerrofluidSphereChartYaw", yaw);
                using FerrofluidValidationRuntime runtime = new(shape, config);
                Material material = (Material)runtime.Get("_surfaceMaterial");
                material.SetFloat("_FluidHeightScale", 1f);
                material.SetFloat("_SpikeSpringStrength", 120f);
                RenderTexture spring = (RenderTexture)runtime.Get("_springCurrent");
                RenderTexture previous = RenderTexture.active;
                try
                {
                    RenderTexture.active = spring;
                    GL.Clear(false, true, new Color(0.4f, 0f, 0f, 0f));
                }
                finally
                {
                    RenderTexture.active = previous;
                }

                // The render samples have identical velocities. Only the resolved physics kick drives this frame.
                runtime.Invoke("SetPrimitiveMotion", Vector3.zero, Vector3.zero);
                runtime.Invoke("RecordPrimitivePhysicsImpulse", Vector3.down * kick, Vector3.zero);
                runtime.Invoke("AdvancePrimitiveSimulation", 1.01f / 120f);
                return (runtime.Count, FerrofluidValidationRuntime.Read((Texture)runtime.Get("_restSurface")),
                    FerrofluidValidationRuntime.Read((Texture)runtime.Get("_siteVelocity")),
                    FerrofluidValidationRuntime.Read((Texture)runtime.Get("_springCurrent")));
            }
        }

        private static void CasePrimitiveMagnetSweep(string shape)
        {
            bool cube = shape == "RoundedCube";
            using FerrofluidValidationRuntime reference = CreatePrimitive(0f);
            using FerrofluidValidationRuntime shifted = CreatePrimitive(45f);
            float maxPositionDelta = 0f;
            for (int frame = -12; frame <= 12; frame++)
            {
                Vector3 direction = cube
                    ? new Vector3(0.47f + (frame * 0.012f), 0.31f, -0.47f + (frame * 0.012f)).normalized
                    : new Vector3(frame * 0.02f, frame * -0.014f, 1f).normalized;
                float radius = 0.5f;
                if (cube)
                {
                    const float p = 5.12f;
                    radius /= Mathf.Pow(Mathf.Pow(Mathf.Abs(direction.x), p) + Mathf.Pow(Mathf.Abs(direction.y), p)
                        + Mathf.Pow(Mathf.Abs(direction.z), p), 1f / p);
                }

                Step(reference, direction * radius, direction);
                Step(shifted, direction * radius, direction);
                Vector3[] positions = reference.ReadSitePositions();
                Vector3[] shiftedPositions = shifted.ReadSitePositions();
                for (int site = 0; site < reference.Count; site++)
                    maxPositionDelta = Mathf.Max(maxPositionDelta, Vector3.Distance(positions[site], shiftedPositions[site]));
            }

            Debug.Log($"[FerrofluidMomentumValidation] {shape} magnet sweep chart-yaw position delta={maxPositionDelta:F7}");
            AssertTrue(maxPositionDelta < 0.002f, $"Changing the chart yaw must preserve {shape} magnet response across folds.");

            FerrofluidValidationRuntime CreatePrimitive(float yaw)
            {
                object config = FerrofluidValidationRuntime.CreateConfig();
                FerrofluidValidationRuntime.SetConfig(config, "FerrofluidSphereChartYaw", yaw);
                FerrofluidValidationRuntime runtime = new(shape, config);
                if (cube && yaw == 0f)
                {
                    Vector2Int lattice = new((int)runtime.Get("_fieldColumns"), (int)runtime.Get("_fieldRows"));
                    runtime.Invoke("BakePrimitiveHomes", lattice, 0.48f, yaw);
                    ((Material)runtime.Get("_surfaceMaterial")).SetVector("_PrimitiveYawCosSin", Vector2.right);
                }

                return runtime;
            }

            static void Step(FerrofluidValidationRuntime runtime, Vector3 point, Vector3 direction)
            {
                runtime.Invoke("UpdatePrimitiveFrame", 1f, point + (direction * 0.14f), point, 1f,
                    Vector3.zero, 0f, Vector3.zero, Vector3.zero, 1f);
                runtime.Invoke("AdvancePrimitiveSimulation", 1f / 120f);
            }
        }

        private static void CaseLinearImpulse(Shader shader, int shape, List<UnityEngine.Object> resources)
        {
            Fixture fixture = new(shader, shape, resources, zeroForce: true);
            Color[] baseline = fixture.ReadSites();
            int sideIndex = fixture.NearestSite(new Vector3(0.5f, 0f, 0f), baseline);
            fixture.SetMomentum(Matrix4x4.identity, new Vector3(0f, -0.05f, 0f), Vector3.zero, Vector3.zero);
            fixture.Integrate(1);
            Color[] after = fixture.ReadSites();
            Vector3 displacement = new(after[sideIndex].r - baseline[sideIndex].r, after[sideIndex].g - baseline[sideIndex].g, after[sideIndex].b - baseline[sideIndex].b);
            float expectedY = -0.05f * 0.28f * DeltaTimeSeconds;
            AssertClose(
                expectedY,
                displacement.y,
                (Mathf.Abs(expectedY) * 0.05f) + 0.000002f,
                $"side displacement should track the impulse gain ({displacement.y:F6} vs {expectedY:F6})");
        }

        private static void CaseAngularLinearEquivalence(Shader shader, List<UnityEngine.Object> resources)
        {
            // An angular stop releasing cross(omega, p) must move a site identically to a linear
            // impulse of the same velocity: one body-surface delta, one 0.28 gain.
            Vector3 omega = new(0f, Mathf.PI * 4f, 0f);
            foreach (int shape in new[] { 1, 2 })
            {
                string label = shape == 1 ? "cube" : "sphere";
                foreach (Vector3 target in new[] { new Vector3(0.5f, 0f, 0.05f), new Vector3(0.45f, 0.2f, 0.05f), new Vector3(0f, 0.48f, 0.15f) })
                {
                    Fixture angular = new(shader, shape, resources, zeroForce: true);
                    Fixture linear = new(shader, shape, resources, zeroForce: true);
                    Color[] baseline = angular.ReadSites();
                    int sideIndex = angular.NearestSite(target, baseline);
                    Vector3 site = new(baseline[sideIndex].r, baseline[sideIndex].g, baseline[sideIndex].b);
                    Vector3 equivalentLinear = Vector3.Cross(omega, site);
                    angular.SetMomentum(Matrix4x4.identity, Vector3.zero, omega, Vector3.zero);
                    angular.Integrate(1);
                    Color[] angularAfter = angular.ReadSites();
                    linear.SetMomentum(Matrix4x4.identity, equivalentLinear, Vector3.zero, Vector3.zero);
                    linear.Integrate(1);
                    Color[] linearAfter = linear.ReadSites();
                    Vector3 angularDelta = new(
                        angularAfter[sideIndex].r - baseline[sideIndex].r,
                        angularAfter[sideIndex].g - baseline[sideIndex].g,
                        angularAfter[sideIndex].b - baseline[sideIndex].b);
                    Vector3 linearDelta = new(
                        linearAfter[sideIndex].r - baseline[sideIndex].r,
                        linearAfter[sideIndex].g - baseline[sideIndex].g,
                        linearAfter[sideIndex].b - baseline[sideIndex].b);
                    float error = Vector3.Distance(angularDelta, linearDelta)
                        / Mathf.Max(linearDelta.magnitude, 0.000001f);
                    AssertTrue(
                        linearDelta.sqrMagnitude > 0.000000001f && error < 0.05f,
                        $"the {label} angular stop must vector-match the equivalent linear impulse (angular={angularDelta} linear={linearDelta} error={error:F3})");
                }
            }
        }

        private static void CasePolarCoverage(Shader shader, int shape, float speed, List<UnityEngine.Object> resources)
        {
            Fixture coupled = new(shader, shape, resources, false, production: true);
            Fixture noPressure = new(shader, shape, resources, false, production: true);
            noPressure.SetPressure(0f);
            coupled.Integrate(300);
            noPressure.Integrate(300);
            Color[] rest = coupled.ReadSites();
            CountRegions(rest, out int restTop, out int restBottom, out int restEquator);
            int minTop = restTop;
            int minBottom = restBottom;
            int maxEquator = restEquator;
            float maxPressureEffect = 0f;
            float maxTravel = 0f;
            float peakDeparture = 0f;
            float omega = speed * 2f * Mathf.PI;
            Matrix4x4 frame = Matrix4x4.Rotate(Quaternion.AngleAxis(-omega * DeltaTimeSeconds * Mathf.Rad2Deg, Vector3.up));
            for (int step = 0; step < 240; step++)
            {
                Vector3 previousOmega = step == 0 ? Vector3.zero : Vector3.up * omega;
                coupled.SetMomentum(frame, Vector3.zero, previousOmega, Vector3.up * omega);
                noPressure.SetMomentum(frame, Vector3.zero, previousOmega, Vector3.up * omega);
                coupled.Integrate(1);
                noPressure.Integrate(1);
                Color[] sites = coupled.ReadSites();
                Color[] control = noPressure.ReadSites();
                CountRegions(sites, out int top, out int bottom, out int equator);
                minTop = Mathf.Min(minTop, top);
                minBottom = Mathf.Min(minBottom, bottom);
                maxEquator = Mathf.Max(maxEquator, equator);
                AssertTrue(top > 0 && bottom > 0, $"spin cleared a pole at tick {step}: top={top} bottom={bottom}");
                float departure = 0f;
                for (int index = 0; index < sites.Length; index++)
                {
                    Vector3 at = Position(sites[index]);
                    maxTravel = Mathf.Max(maxTravel, Vector3.Distance(at, coupled.HomePositions[index]));
                    maxPressureEffect = Mathf.Max(maxPressureEffect, Vector3.Distance(at, Position(control[index])));
                    departure += Vector3.Distance(at, Position(rest[index]));
                }

                peakDeparture = Mathf.Max(peakDeparture, departure / sites.Length);
            }

            coupled.SetMomentum(Matrix4x4.identity, Vector3.zero, Vector3.up * omega, Vector3.zero);
            coupled.Integrate(1);
            coupled.SetMomentum(Matrix4x4.identity, Vector3.zero, Vector3.zero, Vector3.zero);
            coupled.Integrate(600);
            Color[] recovered = coupled.ReadSites();
            float recoveryDeparture = 0f;
            for (int index = 0; index < recovered.Length; index++)
                recoveryDeparture += Vector3.Distance(Position(recovered[index]), Position(rest[index])) / recovered.Length;

            Debug.Log(
                $"[FerrofluidMomentumValidation] shape={shape} speed={speed} count={rest.Length} poles={restTop}/{restBottom}->{minTop}/{minBottom} equator={restEquator}->{maxEquator} pressureDelta={maxPressureEffect:F6} travel={maxTravel:F6}/{coupled.MaximumTravel:F6} departure={peakDeparture:F6}->{recoveryDeparture:F6}");
            AssertTrue(maxTravel <= coupled.MaximumTravel + 0.001f, "spinning must obey the same cumulative travel limit as linear motion");
            AssertTrue(minTop < restTop && minBottom < restBottom, "spinning should reduce, but not empty, both polar populations");
            AssertTrue(maxEquator > restEquator, "outward flow must compress the equatorial band");
            AssertTrue(maxPressureEffect > 0.0001f, "real neighbor pressure must affect the spinning lattice");
            AssertTrue(recoveryDeparture < peakDeparture * 0.5f, "elasticity must recover the lattice after the instantaneous stop");
        }

        private static void CountRegions(Color[] sites, out int top, out int bottom, out int equator)
        {
            top = 0;
            bottom = 0;
            equator = 0;
            foreach (Color site in sites)
            {
                if (site.g > 0.35f)
                    top++;
                if (site.g < -0.35f)
                    bottom++;
                if (Mathf.Abs(site.g) < 0.15f)
                    equator++;
            }
        }

        private static void CaseRotatingFrameCoriolis(Shader shader, int shape, List<UnityEngine.Object> resources)
        {
            Fixture fixture = new(shader, shape, resources, true, new[] { new Vector3(0.5f, 0.2f, 0.15f) });
            fixture.SetDeltaTime(0.001f);
            fixture.SetMomentum(Matrix4x4.identity, new Vector3(0.2f, 0.4f, -0.3f), Vector3.zero, Vector3.zero);
            fixture.Integrate(1);
            Vector3 before = Position(fixture.ReadSites()[0]);
            Vector3 oldVelocity = fixture.ReadVelocities()[0];
            Vector3 omega = new(0f, 8f, 0f);
            Matrix4x4 frame = Matrix4x4.Rotate(Quaternion.AngleAxis(-8f * 0.001f * Mathf.Rad2Deg, Vector3.up));
            fixture.SetMomentum(frame, Vector3.zero, omega, omega);
            fixture.Integrate(1);
            Vector3 after = Position(fixture.ReadSites()[0]);
            Vector3 normal = fixture.SurfaceNormal(after);
            Vector3 expected = frame.MultiplyVector(oldVelocity)
                + (0.28f * (frame.MultiplyVector(Vector3.Cross(omega, before)) - Vector3.Cross(omega, after)));
            expected -= normal * Vector3.Dot(expected, normal);
            Vector3 actual = fixture.ReadVelocities()[0];
            AssertTrue(Vector3.Distance(before, after) > 0.00001f, "the rotating-frame test requires a moving site");
            AssertTrue(Vector3.Distance(actual, expected) < 0.00008f, $"relative velocity must include the new surface location: actual={actual:F6} expected={expected:F6}");
        }

        private static void CasePersistence(Shader shader, int shape, List<UnityEngine.Object> resources)
        {
            Fixture fixture = new(shader, shape, resources, zeroForce: true);
            int sideIndex = fixture.NearestSite(new Vector3(0.5f, 0f, 0f), fixture.ReadSites());
            fixture.SetMomentum(Matrix4x4.identity, new Vector3(0f, -0.05f, 0f), Vector3.zero, Vector3.zero);
            fixture.Integrate(1);
            Color[] moved = fixture.ReadSites();
            fixture.SetMomentum(Matrix4x4.identity, Vector3.zero, Vector3.zero, Vector3.zero);
            fixture.Integrate(1);
            Color[] persisted = fixture.ReadSites();
            float secondStep = persisted[sideIndex].g - moved[sideIndex].g;
            AssertTrue(
                secondStep < 0f,
                $"momentum must keep the same sign after inputs clear (step={secondStep:F6})");
        }

        private static void CaseTopBottom(Shader shader, int shape, List<UnityEngine.Object> resources)
        {
            Fixture fixture = new(shader, shape, resources, zeroForce: true);
            Color[] baseline = fixture.ReadSites();
            int topIndex = fixture.NearestSite(new Vector3(0f, 0.5f, 0f), baseline);
            int bottomIndex = fixture.NearestSite(new Vector3(0f, -0.5f, 0f), baseline);
            fixture.SetMomentum(Matrix4x4.identity, new Vector3(0f, -0.05f, 0f), Vector3.zero, Vector3.zero);
            fixture.Integrate(1);
            Color[] after = fixture.ReadSites();
            float topDrift = Mathf.Abs(after[topIndex].g - baseline[topIndex].g);
            float bottomDrift = Mathf.Abs(after[bottomIndex].g - baseline[bottomIndex].g);
            AssertTrue(
                topDrift < 0.0001f && bottomDrift < 0.0001f,
                $"a vertical impulse must not push bases off the surface at the poles (top={topDrift:F6} bottom={bottomDrift:F6})");
        }

        private static void CaseRoll(Shader shader, int shape, List<UnityEngine.Object> resources)
        {
            Fixture fixture = new(shader, shape, resources, zeroForce: false);
            Color[] baseline = fixture.ReadSites();
            int sideIndex = fixture.NearestSite(new Vector3(0.5f, 0f, 0f), baseline);
            Quaternion rotation = Quaternion.identity;
            float omega = 3f * Mathf.Deg2Rad / DeltaTimeSeconds;

            // A real roll: each step carries its actual delta rotation and steady angular velocity.
            for (int step = 0; step < 30; step++)
            {
                Quaternion nextRotation = Quaternion.Euler(0f, 0f, 3f) * rotation;
                Matrix4x4 frame = Matrix4x4.Rotate(Quaternion.Inverse(nextRotation) * rotation);
                fixture.SetMomentum(
                    frame,
                    Vector3.zero,
                    new Vector3(0f, 0f, step == 0 ? 0f : omega),
                    new Vector3(0f, 0f, omega));
                fixture.Integrate(1);
                rotation = nextRotation;
            }

            Color[] rolled = fixture.ReadSites();
            float rollMoved = Vector3.Distance(
                new Vector3(baseline[sideIndex].r, baseline[sideIndex].g, baseline[sideIndex].b),
                new Vector3(rolled[sideIndex].r, rolled[sideIndex].g, rolled[sideIndex].b));
            AssertTrue(
                rollMoved > 0.002f,
                $"a real 90 degree roll must transport the side base (moved={rollMoved:F4})");

            // Stopping the body: Rrel*cross(omegaPrev, p) keeps the rotational momentum signed.
            fixture.SetMomentum(
                Matrix4x4.identity,
                Vector3.zero,
                new Vector3(0f, 0f, omega),
                Vector3.zero);
            fixture.Integrate(1);
            Color[] stopped = fixture.ReadSites();
            float stopDelta = stopped[sideIndex].g - rolled[sideIndex].g;
            AssertTrue(
                Mathf.Abs(stopDelta) > 0.00005f,
                $"stopping the rotation must release retained momentum (delta={stopDelta:F6})");
        }

        private static void CaseFreefallImpact(Shader shader, int shape, List<UnityEngine.Object> resources)
        {
            Fixture fixture = new(shader, shape, resources, zeroForce: false);
            Color[] baseline = fixture.ReadSites();
            int sideIndex = fixture.NearestSite(new Vector3(0.5f, 0f, 0f), baseline);

            // Freefall adds +9.8dt upward relative response; the impact reversal is stronger.
            fixture.SetMomentum(Matrix4x4.identity, new Vector3(0f, 9.8f * DeltaTimeSeconds, 0f), Vector3.zero, Vector3.zero);
            fixture.Integrate(1);
            Color[] falling = fixture.ReadSites();
            float fallDelta = falling[sideIndex].g - baseline[sideIndex].g;
            fixture.SetMomentum(Matrix4x4.identity, new Vector3(0f, -0.3f, 0f), Vector3.zero, Vector3.zero);
            fixture.Integrate(1);
            Color[] impacted = fixture.ReadSites();
            float impactDelta = impacted[sideIndex].g - falling[sideIndex].g;
            AssertTrue(
                fallDelta > 0f && impactDelta < 0f,
                $"freefall lifts and impact drops the side base (fall={fallDelta:F6} impact={impactDelta:F6})");

            // The production spring restores bases toward home once inputs stop.
            fixture.SetMomentum(Matrix4x4.identity, Vector3.zero, Vector3.zero, Vector3.zero);
            fixture.Integrate(400);
            Color[] recovered = fixture.ReadSites();
            float residual = Vector3.Distance(
                new Vector3(baseline[sideIndex].r, baseline[sideIndex].g, baseline[sideIndex].b),
                new Vector3(recovered[sideIndex].r, recovered[sideIndex].g, recovered[sideIndex].b));
            float peak = Mathf.Abs(impactDelta) + Mathf.Abs(fallDelta);
            AssertTrue(
                residual < peak * 0.5f,
                $"the elastic spring must restore the displaced base (residual={residual:F4} peak={peak:F4})");
        }

        private static void CaseCadence(Shader shader, int shape, List<UnityEngine.Object> resources)
        {
            float[] displacements = new float[3];
            int[] steps = { 1, 2, 4 };
            for (int run = 0; run < steps.Length; run++)
            {
                Fixture fixture = new(shader, shape, resources, zeroForce: true);
                Color[] baseline = fixture.ReadSites();
                int sideIndex = fixture.NearestSite(new Vector3(0.5f, 0f, 0f), baseline);
                fixture.SetDeltaTime(DeltaTimeSeconds / steps[run]);
                for (int step = 0; step < steps[run]; step++)
                {
                    Vector3 impulse = step == 0 ? new Vector3(0f, -0.05f, 0f) : Vector3.zero;
                    fixture.SetMomentum(Matrix4x4.identity, impulse, Vector3.zero, Vector3.zero);
                    fixture.Integrate(1);
                }

                Color[] after = fixture.ReadSites();
                displacements[run] = after[sideIndex].g - baseline[sideIndex].g;
            }

            float largest = Mathf.Max(Mathf.Abs(displacements[0] - displacements[1]), Mathf.Abs(displacements[0] - displacements[2]));
            AssertTrue(
                displacements[0] < -0.00005f && largest < 0.000005f,
                $"the same integrated impulse must not depend on the step count ({displacements[0]:F6}/{displacements[1]:F6}/{displacements[2]:F6})");
        }

        private static void CaseSpinImpulse(Shader shader, int shape, List<UnityEngine.Object> resources)
        {
            Vector3[] directions = { new(1f, 0.03f, 0.04f), new(0.03f, 1f, 0.04f) };
            Fixture start = new(shader, shape, resources, true, directions);
            Color[] before = start.ReadSites();
            start.SetMomentum(Matrix4x4.identity, Vector3.zero, Vector3.zero, Vector3.forward);
            start.Integrate(1);
            Color[] after = start.ReadSites();
            AssertTrue(after[0].g < before[0].g, "starting positive Z rotation must leave +X spikes behind toward -Y");
            AssertTrue(after[1].r > before[1].r, "the same rotation must leave +Y spikes behind toward +X");

            Fixture stop = new(shader, shape, resources, true, directions);
            before = stop.ReadSites();
            stop.SetMomentum(Matrix4x4.identity, Vector3.zero, Vector3.forward, Vector3.zero);
            stop.Integrate(1);
            after = stop.ReadSites();
            AssertTrue(after[0].g > before[0].g, "stopping positive Z rotation must preserve +Y momentum on +X");
            AssertTrue(after[1].r < before[1].r, "stopping positive Z rotation must preserve -X momentum on +Y");

            // After a clockwise quarter-turn the local +Y face is the world's right face.
            Fixture landed = new(shader, shape, resources, true, directions);
            before = landed.ReadSites();
            landed.SetMomentum(Matrix4x4.identity, Vector3.zero, -Vector3.forward, Vector3.zero);
            landed.Integrate(1);
            after = landed.ReadSites();
            Quaternion orientation = Quaternion.Euler(0f, 0f, -90f);
            Vector3 worldStep = orientation * (Position(after[1]) - Position(before[1]));
            AssertTrue(worldStep.y < -0.0001f, "the newly vertical right face must keep downward world momentum after landing");
        }

        private static void CaseTravelBound(Shader shader, int shape, List<UnityEngine.Object> resources)
        {
            Fixture fixture = new(shader, shape, resources, false);
            Color[] before = fixture.ReadSites();
            fixture.SetMomentum(Matrix4x4.identity, new Vector3(0f, -100f, 0f), Vector3.zero, Vector3.zero);
            fixture.Integrate(1);
            fixture.SetMomentum(Matrix4x4.identity, Vector3.zero, Vector3.zero, Vector3.zero);
            for (int step = 0; step < 60; step++)
            {
                fixture.Integrate(1);
                Color[] after = fixture.ReadSites();
                for (int index = 0; index < before.Length; index++)
                {
                    Vector3 position = Position(after[index]);
                    float exponent = shape == 2 ? 2f : Mathf.Lerp(8f, 2f, 0.48f);
                    float radius = Mathf.Pow(
                        Mathf.Pow(Mathf.Abs(position.x), exponent)
                        + Mathf.Pow(Mathf.Abs(position.y), exponent)
                        + Mathf.Pow(Mathf.Abs(position.z), exponent),
                        1f / exponent);
                    AssertClose(0.5f, radius, 0.0001f, "bases must remain on the rigid primitive");
                    AssertTrue(
                        Vector3.Distance(position, Position(before[index])) <= fixture.MaximumTravel + 0.0001f,
                        "hard impacts must respect the magnetic travel bound");
                }
            }
        }

        private static void CaseEdgeFlow(Shader shader, List<UnityEngine.Object> resources)
        {
            Vector3[] directions =
            {
                new(0.5f, -0.48f, 0.025f), new(0.48f, -0.5f, 0.025f),
                new(0.48f, 0.5f, 0.025f), new(0.5f, 0.48f, 0.025f),
                new(-0.5f, -0.48f, 0.025f), new(-0.48f, -0.5f, 0.025f),
                new(-0.48f, 0.5f, 0.025f), new(-0.5f, 0.48f, 0.025f),
            };
            Fixture coupled = new(shader, 1, resources, false, directions);
            Fixture uncoupled = new(shader, 1, resources, false, directions);
            coupled.EnableNeighbors(resources);
            // Measure impact compression from pressure equilibrium, not an initially overlapping pair.
            coupled.Integrate(300);
            uncoupled.Integrate(300);
            Color[] before = coupled.ReadSites();
            float initialGap = Vector3.Distance(Position(before[0]), Position(before[1]));
            bool bottomCrossed = false;
            bool topCrossed = false;
            float minimumGap = initialGap;
            float maximumNeighborEffect = 0f;
            coupled.SetMomentum(Matrix4x4.identity, Vector3.down * 4f, Vector3.zero, Vector3.zero);
            uncoupled.SetMomentum(Matrix4x4.identity, Vector3.down * 4f, Vector3.zero, Vector3.zero);
            for (int step = 0; step < 24; step++)
            {
                coupled.Integrate(1);
                uncoupled.Integrate(1);
                Color[] after = coupled.ReadSites();
                Color[] control = uncoupled.ReadSites();
                bottomCrossed |= -after[0].g > Mathf.Abs(after[0].r);
                topCrossed |= after[2].r > Mathf.Abs(after[2].g);
                minimumGap = Mathf.Min(minimumGap, Vector3.Distance(Position(after[0]), Position(after[1])));
                for (int index = 0; index < directions.Length; index++)
                    maximumNeighborEffect = Mathf.Max(maximumNeighborEffect, Vector3.Distance(Position(after[index]), Position(control[index])));

                coupled.SetMomentum(Matrix4x4.identity, Vector3.zero, Vector3.zero, Vector3.zero);
                uncoupled.SetMomentum(Matrix4x4.identity, Vector3.zero, Vector3.zero, Vector3.zero);
            }

            Debug.Log($"[FerrofluidMomentumValidation] edge gap={initialGap:F6}->{minimumGap:F6} neighborEffect={maximumNeighborEffect:F6} bottomCrossed={bottomCrossed} topCrossed={topCrossed}");
            AssertTrue(bottomCrossed, "side sites must flow across the lower edge onto the bottom face");
            AssertTrue(topCrossed, "top-edge sites must flow onto the newly vacated side face");
            AssertTrue(minimumGap < initialGap * 0.98f, "incoming side sites must compress the bottom neighborhood");
            AssertTrue(maximumNeighborEffect > 0.00001f, "pressure and viscosity must affect actual site motion, not just render footprints");
        }

        private static Vector3 Position(Color value)
        {
            return new Vector3(value.r, value.g, value.b);
        }

        private static void AssertTrue(bool condition, string what)
        {
            if (!condition)
            {
                throw new Exception(what);
            }
        }

        private static void AssertClose(float expected, float actual, float tolerance, string what)
        {
            if (Mathf.Abs(expected - actual) >= tolerance)
            {
                throw new Exception($"{what}: expected {expected:F6}, actual {actual:F6}");
            }
        }

        private sealed class Fixture
        {
            private readonly int Stride;
            private readonly int _shape;
            private readonly float _roundness;
            private readonly float _yaw;

            private readonly Material _material;
            private readonly FerrofluidValidationRuntime _runtime;
            private readonly RenderTexture _siteSurface;
            private RenderTexture _current;
            private RenderTexture _next;
            private RenderTexture _densityPressure;
            private RenderTexture _force;
            private readonly int _count;

            internal float MaximumTravel { get; private set; } = 0.5f;

            internal Vector3[] HomePositions { get; private set; }

            internal Fixture(
                Shader shader,
                int shape,
                List<UnityEngine.Object> resources,
                bool zeroForce,
                Vector3[] directions = null,
                bool production = false)
            {
                _shape = shape;
                _roundness = 0.48f;
                if (production)
                {
                    // The bake owns several coupled textures. Use its constructor instead of a partially initialized object.
                    FerrofluidValidationRuntime runtime = new(
                        shape == 1 ? "RoundedCube" : "Sphere",
                        FerrofluidValidationRuntime.CreateConfig());
                    _runtime = runtime;
                    RuntimeFixtures.Add(runtime);
                    _count = runtime.Count;
                    Stride = (int)runtime.Get("_particleTextureSize");
                    _material = (Material)runtime.Get("_simulationMaterial");
                    _siteSurface = (RenderTexture)runtime.Get("_siteSurface");
                    _current = (RenderTexture)runtime.Get("_currentState");
                    _next = (RenderTexture)runtime.Get("_nextState");
                    _densityPressure = (RenderTexture)runtime.Get("_densityPressure");
                    _force = (RenderTexture)runtime.Get("_force");
                    _roundness = _material.GetFloat("_SurfaceRoundness");
                    Vector4 yaw = _material.GetVector("_PrimitiveYawCosSin");
                    _yaw = Mathf.Atan2(yaw.y, yaw.x) * Mathf.Rad2Deg;
                    HomePositions = runtime.ReadHomes();
                    _material.SetFloat("_DeltaTimeMilliseconds", DeltaTimeSeconds * 1000f);
                    SetMomentum(Matrix4x4.identity, Vector3.zero, Vector3.zero, Vector3.zero);
                    return;
                }

                Stride = 8;
                _count = directions == null ? Stride * Stride : directions.Length;
                _material = new Material(shader);
                _material.EnableKeyword("FERROFLUID_BRUTE_FORCE_HEIGHT_MAP");
                resources.Add(_material);
                Texture2D rest = new(Stride, Stride, TextureFormat.RGBAFloat, false, true)
                {
                    filterMode = FilterMode.Point,
                };
                resources.Add(rest);
                Color[] restPixels = new Color[Stride * Stride];
                for (int index = 0; index < _count; index++)
                {
                    int x = index % Stride;
                    int y = index / Stride;
                    Vector2 chart = directions == null
                        ? new Vector2((((x + 0.5f) / Stride) * 2f) - 1f, (((y + 0.5f) / Stride) * 2f) - 1f)
                        : Encode(directions[index]);
                    restPixels[index] = new Color(chart.x, chart.y, 0f, 0f);
                }

                rest.SetPixels(restPixels);
                rest.Apply(false, false);
                Texture2D springState = new(Stride, Stride, TextureFormat.RGBAFloat, false, true)
                {
                    filterMode = FilterMode.Point,
                };
                resources.Add(springState);
                Color[] springPixels = new Color[Stride * Stride];
                for (int index = 0; index < springPixels.Length; index++)
                {
                    springPixels[index] = new Color(0.4f, 0.5f, 0.5f, 0.4f);
                }

                springState.SetPixels(springPixels);
                springState.Apply(false, false);
                _current = CreateRenderTexture(Stride, resources);
                _next = CreateRenderTexture(Stride, resources);
                _siteSurface = CreateRenderTexture(Stride, resources);
                RenderTexture restSurface = CreateRenderTexture(Stride, resources);
                Graphics.Blit(rest, _current);
                _material.SetInt("_ParticleCount", _count);
                _material.SetInt("_ParticleTextureSize", Stride);
                _material.SetFloat("_SurfaceShapeMode", shape);
                _material.SetFloat("_SurfaceRoundness", 0.48f);
                _material.SetVector("_PrimitiveYawCosSin", new Vector2(1f, 0f));
                _material.SetVector("_DomainScale", new Vector2(15.36f, 15.36f));
                _material.SetFloat("_H", 1f);
                _material.SetFloat("_PointerRadius", 5.1f);
                _material.SetFloat("_MaximumSlide", 4.1f);
                _material.SetFloat("_SlideFraction", 0.5f);
                _material.SetFloat("_SlideFalloffExponent", 0.7f);
                _material.SetFloat("_Elasticity", zeroForce ? 0f : 80f);
                _material.SetFloat("_Damping", zeroForce ? 0f : 7f);
                _material.SetFloat("_PrimitiveSpikeSpacing", 0.16f);
                _material.SetFloat("_PrimitiveCellMetric", 0.64f * 0.26f / 1.4f);
                _material.SetFloat("_DeltaTimeMilliseconds", DeltaTimeSeconds * 1000f);
                _material.SetFloat("_SpikesEnabled", 1f);
                _material.SetFloat("_PointerStrength", 0f);
                _material.SetFloat("_SecondaryMagneticFieldStrength", 0f);
                _material.SetTexture("_RestPositionTex", rest);
                _material.SetTexture("_SpringStateTex", springState);
                _material.SetTexture("_DensityPressureTex", Texture2D.whiteTexture);
                _material.SetTexture("_ForceTex", Texture2D.blackTexture);
                _material.SetTexture("_SiteSurfaceTex", _siteSurface);
                _material.SetTexture("_RestSurfaceTex", restSurface);
                _material.SetTexture("_StateTex", _current);
                Graphics.Blit(Texture2D.blackTexture, restSurface, _material, 6);
                Graphics.Blit(Texture2D.blackTexture, _siteSurface, _material, 4);
                Color[] homes = ReadSites();
                HomePositions = new Vector3[homes.Length];
                for (int index = 0; index < homes.Length; index++)
                    HomePositions[index] = Position(homes[index]);
                if (directions != null && directions.Length > 1)
                {
                    // Explicit samples need their actual rest spacing, not the coarser eight-by-eight grid spacing.
                    _material.SetFloat("_PrimitiveSpikeSpacing", FerrofluidSurfaceDistribution.MeanSpacing(HomePositions));
                    Graphics.Blit(Texture2D.blackTexture, restSurface, _material, 6);
                    Graphics.Blit(Texture2D.blackTexture, _siteSurface, _material, 4);
                }

                SetMomentum(Matrix4x4.identity, Vector3.zero, Vector3.zero, Vector3.zero);
            }

            internal void SetPressure(float pressure) => _material.SetFloat("_GasConstant", pressure);

            internal Vector3 SurfaceNormal(Vector3 point)
            {
                float exponent = _shape == 2 ? 2f : Mathf.Lerp(8f, 2f, _roundness);
                return new Vector3(
                    Mathf.Sign(point.x) * Mathf.Pow(Mathf.Abs(point.x), exponent - 1f),
                    Mathf.Sign(point.y) * Mathf.Pow(Mathf.Abs(point.y), exponent - 1f),
                    Mathf.Sign(point.z) * Mathf.Pow(Mathf.Abs(point.z), exponent - 1f)).normalized;
            }

            internal Vector3[] ReadVelocities()
            {
                Color[] states = ReadTexture(_current);
                Vector3[] velocities = new Vector3[_count];
                const float epsilon = 0.0002f;
                for (int index = 0; index < _count; index++)
                {
                    Vector2 chart = new(states[index].r, states[index].g);
                    Vector3 jx = (SurfaceAt(chart + Vector2.right * epsilon) - SurfaceAt(chart - Vector2.right * epsilon)) / (2f * epsilon);
                    Vector3 jy = (SurfaceAt(chart + Vector2.up * epsilon) - SurfaceAt(chart - Vector2.up * epsilon)) / (2f * epsilon);
                    velocities[index] = jx * states[index].b + jy * states[index].a;
                }

                return velocities;
            }

            private Vector3 SurfaceAt(Vector2 chart)
            {
                Vector3 direction = new(chart.x, 1f - Mathf.Abs(chart.x) - Mathf.Abs(chart.y), chart.y);
                float fold = Mathf.Clamp01(-direction.y);
                direction.x += direction.x >= 0f ? -fold : fold;
                direction.z += direction.z >= 0f ? -fold : fold;
                direction = Quaternion.AngleAxis(_yaw, Vector3.up) * direction;
                float exponent = _shape == 2 ? 2f : Mathf.Lerp(8f, 2f, _roundness);
                float norm = Mathf.Pow(
                    Mathf.Pow(Mathf.Abs(direction.x), exponent)
                    + Mathf.Pow(Mathf.Abs(direction.y), exponent)
                    + Mathf.Pow(Mathf.Abs(direction.z), exponent),
                    1f / exponent);
                return direction * (0.5f / norm);
            }

            internal void SetDeltaTime(float seconds)
            {
                _material.SetFloat("_DeltaTimeMilliseconds", seconds * 1000f);
            }

            internal void EnableNeighbors(List<UnityEngine.Object> resources)
            {
                _densityPressure = CreateRenderTexture(Stride, resources);
                _force = CreateRenderTexture(Stride, resources);
                _material.SetFloat("_HSQ", 1f);
                _material.SetFloat("_Mass", 1.86f);
                _material.SetFloat("_RestDensity", 2f);
                _material.SetFloat("_GasConstant", 37f);
                _material.SetFloat("_Viscosity", 8.7f);
                _material.SetFloat("_Poly6", 315f / (64f * Mathf.PI));
                _material.SetFloat("_SpikyGradient", -45f / Mathf.PI);
                _material.SetFloat("_ViscosityLaplacian", 45f / Mathf.PI);
            }

            internal void SetMomentum(
                Matrix4x4 frameRotation,
                Vector3 linearVelocityDelta,
                Vector3 previousAngularVelocity,
                Vector3 angularVelocity)
            {
                _material.SetMatrix("_PrimitiveFrameRotation", frameRotation);
                _material.SetVector("_PrimitiveLinearVelocityDelta", linearVelocityDelta);
                _material.SetVector("_PrimitivePreviousAngularVelocity", previousAngularVelocity);
                _material.SetVector("_PrimitiveAngularVelocity", angularVelocity);
            }

            internal void Integrate(int steps)
            {
                for (int step = 0; step < steps; step++)
                {
                    if (_densityPressure != null)
                    {
                        Graphics.Blit(Texture2D.blackTexture, _densityPressure, _material, 0);
                        _material.SetTexture("_DensityPressureTex", _densityPressure);
                        Graphics.Blit(Texture2D.blackTexture, _force, _material, 1);
                        _material.SetTexture("_ForceTex", _force);
                    }

                    Graphics.Blit(Texture2D.blackTexture, _next, _material, 2);
                    ( _current, _next ) = ( _next, _current );
                    _material.SetTexture("_StateTex", _current);
                    if (_runtime != null)
                        _runtime.Invoke("RenderSiteKinematics");
                    else
                        Graphics.Blit(Texture2D.blackTexture, _siteSurface, _material, 4);
                }
            }

            internal Color[] ReadSites()
            {
                return ReadTexture(_siteSurface);
            }

            private Color[] ReadTexture(RenderTexture texture)
            {
                RenderTexture active = RenderTexture.active;
                RenderTexture.active = texture;
                Texture2D output = new(Stride, Stride, TextureFormat.RGBAFloat, false, true)
                {
                    filterMode = FilterMode.Point,
                };
                output.ReadPixels(new Rect(0f, 0f, Stride, Stride), 0, 0);
                output.Apply();
                RenderTexture.active = active;
                Color[] allPixels = output.GetPixels();
                Color[] pixels = new Color[_count];
                Array.Copy(allPixels, pixels, _count);
                UnityEngine.Object.DestroyImmediate(output);
                return pixels;
            }

            private static Vector2 Encode(Vector3 direction)
            {
                direction /= Mathf.Abs(direction.x) + Mathf.Abs(direction.y) + Mathf.Abs(direction.z);
                Vector2 chart = new(direction.x, direction.z);
                if (direction.y < 0f)
                    chart = new Vector2((1f - Mathf.Abs(chart.y)) * Mathf.Sign(chart.x), (1f - Mathf.Abs(chart.x)) * Mathf.Sign(chart.y));

                return chart;
            }

            internal int NearestSite(Vector3 target, Color[] positions)
            {
                int best = 0;
                float bestDistance = float.MaxValue;
                for (int index = 0; index < positions.Length; index++)
                {
                    float distance = Vector3.Distance(
                        new Vector3(positions[index].r, positions[index].g, positions[index].b),
                        target);
                    if (distance < bestDistance)
                    {
                        best = index;
                        bestDistance = distance;
                    }
                }

                return best;
            }

            private static RenderTexture CreateRenderTexture(int size, List<UnityEngine.Object> resources)
            {
                RenderTexture texture = new(size, size, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear)
                {
                    filterMode = FilterMode.Point,
                };
                texture.Create();
                resources.Add(texture);
                return texture;
            }
        }
    }
}
