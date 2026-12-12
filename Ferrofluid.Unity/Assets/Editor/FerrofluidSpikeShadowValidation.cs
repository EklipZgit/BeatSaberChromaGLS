using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ChromaGLS.FerrofluidBundle
{
    // The analytic floor shadow can never show spike silhouette changes; the GPU mask
    // must. Off/on is toggled through the real surface material's _SpikesEnabled while the
    // seeded spring state is held fixed, so identical frames mean the mask path did not
    // render actual deformed geometry.
    public static class FerrofluidSpikeShadowValidation
    {
        private const int Resolution = 512;
        private const float FloorY = 0f;
        private static readonly string Output = Path.GetFullPath(
            Path.Combine(Application.dataPath, "..", "..", "..", "Scratch", "ferro-spike-shadows"));
        private static readonly Vector2 Slope = new(0.5f, 0.5f);

        public static void Run() => FerrofluidValidationRunner.Run(typeof(FerrofluidSpikeShadowValidation));

        private static void RunRuntime()
        {
            Directory.CreateDirectory(Output);
            List<Object> owned = new();
            RenderTexture previous = RenderTexture.active;
            try
            {
                Shader shadowShader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/FerrofluidFloorShadow.shader");
                Assembly plugin = FerrofluidValidationRuntime.CreateConfig().GetType().Assembly;
                Type shapeType = plugin.GetType("ChromaGLS.Settings.FerrofluidSurfaceShape", true)!;
                Type simType = plugin.GetType("ChromaGLS.Settings.FerrofluidGpuSimulation", true)!;
                Type shadowType = plugin.GetType("ChromaGLS.Settings.FerrofluidFloorShadow", true)!;
                ConstructorInfo six = shadowType.GetConstructor(
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                    null,
                    new[] { typeof(Transform), shapeType, typeof(float), typeof(Vector3), typeof(Shader), simType },
                    null);
                if (six == null)
                    throw new InvalidOperationException("FerrofluidFloorShadow is missing the simulation-backed constructor.");

                Camera camera = BuildCamera(owned, out GameObject cameraObject, out GameObject floorObject);
                RenderTexture target = new(Resolution, Resolution, 24, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
                target.Create();
                owned.Add(target);
                camera.targetTexture = target;

                ValidateOrientationTriangle(owned);
                ValidateShape("RoundedCube", six, shapeType, camera, target, owned);
                ValidateShape("Sphere", six, shapeType, camera, target, owned);

                cameraObject.SetActive(false);
                floorObject.SetActive(false);
                Debug.Log("[FerrofluidSpikeShadowValidation] PASS");
            }
            finally
            {
                RenderTexture.active = previous;
                foreach (Object item in owned)
                    Object.DestroyImmediate(item);
            }
        }

        private static void ValidateShape(
            string shapeName,
            ConstructorInfo ctor,
            Type shapeType,
            Camera camera,
            RenderTexture target,
            List<Object> owned)
        {
            object config = FerrofluidValidationRuntime.CreateConfig();
            using FerrofluidValidationRuntime runtime = new(shapeName, config);
            MeshRenderer body = (MeshRenderer)runtime.Get("_renderer");
            body.transform.position = new Vector3(0f, 0.45f, 0f);
            Material material = (Material)runtime.Get("_surfaceMaterial");
            runtime.Set("_renderEnabled", true);
            runtime.Invoke(
                "UpdatePrimitiveFrame",
                1f,
                new Vector3(0.18f, 0.7f, 0.12f),
                new Vector3(0.18f, 0.44f, 0.12f),
                1f,
                Vector3.zero,
                0f,
                Vector3.zero,
                Vector3.zero,
                1.6f);
            for (int index = 0; index < 240; index++)
                runtime.Invoke("AdvancePrimitiveSimulation", 1f / 120f);

            // Seed the actual spring state with a uniform tall spike so the silhouette
            // change is unambiguous; velocity stays zero.
            RenderTexture spring = (RenderTexture)runtime.Get("_springCurrent");
            if (spring == null)
                spring = (RenderTexture)material.GetTexture("_SpringStateTex");
            Texture2D seed = new(spring.width, spring.height, TextureFormat.RGBAFloat, false, true);
            Color[] uniform = new Color[spring.width * spring.height];
            for (int index = 0; index < uniform.Length; index++)
                uniform[index] = new Color(1.6f, 0f, 0f, 1f);
            seed.SetPixels(uniform);
            seed.Apply();
            Graphics.Blit(seed, spring);
            Object.DestroyImmediate(seed);

            // Height texels carry rest height in .r, the governing site index in .g, and
            // apex height in .a; seed them directly so the mask deformation is deterministic
            // even when the live particle sim has not produced a usable height field yet.
            RenderTexture heightMap = (RenderTexture)runtime.Get("_heightMap");
            Texture2D heightSeed = new(heightMap.width, heightMap.height, TextureFormat.RGBAFloat, false, true);
            Color[] heights = new Color[heightMap.width * heightMap.height];
            int particleCount = Math.Max(1, runtime.Count);
            for (int index = 0; index < heights.Length; index++)
                heights[index] = new Color(1f, index % particleCount, 0f, 1f);
            heightSeed.SetPixels(heights);
            heightSeed.Apply();
            Graphics.Blit(heightSeed, heightMap);
            Object.DestroyImmediate(heightSeed);
            material.SetFloat("_MagneticFieldStrength", 0.9f);
            material.SetFloat("_BulgeFieldStrength", 0.9f);
            material.SetVector("_MagneticFieldPosition", new Vector3(0.18f, 0.7f, 0.12f));
            material.SetFloat("_MagnetHeightAmplification", 1.6f);
            material.SetFloat("_BulgeAmplification", 1.6f);
            runtime.Invoke("RenderPrimitiveDeformation");

            // Seed varied site directions directly so the cached-deformation mask path sees
            // deterministic spikes even when the live site bake has not produced them yet.
            RenderTexture siteDeformation = (RenderTexture)runtime.Get("_siteDeformation");
            Texture2D siteSeed = new(siteDeformation.width, siteDeformation.height, TextureFormat.RGBAFloat, false, true);
            Color[] sites = new Color[siteDeformation.width * siteDeformation.height];
            for (int index = 0; index < sites.Length; index++)
            {
                Vector3 direction = new(Mathf.Sin(index * 0.7f), 1.2f, Mathf.Cos(index * 1.3f));
                direction.Normalize();
                sites[index] = new Color(direction.x, direction.y, direction.z, 0.5f);
            }

            siteSeed.SetPixels(sites);
            siteSeed.Apply();
            Graphics.Blit(siteSeed, siteDeformation);
            Object.DestroyImmediate(siteSeed);

            object shadow = ctor.Invoke(new object[]
            {
                body.transform,
                Enum.Parse(shapeType, shapeName),
                FloorY,
                new Vector3(0.5f, 1f, 0.5f),
                AssetDatabase.LoadAssetAtPath<Shader>("Assets/FerrofluidFloorShadow.shader"),
                runtime.Simulation,
            });
            using IDisposable shadowLifetime = (IDisposable)shadow;
            MethodInfo update = shadow.GetType().GetMethod("Update", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!;
            MethodInfo setVisible = shadow.GetType().GetMethod("SetVisible", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!;
            body.enabled = false;

            // FERROFLUID_ENVIRONMENT_CAPTURE suppresses the floor shadow entirely so room
            // captures never see it; restore the keyword regardless of outcome.
            bool capture = Shader.IsKeywordEnabled("FERROFLUID_ENVIRONMENT_CAPTURE");
            try
            {
                Shader.EnableKeyword("FERROFLUID_ENVIRONMENT_CAPTURE");
                update.Invoke(shadow, null);
                Color[] captured = RenderFrame(camera, target);
                int darkDuringCapture = 0;
                for (int index = 0; index < captured.Length; index++)
                    if (captured[index].r < 0.95f)
                        darkDuringCapture++;
                if (darkDuringCapture > 0)
                    throw new Exception($"{shapeName}: capture keyword must suppress the shadow, {darkDuringCapture} pixels still darkened.");
            }
            finally
            {
                if (capture)
                    Shader.EnableKeyword("FERROFLUID_ENVIRONMENT_CAPTURE");
                else
                    Shader.DisableKeyword("FERROFLUID_ENVIRONMENT_CAPTURE");
            }

            // The approved budget is one 512 R8 no-depth mask plus a matching blur target.
            FieldInfo maskField = shadow.GetType().GetField("_mask", BindingFlags.Instance | BindingFlags.NonPublic)!;
            object maskObject = maskField.GetValue(shadow);
            if (maskObject == null)
                throw new Exception($"{shapeName}: the simulation-backed shadow has no GPU mask.");
            RenderTexture maskTarget = (RenderTexture)maskObject.GetType().GetProperty("Texture", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!.GetValue(maskObject);
            if (maskTarget.width != 512 || maskTarget.format != RenderTextureFormat.R8 || maskTarget.depth != 0)
                throw new Exception($"{shapeName}: mask target must be 512 R8 depth 0, got {maskTarget.width} {maskTarget.format} depth {maskTarget.depth}.");

            // The same mask dims the captured floor reflection near the body through
            // per-instance bindings on the live surface material.
            Texture boundMask = material.GetTexture("_FerrofluidReflectionShadowMask");
            if (!ReferenceEquals(boundMask, maskTarget))
                throw new Exception($"{shapeName}: the surface material must bind the live shadow mask for reflection dimming.");
            if (Shader.GetGlobalTexture("_FerrofluidReflectionShadowMask") != null)
                throw new Exception($"{shapeName}: the reflection mask binding must stay per-object, never global.");
            Vector4 shadowBounds = material.GetVector("_FerrofluidReflectionShadowBounds");
            Vector4 shadowParameters = material.GetVector("_FerrofluidReflectionShadowParameters");
            Vector3 bodyAt = body.transform.position;
            Vector2 footprint = new(bodyAt.x - ((bodyAt.y - FloorY) * Slope.x), bodyAt.z - ((bodyAt.y - FloorY) * Slope.y));
            if (shadowBounds.z <= 0f || shadowBounds.w <= 0f
                || Mathf.Abs(shadowBounds.x + (0.5f / shadowBounds.z) - footprint.x) > 0.001f
                || Mathf.Abs(shadowBounds.y + (0.5f / shadowBounds.w) - footprint.y) > 0.001f)
            {
                throw new Exception($"{shapeName}: reflection shadow bounds {shadowBounds} must center on the mask footprint {footprint}.");
            }

            Matrix4x4 localToWorld = body.transform.localToWorldMatrix;
            Vector3 halfX = localToWorld.MultiplyVector(new Vector3(0.5f, 0f, 0f));
            Vector3 halfY = localToWorld.MultiplyVector(new Vector3(0f, 0.5f, 0f));
            Vector3 halfZ = localToWorld.MultiplyVector(new Vector3(0f, 0f, 0.5f));
            float supportDown = shapeName == "RoundedCube"
                ? Mathf.Abs(halfX.y) + Mathf.Abs(halfY.y) + Mathf.Abs(halfZ.y)
                : Mathf.Sqrt((halfX.y * halfX.y) + (halfY.y * halfY.y) + (halfZ.y * halfZ.y));
            float expectedGap = Mathf.Max(0f, bodyAt.y - FloorY - supportDown);
            float expectedStrength = 0.45f / (1f + (0.7f * expectedGap));
            if (shadowParameters.x != FloorY
                || shadowParameters.y != 0f
                || Mathf.Abs(shadowParameters.z - expectedStrength) > 0.001f
                || shadowParameters.w != 1f)
            {
                throw new Exception($"{shapeName}: reflection parameters {shadowParameters} must carry floor {FloorY}, unused fade 0, strength {expectedStrength:F4}, enabled.");
            }

            // Motion and rotation must recompute the mask's world mapping.
            body.transform.position = bodyAt + new Vector3(0.7f, 0f, 0.3f);
            update.Invoke(shadow, null);
            Vector4 movedBounds = material.GetVector("_FerrofluidReflectionShadowBounds");
            if (Mathf.Abs(movedBounds.x - shadowBounds.x - 0.7f) > 0.001f
                || Mathf.Abs(movedBounds.y - shadowBounds.y - 0.3f) > 0.001f)
            {
                throw new Exception($"{shapeName}: moving the body must move the reflection shadow bounds ({shadowBounds} -> {movedBounds}).");
            }

            body.transform.rotation = shapeName == "RoundedCube" ? Quaternion.Euler(0f, 45f, 0f) : Quaternion.Euler(30f, 0f, 0f);
            update.Invoke(shadow, null);
            Vector4 rotatedBounds = material.GetVector("_FerrofluidReflectionShadowBounds");
            if (shapeName == "RoundedCube" && rotatedBounds == movedBounds)
                throw new Exception($"{shapeName}: rotating the body must recompute the reflection shadow bounds.");
            // A sphere's projected bounds are rotationally invariant; the existing
            // silhouette rotation check below proves the mask draw itself follows.
            body.transform.rotation = Quaternion.identity;
            body.transform.position = bodyAt;
            update.Invoke(shadow, null);
            if (material.GetVector("_FerrofluidReflectionShadowBounds") != shadowBounds)
                throw new Exception($"{shapeName}: restoring the body must restore the reflection shadow bounds.");

            // Hiding disables the dimming flag even across Update; showing restores it.
            setVisible.Invoke(shadow, new object[] { false });
            update.Invoke(shadow, null);
            if (material.GetVector("_FerrofluidReflectionShadowParameters").w != 0f)
                throw new Exception($"{shapeName}: a hidden shadow must disable reflection dimming even after Update.");
            setVisible.Invoke(shadow, new object[] { true });
            update.Invoke(shadow, null);
            if (material.GetVector("_FerrofluidReflectionShadowParameters").w != 1f)
                throw new Exception($"{shapeName}: showing the shadow must restore reflection dimming.");

            // A second object's mask binds independently and never clobbers this material.
            {
                object siblingConfig = FerrofluidValidationRuntime.CreateConfig();
                using FerrofluidValidationRuntime sibling = new(shapeName, siblingConfig);
                MeshRenderer siblingBody = (MeshRenderer)sibling.Get("_renderer");
                siblingBody.enabled = false;
                Material siblingMaterial = (Material)sibling.Get("_surfaceMaterial");
                {
                    using IDisposable siblingLifetime = (IDisposable)ctor.Invoke(new object[]
                    {
                        siblingBody.transform,
                        Enum.Parse(shapeType, shapeName),
                        FloorY,
                        new Vector3(0.5f, 1f, 0.5f),
                        AssetDatabase.LoadAssetAtPath<Shader>("Assets/FerrofluidFloorShadow.shader"),
                        sibling.Simulation,
                    });
                    update.Invoke(siblingLifetime, null);
                    Texture siblingMask = siblingMaterial.GetTexture("_FerrofluidReflectionShadowMask");
                    if (siblingMask == null || ReferenceEquals(siblingMask, maskTarget))
                        throw new Exception($"{shapeName}: each object must bind its own reflection mask.");
                    if (!ReferenceEquals(material.GetTexture("_FerrofluidReflectionShadowMask"), maskTarget))
                        throw new Exception($"{shapeName}: the second object's mask update clobbered the first object's binding.");
                }

                // The single scoped dispose cleared the live sibling material while its
                // simulation still owns it; the primary stays alive for the checks below.
                if (siblingMaterial.GetTexture("_FerrofluidReflectionShadowMask") != null)
                    throw new Exception($"{shapeName}: disposing the shadow must clear the reflection mask binding.");
                if (siblingMaterial.GetVector("_FerrofluidReflectionShadowParameters").w != 0f)
                    throw new Exception($"{shapeName}: disposing the shadow must disable reflection dimming.");
                RenderTexture.active = null;
            }

            ValidateNearFloorReflection(material, footprint, body, update, shadow, shapeName, owned);

            // The mask update must not drive any scene camera render.
            _sceneRenders = 0;
            Camera.onPostRender += CountRender;
            try
            {
                material.SetFloat("_SpikesEnabled", 1f);
                update.Invoke(shadow, null);
            }
            finally
            {
                Camera.onPostRender -= CountRender;
            }

            if (_sceneRenders != 0)
                throw new Exception($"{shapeName}: mask update triggered {_sceneRenders} scene camera renders.");
            Color[] on = RenderFrame(camera, target);
            Save(on, $"spike-shadow-{shapeName.ToLowerInvariant()}-on.png");
            material.SetFloat("_SpikesEnabled", 0f);
            update.Invoke(shadow, null);
            Color[] off = RenderFrame(camera, target);
            Save(off, $"spike-shadow-{shapeName.ToLowerInvariant()}-off.png");
            material.SetFloat("_SpikesEnabled", 1f);

            int changed = 0;
            float darkest = 1f;
            for (int index = 0; index < on.Length; index++)
            {
                darkest = Mathf.Min(darkest, on[index].r, off[index].r);
                if (Mathf.Abs(on[index].r - off[index].r) > 0.01f)
                    changed++;
            }

            if (changed == 0)
                throw new Exception($"{shapeName}: the rendered spike silhouette did not change the floor shadow (darkest={darkest:F3}).");

            // Repeat render must be stable.
            update.Invoke(shadow, null);
            Color[] again = RenderFrame(camera, target);
            int drift = 0;
            for (int index = 0; index < on.Length; index++)
                if (Mathf.Abs(on[index].r - again[index].r) > 0.01f)
                    drift++;
            if (drift > 40)
                throw new Exception($"{shapeName}: repeated shadow render drifted by {drift} pixels.");

            // The world-space floor image must follow the body (raw mask is recentered).
            Vector3 at = body.transform.position;
            body.transform.position = at + new Vector3(0.7f, 0f, 0.3f);
            update.Invoke(shadow, null);
            Color[] moved = RenderFrame(camera, target);
            body.transform.position = at;
            update.Invoke(shadow, null);
            float centroidOn = CentroidX(on);
            float centroidMoved = CentroidX(moved);
            if (centroidMoved - centroidOn < 30f)
                throw new Exception($"{shapeName}: translated body did not move the floor shadow ({centroidOn:F1}->{centroidMoved:F1}).");

            // Union coverage: overlapping deformed triangles can never darken more than
            // the single-coverage cap 1 - opacity = 0.68.
            if (darkest < 0.67f)
                throw new Exception($"{shapeName}: mask union exceeded single-coverage opacity (darkest={darkest:F3}).");

            // Rotation must carry the silhouette; yaw 90 degrees changes the projected shape.
            body.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
            update.Invoke(shadow, null);
            Color[] rotated = RenderFrame(camera, target);
            int rotChanged = 0;
            for (int index = 0; index < on.Length; index++)
                if (Mathf.Abs(on[index].r - rotated[index].r) > 0.01f)
                    rotChanged++;
            body.transform.rotation = Quaternion.identity;
            if (rotChanged == 0)
                throw new Exception($"{shapeName}: rotating the body 90 degrees left the silhouette unchanged.");

            // Raising the body widens the projected gap: softness grows and opacity
            // fades per .32/(1+.7gap), so the darkest pixel must lighten.
            body.transform.position = at + new Vector3(0f, 1.2f, 0f);
            update.Invoke(shadow, null);
            Color[] raised = RenderFrame(camera, target);
            float raisedDarkest = 1f;
            for (int index = 0; index < raised.Length; index++)
                raisedDarkest = Mathf.Min(raisedDarkest, raised[index].r);
            float raisedGap = Mathf.Max(0f, at.y + 1.2f - FloorY - supportDown);
            float raisedStrength = 0.45f / (1f + (0.7f * raisedGap));
            Vector4 raisedParameters = material.GetVector("_FerrofluidReflectionShadowParameters");
            if (Mathf.Abs(raisedParameters.z - raisedStrength) > 0.001f
                || raisedParameters.z >= expectedStrength)
            {
                throw new Exception($"{shapeName}: raised reflection strength {raisedParameters.z:F4} must equal {raisedStrength:F4} and stay below {expectedStrength:F4}.");
            }

            body.transform.position = at;
            update.Invoke(shadow, null);
            Vector4 restoredParameters = material.GetVector("_FerrofluidReflectionShadowParameters");
            if (Mathf.Abs(restoredParameters.z - expectedStrength) > 0.001f)
                throw new Exception($"{shapeName}: reflection strength must restore to {expectedStrength:F4}, got {restoredParameters.z:F4}.");
            if (raisedDarkest <= darkest + 0.02f)
                throw new Exception($"{shapeName}: raising the body did not soften the shadow (low={darkest:F3} raised={raisedDarkest:F3}).");

            setVisible.Invoke(shadow, new object[] { false });
            update.Invoke(shadow, null);
            Color[] hidden = RenderFrame(camera, target);
            int dark = 0;
            for (int index = 0; index < hidden.Length; index++)
                if (hidden[index].r < 0.95f)
                    dark++;
            if (dark > 0)
                throw new Exception($"{shapeName}: hidden shadow still darkened {dark} pixels.");
            setVisible.Invoke(shadow, new object[] { true });
            update.Invoke(shadow, null);
            body.enabled = true;
            Debug.Log($"[FerrofluidSpikeShadowValidation] {shapeName} changed={changed} drift={drift} rotChanged={rotChanged} low={darkest:F2} raised={raisedDarkest:F2} centroid={centroidOn:F1}->{centroidMoved:F1}");
            // Detach before the runtime releases its owned render textures.
            RenderTexture.active = null;
        }

        // Asymmetric world-floor projection check: a 3-UV sphere patch with no height,
        // rotation, or deformation must darken exactly at its CPU-projected centroid and
        // not at the mirrored-Z point. This proves the mask's D3D clip-Y convention.
        private static void ValidateOrientationTriangle(List<Object> owned)
        {
            object config = FerrofluidValidationRuntime.CreateConfig();
            using FerrofluidValidationRuntime runtime = new("Sphere", config);
            Material material = (Material)runtime.Get("_surfaceMaterial");
            material.SetVector("_PrimitiveYawCosSin", new Vector2(1f, 0f));
            material.SetFloat("_SpikesEnabled", 0f);
            material.SetFloat("_MagneticFieldStrength", 0f);
            material.SetFloat("_BulgeHeight", 0f);
            material.SetTexture("_HeightMapTex", Texture2D.blackTexture);
            material.SetTexture("_SiteDeformationTex", Texture2D.blackTexture);
            material.SetFloat("_SurfaceShapeMode", 2f);

            Vector2[] uvs = { new(0.75f, 0.60f), new(0.80f, 0.60f), new(0.75f, 0.65f) };
            Mesh tri = new();
            tri.SetVertices(new List<Vector3> { Vector3.zero, Vector3.zero, Vector3.zero });
            tri.SetUVs(0, new List<Vector2>(uvs));
            tri.SetTriangles(new[] { 0, 1, 2 }, 0);
            owned.Add(tri);

            Vector3 centroid = Vector3.zero;
            foreach (Vector2 uv in uvs)
            {
                float x = (uv.x * 2f) - 1f;
                float z = (uv.y * 2f) - 1f;
                centroid += 0.5f * new Vector3(x, 1f - Mathf.Abs(x) - Mathf.Abs(z), z).normalized;
            }
            centroid /= 3f;
            float worldY = centroid.y + 0.45f;
            Vector2 hit = new(
                centroid.x - ((worldY - 0f) * Slope.x),
                centroid.z - ((worldY - 0f) * Slope.y));

            // Draw the triangle through the same mask path into fixed [-2,2] bounds.
            RenderTexture mask = new(Resolution, Resolution, 0, RenderTextureFormat.R8, RenderTextureReadWrite.Linear)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            mask.Create();
            owned.Add(mask);
            int pass = material.FindPass("FERROFLUID_SHADOW_MASK");
            material.SetVector("_FerroMaskSlope", Slope);
            material.SetFloat("_FerroMaskFloorY", 0f);
            material.SetVector("_FerroMaskCenter", Vector2.zero);
            material.SetVector("_FerroMaskInvExtent", new Vector2(0.5f, 0.5f));
            RenderTexture previous = RenderTexture.active;
            material.SetPass(pass);
            RenderTexture.active = mask;
            GL.Clear(true, true, Color.black);
            Graphics.DrawMeshNow(tri, Matrix4x4.Translate(new Vector3(0f, 0.45f, 0f)));
            RenderTexture.active = previous;

            RenderTexture.active = mask;
            Texture2D read = new(Resolution, Resolution, TextureFormat.RGBAFloat, false, true);
            read.ReadPixels(new Rect(0f, 0f, Resolution, Resolution), 0, 0);
            read.Apply();
            RenderTexture.active = previous;
            Color[] cover = read.GetPixels();
            Object.DestroyImmediate(read);
            double cx = 0, cz = 0, weight = 0;
            for (int index = 0; index < cover.Length; index++)
            {
                if (cover[index].r <= 0.25f)
                    continue;
                cx += index % Resolution;
                cz += index / Resolution;
                weight += 1;
            }
            if (weight == 0)
                throw new Exception("orientation: the triangle patch rasterized zero mask pixels.");
            Vector2 measured = new((float)(cx / weight), (float)(cz / weight));
            Vector2 expectedPx = new(((hit.x + 2f) / 4f) * Resolution, ((hit.y + 2f) / 4f) * Resolution);
            Vector2 mirroredPx = new(expectedPx.x, Resolution - 1f - expectedPx.y);
            float dExpected = Vector2.Distance(measured, expectedPx);
            float dMirror = Vector2.Distance(measured, mirroredPx);
            Debug.Log($"[FerrofluidSpikeShadowValidation] orientation covered={weight} measured=({measured.x:F0},{measured.y:F0}) expected=({expectedPx.x:F0},{expectedPx.y:F0}) dExp={dExpected:F0} dMir={dMirror:F0}");
            if (dExpected > 3f && dMirror < dExpected)
                throw new Exception($"orientation: covered centroid sits at the mirrored-Z location (dExp={dExpected:F0} dMir={dMirror:F0}) — mask clip-Y is flipped.");
            if (dExpected > 3f)
                throw new Exception($"orientation: covered centroid ({measured.x:F0},{measured.y:F0}) is far from the projected point ({expectedPx.x:F0},{expectedPx.y:F0}).");
            // Detach before the runtime releases its owned render textures.
            RenderTexture.active = null;
        }

        private static int _sceneRenders;

        private static void CountRender(Camera _)
            => _sceneRenders++;

        private static float CentroidX(Color[] pixels)
        {
            double sum = 0, weight = 0;
            for (int index = 0; index < pixels.Length; index++)
            {
                float w = 1f - pixels[index].r;
                sum += (index % Resolution) * w;
                weight += w;
            }
            return weight <= 0 ? 0f : (float)(sum / weight);
        }

        private static Camera BuildCamera(List<Object> owned, out GameObject cameraObject, out GameObject floorObject)
        {
            floorObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floorObject.name = "Validation Floor";
            floorObject.transform.position = new Vector3(0f, -0.01f, 0f);
            floorObject.transform.localScale = new Vector3(4f, 0.02f, 4f);
            floorObject.layer = 27;
            MeshRenderer floorRenderer = floorObject.GetComponent<MeshRenderer>();
            floorRenderer.material = new Material(Shader.Find("Unlit/Color")) { color = Color.white };
            owned.Add(floorObject);
            owned.Add(floorRenderer.material);

            cameraObject = new GameObject("Validation Camera");
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.transform.position = new Vector3(0f, 5f, 0f);
            camera.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
            camera.orthographic = true;
            camera.orthographicSize = 2f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.cullingMask = (1 << 0) | (1 << 27);
            camera.enabled = false;
            owned.Add(cameraObject);
            return camera;
        }

        private static Color[] RenderFrame(Camera camera, RenderTexture target)
        {
            RenderTexture previous = RenderTexture.active;
            try
            {
                RenderTexture.active = target;
                camera.Render();
                Texture2D pixels = new(Resolution, Resolution, TextureFormat.RGBAFloat, false, true);
                try
                {
                    pixels.ReadPixels(new Rect(0f, 0f, Resolution, Resolution), 0, 0);
                    pixels.Apply();
                    return pixels.GetPixels();
                }
                finally
                {
                    Object.DestroyImmediate(pixels);
                }
            }
            finally
            {
                RenderTexture.active = previous;
            }
        }

        // A near-floor fragment must lose up to 45 percent of its captured floor
        // reflection through the real deformed-body mask; fragments keep that dimming
        // at any height while their reflection ray lands inside the mask footprint,
        // and lifting the body weakens it through the shared gap falloff.
        // The room pack path is exercised through _ValidationOutput 4.
        private static void ValidateNearFloorReflection(
            Material material,
            Vector2 footprint,
            MeshRenderer body,
            MethodInfo update,
            object shadow,
            string shapeName,
            List<Object> owned)
        {
            bool oldRoomKeyword = Shader.IsKeywordEnabled("FERROFLUID_ROOM_REFLECTIONS");
            bool oldNoRef = Shader.IsKeywordEnabled("FERROFLUID_NO_REFLECTIONS");
            Texture oldFeet = Shader.GetGlobalTexture("_FerrofluidFloorReflection");
            Vector4 oldFeetBounds = Shader.GetGlobalVector("_FerrofluidFloorReflectionBounds");
            float oldFeetY = Shader.GetGlobalFloat("_FerrofluidFloorReflectionY");
            float oldLightCount = Shader.GetGlobalFloat("_FerrofluidMenuLightCount");
            float oldParabola = Shader.GetGlobalFloat("_FerrofluidParabolaReflectionEnabled");
            Texture oldRoomTex = Shader.GetGlobalTexture("_FerrofluidRoomEnvironment");
            float oldRoomFloorY = Shader.GetGlobalFloat("_FerrofluidRoomFloorY");
            Vector4 oldCapture = Shader.GetGlobalVector("_FerrofluidRoomCapturePosition");
            Vector4 oldLogo = Shader.GetGlobalVector("_FerrofluidRoomLogoPlane");
            float oldOutput = material.GetFloat("_ValidationOutput");
            Vector4 oldStrengths = material.GetVector("_FerrofluidReflectionStrengths");
            Texture2D feet = new(2, 2, TextureFormat.RGBAFloat, false, true);
            Cubemap empty = new(4, TextureFormat.RGBAFloat, false);
            owned.Add(feet);
            owned.Add(empty);
            try
            {
                Shader.EnableKeyword("FERROFLUID_ROOM_REFLECTIONS");
                Shader.DisableKeyword("FERROFLUID_NO_REFLECTIONS");
                Color red = new(2f, 0f, 0f, 1f);
                feet.SetPixels(new[] { red, red, red, red });
                feet.Apply();
                Shader.SetGlobalTexture("_FerrofluidFloorReflection", feet);
                Shader.SetGlobalVector("_FerrofluidFloorReflectionBounds", new Vector4(-2f, -2f, 0.25f, 0.25f));
                Shader.SetGlobalFloat("_FerrofluidFloorReflectionY", -1f);
                Shader.SetGlobalFloat("_FerrofluidMenuLightCount", 0f);
                Shader.SetGlobalFloat("_FerrofluidParabolaReflectionEnabled", 0f);
                Shader.SetGlobalTexture("_FerrofluidRoomEnvironment", empty);
                Shader.SetGlobalFloat("_FerrofluidRoomFloorY", 0f);
                Shader.SetGlobalVector("_FerrofluidRoomCapturePosition", Vector3.zero);
                Shader.SetGlobalVector("_FerrofluidRoomLogoPlane", new Vector4(0f, 0f, 1f, -1000000f));
                material.SetVector("_FerrofluidReflectionStrengths", new Vector4(0f, 1f, 0f, 1f));
                material.SetFloat("_ValidationOutput", 4f);
                Vector3 down = Vector3.down;
                Vector3 bodyAt = body.transform.position;
                Color nearFloor = SampleReflection(material, "near-" + shapeName, new Vector3(footprint.x, 0.05f, footprint.y), down);
                Color upperBody = SampleReflection(material, "upper-" + shapeName, new Vector3(footprint.x, 0.8f, footprint.y), down);
                Color outsideFootprint = SampleReflection(material, "outside-" + shapeName, new Vector3(1.5f, 0.45f, 1.5f), down);
                if (outsideFootprint.r < 1.9f)
                    throw new Exception($"{shapeName}: a floor reflection outside the mask footprint must stay unshadowed, got {outsideFootprint}.");
                if (nearFloor.r > outsideFootprint.r - 0.4f)
                    throw new Exception($"{shapeName}: the real mask must dim a near-floor reflection ({nearFloor.r:F3} vs {outsideFootprint.r:F3}).");
                if (Mathf.Abs(upperBody.r - nearFloor.r) > 0.02f)
                    throw new Exception($"{shapeName}: reflection dimming must not fade with fragment height ({nearFloor.r:F3} vs {upperBody.r:F3}).");

                body.transform.position = bodyAt + new Vector3(0f, 1.2f, 0f);
                update.Invoke(shadow, null);
                Vector3 raisedAt = body.transform.position;
                Vector2 raisedFootprint = new(raisedAt.x - ((raisedAt.y - FloorY) * Slope.x), raisedAt.z - ((raisedAt.y - FloorY) * Slope.y));
                Color raisedReflection = SampleReflection(material, "raised-" + shapeName, new Vector3(raisedFootprint.x, 0.45f, raisedFootprint.y), down);
                body.transform.position = bodyAt;
                update.Invoke(shadow, null);
                if (raisedReflection.r < nearFloor.r + 0.2f)
                    throw new Exception($"{shapeName}: lifting the body must lighten the floor reflection ({nearFloor.r:F3} -> {raisedReflection.r:F3}).");
                if (raisedReflection.r > outsideFootprint.r - 0.2f)
                    throw new Exception($"{shapeName}: a lifted body must still dim the floor reflection ({raisedReflection.r:F3} vs {outsideFootprint.r:F3}).");

                if (shapeName == "RoundedCube")
                {
                    // Point-down: the lowest corner still lands inside the footprint.
                    body.transform.rotation = Quaternion.Euler(45f, 0f, 45f);
                    update.Invoke(shadow, null);
                    Color cornerDown = SampleReflection(material, "corner-" + shapeName, new Vector3(footprint.x, 0.05f, footprint.y), down);
                    if (cornerDown.r > outsideFootprint.r - 0.4f)
                        throw new Exception($"{shapeName}: a corner-down body must still dim the floor reflection ({cornerDown.r:F3} vs {outsideFootprint.r:F3}).");
                    body.transform.rotation = Quaternion.identity;
                    update.Invoke(shadow, null);
                }

                Debug.Log($"[FerrofluidSpikeShadowValidation] {shapeName} reflection near={nearFloor.r:F3} upper={upperBody.r:F3} raised={raisedReflection.r:F3} outside={outsideFootprint.r:F3}");
            }
            finally
            {
                material.SetVector("_FerrofluidReflectionStrengths", oldStrengths);
                material.SetFloat("_ValidationOutput", oldOutput);
                Shader.SetGlobalTexture("_FerrofluidFloorReflection", oldFeet);
                Shader.SetGlobalVector("_FerrofluidFloorReflectionBounds", oldFeetBounds);
                Shader.SetGlobalFloat("_FerrofluidFloorReflectionY", oldFeetY);
                Shader.SetGlobalFloat("_FerrofluidMenuLightCount", oldLightCount);
                Shader.SetGlobalFloat("_FerrofluidParabolaReflectionEnabled", oldParabola);
                Shader.SetGlobalTexture("_FerrofluidRoomEnvironment", oldRoomTex);
                Shader.SetGlobalFloat("_FerrofluidRoomFloorY", oldRoomFloorY);
                Shader.SetGlobalVector("_FerrofluidRoomCapturePosition", oldCapture);
                Shader.SetGlobalVector("_FerrofluidRoomLogoPlane", oldLogo);
                if (oldRoomKeyword)
                    Shader.EnableKeyword("FERROFLUID_ROOM_REFLECTIONS");
                else
                    Shader.DisableKeyword("FERROFLUID_ROOM_REFLECTIONS");
                if (oldNoRef)
                    Shader.EnableKeyword("FERROFLUID_NO_REFLECTIONS");
                else
                    Shader.DisableKeyword("FERROFLUID_NO_REFLECTIONS");
            }
        }

        private static Color SampleReflection(Material material, string name, Vector3 worldPosition, Vector3 ray)
        {
            ray.Normalize();
            material.SetVector("_ValidationWorldPosition", worldPosition);
            material.SetVector("_ValidationCameraPosition", worldPosition + ray);
            Color[] pixels = FerrofluidShadingValidation.Capture(material, ray, ray, 0f, 0f, name, 8, false);
            return pixels[pixels.Length / 2];
        }

        private static void Save(Color[] pixels, string name)
        {
            Texture2D image = new(Resolution, Resolution, TextureFormat.RGBA32, false, false);
            try
            {
                image.SetPixels(pixels);
                image.Apply();
                File.WriteAllBytes(Path.Combine(Output, name), image.EncodeToPNG());
            }
            finally
            {
                Object.DestroyImmediate(image);
            }
        }
    }
}
