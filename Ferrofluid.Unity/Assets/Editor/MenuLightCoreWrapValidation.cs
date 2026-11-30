using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace ChromaGLS.FerrofluidBundle
{
    // Ribbon light bars must sample a metric unfolded surface net: edge lengths on each face
    // match physical meters, joined folds share UVs, UV cuts stay in blank texture space, and
    // the reflection bake consumes the same generated per-light atlas.
    internal static class MenuLightCoreWrapValidation
    {
        private const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        public static void Run() => FerrofluidValidationRunner.Run(typeof(MenuLightCoreWrapValidation));

        private static IEnumerator RunRuntime()
        {
            try
            {
                Assembly plugin = FerrofluidValidationRuntime.CreateConfig().GetType().Assembly;
                CheckFloorPlanar(plugin);
                CheckMetricUnroll(plugin);
                CheckSeamContinuity(plugin);
                foreach (string type in new[] { "Parabola", "Square", "Circle" })
                {
                    foreach (float depth in new[] { .02f, .2f })
                        CheckType(plugin, type, depth);
                }

                CheckLifecycle(plugin);
                yield return null;
                CheckReplacedDestroyed();
                yield return null;
                CheckDisposedClean();
                CaptureArtifacts(plugin);
            }
            finally
            {
                if (_renderer != null)
                    _renderer.Dispose();

                _renderer = null;
                _ownedTexture = null;
                _replacedTexture = null;
            }
        }

        private static Texture _replacedTexture;
        private static Texture _ownedTexture;
        private static IDisposable _renderer;

        private static void CheckFloorPlanar(Assembly plugin)
        {
            object light = NewLight(plugin, "Floor");
            object meshes = Create(plugin, light);
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Editor/MenuLightCompositionReference.shader");
            IDisposable renderer = (IDisposable)Activator.CreateInstance(
                PluginType(plugin, "MenuLightRenderer"), Members, null,
                new object[] { shader, SceneManager.GetActiveScene(), light, meshes, true }, null);
            try
            {
                Material material = Field<Material>(renderer, "_material");
                Texture shared = (Texture)PluginType(plugin, "MenuLightCorePattern").GetMethod("GetTexture", Members).Invoke(null, null);
                Check(
                    Field<Texture>(renderer, "_patternTexture") == null && ReferenceEquals(material.mainTexture, shared),
                    "Floor patterns must use the original planar texture without wrapping or circle removal.");

                object core = Field<object>(meshes, "Core");
                object reflection = Field<object>(meshes, "ReflectionCore");
                Check(
                    Field<object>(core, "SurfaceLayout") == null
                        && Field<object>(core, "SurfaceUV") == null
                        && Field<object>(reflection, "SurfaceLayout") == null,
                    "Floor geometry must not carry an unfolded surface net.");
                Check(
                    Field<Vector2[]>(core, "PatternUV") != null && Field<Vector2[]>(reflection, "PatternUV") != null,
                    "Floor geometry must carry planar pattern UVs.");

                Vector2 white = (Vector2)PluginType(plugin, "MenuLightCorePattern").GetField("UnpatternedUV", Members).GetValue(null);
                Vector2 expectedSide = white / 2f;
                Mesh mesh = Field<Mesh>(renderer, "_mesh");
                Vector3[] vertices = mesh.vertices;
                Vector2[] uv = mesh.uv;
                int[] triangles = mesh.triangles;
                int topFaces = 0;
                int otherFaces = 0;
                for (int index = 0; index < triangles.Length; index += 3)
                {
                    Vector3 a = vertices[triangles[index]];
                    Vector3 b = vertices[triangles[index + 1]];
                    Vector3 c = vertices[triangles[index + 2]];
                    bool upward = Vector3.Cross(b - a, c - a).y > 0f;
                    if (upward)
                    {
                        topFaces++;
                        for (int i = 0; i < 3; i++)
                        {
                            int corner = triangles[index + i];
                            Check(
                                Vector2.Distance(uv[corner], new Vector2(vertices[corner].x / 2f, vertices[corner].z / 2f)) < 1e-5f,
                                "The floor top must keep the original planar XZ pattern at the 2m tile.");
                        }
                    }
                    else
                    {
                        otherFaces++;
                        for (int i = 0; i < 3; i++)
                            Check(
                                Vector2.Distance(uv[triangles[index + i]], expectedSide) < 1e-6f,
                                "Non-top floor faces must sample the unpatterned white patch.");
                    }
                }

                Check(topFaces > 0 && otherFaces > 0, "The floor check must cover both top and non-top faces.");

                MethodInfo createMesh = PluginType(plugin, "MenuLightCorePattern").GetMethod("CreateMesh", Members);
                Mesh reflectionMesh = (Mesh)createMesh.Invoke(null, new[] { reflection, (object)"floor reflection" });
                try
                {
                    Vector3[] reflectionVertices = reflectionMesh.vertices;
                    Vector2[] reflectionUV = reflectionMesh.uv;
                    foreach (int index in reflectionMesh.triangles)
                        Check(
                            Vector2.Distance(reflectionUV[index], new Vector2(reflectionVertices[index].x / 2f, reflectionVertices[index].z / 2f)) < 1e-5f,
                            "The floor reflection must keep the same planar pattern as the visible top.");
                }
                finally
                {
                    Object.DestroyImmediate(reflectionMesh);
                }

                Color32[] pixels = ReadAtlas(shared);
                for (int y = 508; y <= 514; y++)
                {
                    for (int x = 821; x <= 827; x++)
                    {
                        Color32 pixel = pixels[(y * shared.width) + x];
                        Check(
                            pixel.r == 255 && pixel.g == 255 && pixel.b == 255 && pixel.a == 255,
                            "The floor side sample must land on a solid-white patch of the shared pattern.");
                    }
                }

                Debug.Log($"[MenuLightCoreWrapValidation] PASS: floor keeps the shared planar pattern (topFaces={topFaces} otherFaces={otherFaces}).");
            }
            finally
            {
                renderer.Dispose();
            }
        }

        private static void CheckMetricUnroll(Assembly plugin)
        {
            object[] parts = BuildStraightBar(plugin, .18375f, .2f);
            object light = NewLight(plugin, "Parabola");
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Editor/MenuLightCompositionReference.shader");
            IDisposable renderer = (IDisposable)Activator.CreateInstance(
                PluginType(plugin, "MenuLightRenderer"), Members, null,
                new object[] { shader, SceneManager.GetActiveScene(), light, parts[1], true }, null);
            try
            {
                Mesh mesh = Field<Mesh>(renderer, "_mesh");
                Material material = Field<Material>(renderer, "_material");
                Vector3[] vertices = mesh.vertices;
                Vector2[] uv = mesh.uv;
                int[] triangles = mesh.triangles;
                float metersPerU = material.mainTexture.width / 512f;
                float metersPerV = material.mainTexture.height / 512f;
                for (int index = 0; index < triangles.Length; index += 3)
                {
                    int a = triangles[index];
                    int b = triangles[index + 1];
                    int c = triangles[index + 2];
                    if (Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]).sqrMagnitude < 1e-12f)
                        continue;

                    foreach ((int first, int second) in new[] { (a, b), (b, c), (c, a) })
                    {
                        float geometryLength = Vector3.Distance(vertices[first], vertices[second]);
                        if (geometryLength < 1e-6f)
                            continue;

                        float du = (uv[second].x - uv[first].x) * metersPerU;
                        float dv = (uv[second].y - uv[first].y) * metersPerV;
                        float uvLength = Mathf.Sqrt((du * du) + (dv * dv));
                        Check(
                            Mathf.Abs(uvLength - geometryLength) < 1e-4f,
                            "Unrolling must preserve physical edge lengths on each face.");
                    }
                }

                Debug.Log("[MenuLightCoreWrapValidation] PASS: straight-bar unfolded net preserves metric edge lengths on every face.");
            }
            finally
            {
                renderer.Dispose();
            }
        }

        private static void CheckType(Assembly plugin, string type, float depth)
        {
            Type pattern = PluginType(plugin, "MenuLightCorePattern");
            MethodInfo createMesh = pattern.GetMethod("CreateMesh", Members);
            object light = NewLight(plugin, type);
            if (type == "Floor")
                Set(light, "Height", depth);
            else
                Set(light, "Depth", depth);

            object meshes = Create(plugin, light);
            object core = Field<object>(meshes, "Core");
            object reflection = Field<object>(meshes, "ReflectionCore");
            object layout = Field<object>(core, "SurfaceLayout");
            object reflectionLayout = Field<object>(reflection, "SurfaceLayout");
            Check(layout != null && reflectionLayout != null, "Ribbon geometry must carry the unfolded surface layout.");
            Check(
                (bool)layout.GetType().GetMethod("HasSameTextureLayout", Members).Invoke(layout, new[] { reflectionLayout }),
                "Core and reflection surfaces must share the same texture layout key.");
            Vector2[] surfaceUV = Field<Vector2[]>(core, "SurfaceUV");
            Vector2[] reflectionSurfaceUV = Field<Vector2[]>(reflection, "SurfaceUV");
            int[] triangles = Field<int[]>(core, "Triangles");
            Check(surfaceUV != null && surfaceUV.Length == triangles.Length, "Ribbon geometry must carry a surface UV per triangle corner.");
            float width = (float)layout.GetType().GetProperty("Width", Members).GetValue(layout);
            Check(reflectionSurfaceUV != null, "The reflection surface must keep its own top-surface UVs.");
            foreach (Vector2 uv in reflectionSurfaceUV)
                Check(uv.y >= -1e-4f && uv.y <= width + 1e-4f, "Reflection surface UVs must stay on the shared top face.");

            Mesh coreMesh = (Mesh)createMesh.Invoke(null, new[] { core, (object)$"{type} core {depth}" });
            Mesh reflectionMesh = (Mesh)createMesh.Invoke(null, new[] { reflection, (object)$"{type} reflection {depth}" });
            System.Diagnostics.Stopwatch timer = System.Diagnostics.Stopwatch.StartNew();
            Texture atlas = (Texture)layout.GetType().GetMethod("CreateTexture", Members).Invoke(layout, null);
            Texture reflectionAtlas = (Texture)reflectionLayout.GetType().GetMethod("CreateTexture", Members).Invoke(reflectionLayout, null);
            timer.Stop();
            try
            {
                Check(
                    atlas.width == reflectionAtlas.width && atlas.height == reflectionAtlas.height,
                    "Matching layouts must produce matching atlas dimensions.");
                CheckUVIntegrity(coreMesh, reflectionMesh);
                CheckAtlasDeterminism(atlas, reflectionAtlas);
                long bytes = (long)atlas.width * atlas.height * 4L;
                Debug.Log($"[MenuLightCoreWrapValidation] PASS type={type} depth={depth:R} atlas={atlas.width}x{atlas.height} bytes={bytes} genMs={timer.ElapsedMilliseconds}x2");
            }
            finally
            {
                Object.DestroyImmediate(coreMesh);
                Object.DestroyImmediate(reflectionMesh);
                Object.DestroyImmediate(atlas);
                Object.DestroyImmediate(reflectionAtlas);
            }
        }

        private static void CheckUVIntegrity(Mesh core, Mesh reflection)
        {
            Dictionary<Vector3, List<Vector2>> shared = new();
            Vector3[] vertices = core.vertices;
            Vector2[] uv = core.uv;
            foreach (int index in core.triangles)
            {
                Vector3 position = vertices[index];
                if (!shared.TryGetValue(position, out List<Vector2> values))
                {
                    values = new List<Vector2>();
                    shared[position] = values;
                }

                bool found = false;
                foreach (Vector2 existing in values)
                    found |= Vector2.Distance(existing, uv[index]) < 1e-5f;
                if (!found)
                    values.Add(uv[index]);
            }

            int[] triangles = core.triangles;
            for (int index = 0; index < triangles.Length; index += 3)
            {
                Vector2 ua = uv[triangles[index]];
                Vector2 ub = uv[triangles[index + 1]];
                Vector2 uc = uv[triangles[index + 2]];
                float area = Mathf.Abs(((ub.x - ua.x) * (uc.y - ua.y)) - ((ub.y - ua.y) * (uc.x - ua.x)));
                Vector3 a = vertices[triangles[index]];
                Vector3 b = vertices[triangles[index + 1]];
                Vector3 c = vertices[triangles[index + 2]];
                if (Vector3.Cross(b - a, c - a).sqrMagnitude < 1e-12f)
                    continue;

                Check(area > 1e-9f, "The unfolded net must not collapse the pattern on any face.");
            }

            Vector3[] reflectionVertices = reflection.vertices;
            Vector2[] reflectionUV = reflection.uv;
            foreach (int index in reflection.triangles)
            {
                Check(
                    shared.TryGetValue(reflectionVertices[index], out List<Vector2> allowed)
                        && allowed.Exists(candidate => Vector2.Distance(candidate, reflectionUV[index]) < 1e-5f),
                    "Reflection surface UVs must come from the same net as the physical core.");
            }
        }

        // A single synthetic circle is rasterized through the production path, then the real
        // GPU texture is sampled at seam-edge points that share one physical location: the
        // propagated copies must paint identical alpha on both faces of every fold.
        private static void CheckSeamContinuity(Assembly plugin)
        {
            CheckSeamCase(
                plugin, 2f, .2f, .2f, new Vector2(1f, -.19f),
                s => new Vector2(s, -.2f), s => new Vector2(s, .6f),
                s => new Vector2(s, -.19f), s => new Vector2(s, .59f),
                1, 3, .91f, 1.09f, "near/bottom closure");
            CheckSeamCase(
                plugin, 2f, .4f, .4f, new Vector2(.01f, -.2f),
                t => new Vector2(0f, t), t => new Vector2(t, 0f),
                t => new Vector2(.01f, t), t => new Vector2(t, .01f),
                1, 4, -.29f, -.11f, "start cap/near join");
            CheckSeamCase(
                plugin, 2f, .4f, .02f, new Vector2(-.01f, .2f),
                v => new Vector2(0f, v), v => new Vector2(0f, v),
                v => new Vector2(-.01f, v), v => new Vector2(.01f, v),
                4, 0, .13f, .27f, "start cap/top join");
        }

        private static void CheckSeamCase(
            Assembly plugin,
            float length,
            float width,
            float depth,
            Vector2 anchor,
            Func<float, Vector2> edgeA,
            Func<float, Vector2> edgeB,
            Func<float, Vector2> insideA,
            Func<float, Vector2> insideB,
            int faceA,
            int faceB,
            float from,
            float to,
            string name)
        {
            object layout = NewLayout(plugin, length, width, depth, true);
            Type layoutType = layout.GetType();
            object projections = layoutType.GetMethod("CalculateProjections", Members).Invoke(layout, new object[] { anchor, .068f });
            Vector2 centerA = ProjectionCenter(projections, faceA);
            Vector2 centerB = ProjectionCenter(projections, faceB);
            (Color32[] pixels, int textureWidth, int textureHeight, Texture2D texture) = SyntheticAtlas(layout, projections, anchor);
            try
            {
                float min = 1f;
                float max = 0f;
                for (float t = from; t <= to + 1e-4f; t += .01f)
                {
                    float alphaEdgeA = Sample(layout, pixels, textureWidth, textureHeight, edgeA(t));
                    float alphaEdgeB = Sample(layout, pixels, textureWidth, textureHeight, edgeB(t));
                    Check(
                        Mathf.Abs(alphaEdgeA - alphaEdgeB) <= .025f,
                        $"The {name} seam must paint matching alpha at the shared edge.");
                    float alphaA = Sample(layout, pixels, textureWidth, textureHeight, insideA(t));
                    float alphaB = Sample(layout, pixels, textureWidth, textureHeight, insideB(t));
                    Check(
                        Mathf.Abs(alphaA - SyntheticAlpha(Vector2.Distance(insideA(t), centerA))) <= .025f,
                        $"The {name} first face must carry the propagated circle up to the seam.");
                    Check(
                        Mathf.Abs(alphaB - SyntheticAlpha(Vector2.Distance(insideB(t), centerB))) <= .025f,
                        $"The {name} second face must carry the propagated circle up to the seam.");
                    min = Mathf.Min(min, Mathf.Min(alphaEdgeA, alphaEdgeB));
                    max = Mathf.Max(max, Mathf.Max(alphaEdgeA, alphaEdgeB));
                }

                Check(max - min > .1f, $"The {name} sample line must cross the circle profile, not uniform blank.");
                Debug.Log($"[MenuLightCoreWrapValidation] PASS seam={name}");
            }
            finally
            {
                Object.DestroyImmediate(texture);
            }
        }

        private static object NewLayout(Assembly plugin, float length, float width, float depth, bool capEnds)
            => Activator.CreateInstance(PluginType(plugin, "MenuLightSurfaceLayout"), Members, null, new object[] { length, width, depth, capEnds }, null);

        private static Vector2 ProjectionCenter(object projections, int faceIndex)
        {
            foreach (object projection in (System.Collections.IEnumerable)projections)
            {
                if ((int)projection.GetType().GetField("FaceIndex", Members).GetValue(projection) == faceIndex)
                    return (Vector2)projection.GetType().GetField("Center", Members).GetValue(projection);
            }

            throw new Exception($"The circle must propagate onto face {faceIndex}.");
        }

        private static (Color32[] Pixels, int Width, int Height, Texture2D Texture) SyntheticAtlas(object layout, object projections, Vector2 anchor)
        {
            Type layoutType = layout.GetType();
            int width = (int)layoutType.GetProperty("TextureWidth", Members).GetValue(layout);
            int height = (int)layoutType.GetProperty("TextureHeight", Members).GetValue(layout);
            Type circleType = layoutType.GetNestedType("AcceptedCircle", Members);
            object circle = Activator.CreateInstance(
                circleType, Members, null,
                new object[] { "synthetic", 0, 0, 0, anchor, .03f, .068f, .05f, .08f, 1.4f, 2f, projections }, null);
            Color32 white = new(255, 255, 255, 255);
            Color32[] source = new Color32[width * height];
            for (int index = 0; index < source.Length; index++)
                source[index] = white;

            layoutType.GetMethod("Rasterize", Members).Invoke(layout, new[] { circle, source });
            Texture2D texture = new(width, height, TextureFormat.RGBA32, false, true);
            texture.SetPixels32(source);
            texture.Apply();
            return (ReadAtlas(texture), width, height, texture);
        }

        private static float Sample(object layout, Color32[] pixels, int width, int height, Vector2 meters)
        {
            Vector2 uv = (Vector2)layout.GetType().GetMethod("NormalizeUV", Members).Invoke(layout, new object[] { meters });
            float x = (uv.x * width) - .5f;
            float y = (uv.y * height) - .5f;
            int x0 = Mathf.Clamp(Mathf.FloorToInt(x), 0, width - 1);
            int x1 = Mathf.Clamp(x0 + 1, 0, width - 1);
            int y0 = Mathf.Clamp(Mathf.FloorToInt(y), 0, height - 1);
            int y1 = Mathf.Clamp(y0 + 1, 0, height - 1);
            float fx = Mathf.Clamp01(x - x0);
            float fy = Mathf.Clamp01(y - y0);
            float bottom = Mathf.Lerp(pixels[(y0 * width) + x0].a, pixels[(y0 * width) + x1].a, fx) / 255f;
            float top = Mathf.Lerp(pixels[(y1 * width) + x0].a, pixels[(y1 * width) + x1].a, fx) / 255f;
            return Mathf.Lerp(bottom, top, fy);
        }

        private static float SyntheticAlpha(float meters)
        {
            float distance = meters / 2f;
            float fill = 1f - Smoothstep(.027f, .033f, distance);
            float rim = 1f - Smoothstep(.002f, .004f, Mathf.Abs(distance - .03f));
            return Mathf.Clamp01(1f - (6f * 1.4f * ((.05f * fill) + (.08f * rim))));
        }

        private static float Smoothstep(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - (2f * t));
        }

        private static void CheckAtlasDeterminism(Texture first, Texture second)
        {
            Color32[] a = ReadAtlas(first);
            Color32[] b = ReadAtlas(second);
            Check(a.Length == b.Length, "Deterministic atlas generation must produce identical pixel counts.");
            for (int index = 0; index < a.Length; index++)
                Check(a[index].a == b[index].a, "Matching layouts must generate byte-identical surface atlases.");
        }

        private static Color32[] ReadAtlas(Texture texture)
        {
            RenderTexture target = RenderTexture.GetTemporary(texture.width, texture.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            Texture2D readback = new(texture.width, texture.height, TextureFormat.RGBA32, false, true);
            RenderTexture previous = RenderTexture.active;
            try
            {
                Graphics.Blit(texture, target);
                RenderTexture.active = target;
                readback.ReadPixels(new Rect(0f, 0f, texture.width, texture.height), 0, 0);
                readback.Apply();
                return readback.GetPixels32();
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(readback);
            }
        }

        private static void CheckLifecycle(Assembly plugin)
        {
            object light = NewLight(plugin, "Parabola");
            Set(light, "Depth", .2f);
            object meshes = Create(plugin, light);
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Editor/MenuLightCompositionReference.shader");
            _renderer = (IDisposable)Activator.CreateInstance(
                PluginType(plugin, "MenuLightRenderer"), Members, null,
                new object[] { shader, SceneManager.GetActiveScene(), light, meshes, true }, null);
            _ownedTexture = Field<Texture>(_renderer, "_patternTexture");
            Material material = Field<Material>(_renderer, "_material");
            Check(_ownedTexture != null, "A ribbon renderer must own a generated surface atlas.");
            Check(material.mainTexture == _ownedTexture, "The generated atlas must replace the shared core texture.");

            object appearance = light.GetType().GetProperty("Appearance", Members).GetValue(light);
            object brighter = appearance.GetType().GetMethod("WithBrightness", Members).Invoke(appearance, new object[] { 2.5f });
            Set(light, "Appearance", brighter);
            _renderer.GetType().GetMethod("Apply", Members).Invoke(_renderer, new[] { light, meshes, (object)true });
            Check(
                ReferenceEquals(Field<Texture>(_renderer, "_patternTexture"), _ownedTexture),
                "Appearance-only changes must keep the exact same generated atlas.");

            object deeper = NewLight(plugin, "Parabola");
            Set(deeper, "Depth", .1f);
            object deeperMeshes = Create(plugin, deeper);
            _renderer.GetType().GetMethod("Apply", Members).Invoke(_renderer, new[] { deeper, deeperMeshes, (object)true });
            _replacedTexture = _ownedTexture;
            _ownedTexture = Field<Texture>(_renderer, "_patternTexture");
            Check(
                _ownedTexture != null && !ReferenceEquals(_ownedTexture, _replacedTexture),
                "A geometry change must rebuild the generated atlas.");
        }

        private static void CheckReplacedDestroyed()
        {
            Check(_replacedTexture == null, "The replaced surface atlas must be destroyed after the geometry change.");
            _renderer.Dispose();
        }

        private static void CheckDisposedClean()
        {
            Check(_ownedTexture == null, "Dispose must destroy the owned surface atlas.");
            Debug.Log("[MenuLightCoreWrapValidation] PASS: renderer atlas cache key, replacement, and disposal lifecycle.");
            _renderer = null;
            _ownedTexture = null;
            _replacedTexture = null;
        }

        private static void CaptureArtifacts(Assembly plugin)
        {
            string directory = Environment.GetEnvironmentVariable("CHROMAGLS_PATTERN_ARTIFACTS");
            if (string.IsNullOrEmpty(directory))
                return;

            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Editor/MenuLightCompositionReference.shader");
            Type settingsType = PluginType(plugin, "ParabolicFloorLightSettings");
            object[] parts = BuildStraightBar(plugin, .18375f, .2f);
            object light = NewLight(plugin, "Parabola");
            IDisposable renderer = (IDisposable)Activator.CreateInstance(
                PluginType(plugin, "MenuLightRenderer"), Members, null,
                new object[] { shader, SceneManager.GetActiveScene(), light, parts[1], true }, null);
            try
            {
                Directory.CreateDirectory(directory);
                Mesh mesh = Field<Mesh>(renderer, "_mesh");
                Material material = Field<Material>(renderer, "_material");
                Texture atlas = Field<Texture>(renderer, "_patternTexture");
                SaveAtlas(Path.Combine(directory, "unrolled-atlas.png"), atlas);
                SaveAtlasOutlined(Path.Combine(directory, "unrolled-net-outlined.png"), atlas, parts[0]);
                SaveAtlasCrop(Path.Combine(directory, "unrolled-endcap.png"), atlas, parts[0]);
                RenderAlphaCapture(
                    Path.Combine(directory, "wrapped-bar-oblique.png"),
                    mesh, material, settingsType, Appearance(light),
                    new Vector3(0f, -.1f, .03f), new Vector3(1f, 1f, -1.7f), .7f);
            }
            finally
            {
                renderer.Dispose();
            }

            // The actual curved upper light at default width/depth .02 through the real
            // renderer path: a full view plus a close-up of the upper middle stations where
            // the restored middle circle density must be visible.
            object upper = NewLight(plugin, "Parabola");
            Set(upper, "Depth", .02f);
            object meshes = Create(plugin, upper);
            IDisposable upperRenderer = (IDisposable)Activator.CreateInstance(
                PluginType(plugin, "MenuLightRenderer"), Members, null,
                new object[] { shader, SceneManager.GetActiveScene(), upper, meshes, true }, null);
            try
            {
                Mesh mesh = Field<Mesh>(upperRenderer, "_mesh");
                Material material = Field<Material>(upperRenderer, "_material");
                Vector3[] vertices = mesh.vertices;
                Vector3 centroid = Vector3.zero;
                foreach (Vector3 vertex in vertices)
                    centroid += vertex;
                centroid /= vertices.Length;

                float extent = 0f;
                Vector3 middle = Vector3.zero;
                int middleCount = 0;
                foreach (Vector3 vertex in vertices)
                {
                    extent = Mathf.Max(extent, Mathf.Abs(vertex.x - centroid.x));
                    if (vertex.y >= -1e-4f && Mathf.Abs(vertex.x - centroid.x) < .3f)
                    {
                        middle += vertex;
                        middleCount++;
                    }
                }

                middle = middleCount > 0 ? middle / middleCount : centroid;
                object appearance = Appearance(upper);
                RenderAlphaCapture(
                    Path.Combine(directory, "wrapped-parabola-full.png"),
                    mesh, material, settingsType, appearance,
                    centroid, centroid + new Vector3(1f, 1f, -1.7f), Mathf.Max(.3f, extent * 1.5f));
                RenderAlphaCapture(
                    Path.Combine(directory, "wrapped-parabola-middle.png"),
                    mesh, material, settingsType, appearance,
                    middle, middle + new Vector3(.6f, .7f, -1f), .35f);
                Debug.Log($"[MenuLightCoreWrapValidation] unfolded atlas and wrapped captures written to {directory}");
            }
            finally
            {
                upperRenderer.Dispose();
            }
        }

        private static object Appearance(object light)
            => light.GetType().GetProperty("Appearance", Members).GetValue(light);

        private static void RenderAlphaCapture(
            string path,
            Mesh mesh,
            Material material,
            Type settingsType,
            object appearance,
            Vector3 target,
            Vector3 cameraPosition,
            float orthographicSize)
        {
            RenderTexture frame = new(1024, 640, 24, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            GameObject cameraRoot = null;
            GameObject lightRoot = null;
            try
            {
                Check(frame.Create(), "The unfolded capture target must be supported.");
                cameraRoot = new GameObject("Unroll capture camera", typeof(Camera));
                lightRoot = new GameObject("Unroll capture light", typeof(MeshFilter), typeof(MeshRenderer));
                Camera camera = cameraRoot.GetComponent<Camera>();
                camera.enabled = false;
                camera.orthographic = true;
                camera.orthographicSize = orthographicSize;
                camera.aspect = 1.6f;
                camera.nearClipPlane = .01f;
                camera.farClipPlane = 10f;
                camera.allowHDR = true;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.clear;
                camera.cullingMask = 1 << 30;
                camera.targetTexture = frame;
                camera.transform.position = cameraPosition;
                camera.transform.LookAt(target);
                lightRoot.layer = 30;
                lightRoot.GetComponent<MeshFilter>().sharedMesh = mesh;
                lightRoot.GetComponent<MeshRenderer>().sharedMaterial = material;
                camera.Render();
                Color[] pixels = FerrofluidValidationRuntime.Read(frame);
                Color radiance = (Color)settingsType.GetMethod("EvaluateColor", Members).Invoke(appearance, null);
                float bloomMultiplier = (float)settingsType.GetMethod("EvaluateBloomMultiplier", Members).Invoke(appearance, null);
                float alphaScale = radiance.a * bloomMultiplier;
                Texture2D image = new(frame.width, frame.height, TextureFormat.RGBA32, false, true);
                try
                {
                    Color[] display = new Color[pixels.Length];
                    for (int index = 0; index < display.Length; index++)
                    {
                        float alpha = Mathf.Clamp01(pixels[index].a / alphaScale);
                        display[index] = new Color(alpha, alpha, alpha, 1f);
                    }

                    image.SetPixels(display);
                    image.Apply();
                    File.WriteAllBytes(path, image.EncodeToPNG());
                }
                finally
                {
                    Object.DestroyImmediate(image);
                }
            }
            finally
            {
                if (cameraRoot != null)
                    Object.DestroyImmediate(cameraRoot);
                if (lightRoot != null)
                    Object.DestroyImmediate(lightRoot);
                frame.Release();
                Object.DestroyImmediate(frame);
            }
        }

        private static void SaveAtlas(string path, Texture atlas)
        {
            Color32[] pixels = ReadAtlas(atlas);
            Texture2D image = new(atlas.width, atlas.height, TextureFormat.RGBA32, false, true);
            try
            {
                Color[] display = new Color[pixels.Length];
                for (int index = 0; index < pixels.Length; index++)
                {
                    float alpha = pixels[index].a / 255f;
                    display[index] = new Color(alpha, alpha, alpha, 1f);
                }

                image.SetPixels(display);
                image.Apply();
                File.WriteAllBytes(path, image.EncodeToPNG());
            }
            finally
            {
                Object.DestroyImmediate(image);
            }
        }

        // Debug view: the atlas alpha in gray with 1px light-cyan edges around each
        // non-zero-area net face rect, so folds can be told apart from cut canvas.
        private static void SaveAtlasOutlined(string path, Texture atlas, object layout)
        {
            Color32[] pixels = ReadAtlas(atlas);
            Vector2 origin = (Vector2)layout.GetType().GetProperty("Origin", Members).GetValue(layout);
            Rect[] faces = (Rect[])layout.GetType().GetField("_faces", Members).GetValue(layout);
            Texture2D image = new(atlas.width, atlas.height, TextureFormat.RGBA32, false, true);
            try
            {
                Color[] display = new Color[pixels.Length];
                for (int index = 0; index < pixels.Length; index++)
                {
                    float alpha = pixels[index].a / 255f;
                    display[index] = new Color(alpha, alpha, alpha, 1f);
                }

                Color edge = new(.5f, 1f, 1f, 1f);
                foreach (Rect face in faces)
                {
                    if (face.width <= 0f || face.height <= 0f)
                        continue;

                    int x0 = Mathf.Clamp(Mathf.FloorToInt((face.xMin - origin.x) * 512f), 0, atlas.width - 1);
                    int x1 = Mathf.Clamp(Mathf.FloorToInt((face.xMax - origin.x) * 512f) - 1, 0, atlas.width - 1);
                    int y0 = Mathf.Clamp(Mathf.FloorToInt((face.yMin - origin.y) * 512f), 0, atlas.height - 1);
                    int y1 = Mathf.Clamp(Mathf.FloorToInt((face.yMax - origin.y) * 512f) - 1, 0, atlas.height - 1);
                    for (int x = x0; x <= x1; x++)
                    {
                        display[(y0 * atlas.width) + x] = edge;
                        display[(y1 * atlas.width) + x] = edge;
                    }

                    for (int y = y0; y <= y1; y++)
                    {
                        display[(y * atlas.width) + x0] = edge;
                        display[(y * atlas.width) + x1] = edge;
                    }
                }

                image.SetPixels(display);
                image.Apply();
                File.WriteAllBytes(path, image.EncodeToPNG());
            }
            finally
            {
                Object.DestroyImmediate(image);
            }
        }

        private static void SaveAtlasCrop(string path, Texture atlas, object layout)
        {
            Color32[] pixels = ReadAtlas(atlas);
            float length = (float)layout.GetType().GetProperty("Length", Members).GetValue(layout);
            float depth = (float)layout.GetType().GetProperty("Depth", Members).GetValue(layout);
            Vector2 origin = (Vector2)layout.GetType().GetProperty("Origin", Members).GetValue(layout);
            int x0 = Mathf.Max(0, Mathf.FloorToInt((length - origin.x) * 512f) - 64);
            int x1 = Mathf.Min(atlas.width - 1, Mathf.CeilToInt((length + depth - origin.x) * 512f) + 64);
            int cropWidth = x1 - x0 + 1;
            Texture2D image = new(cropWidth * 4, atlas.height * 4, TextureFormat.RGBA32, false, true);
            try
            {
                Color[] display = new Color[image.width * image.height];
                for (int y = 0; y < image.height; y++)
                {
                    int sourceY = y / 4;
                    for (int x = 0; x < image.width; x++)
                    {
                        Color32 pixel = pixels[(sourceY * atlas.width) + x0 + (x / 4)];
                        float alpha = pixel.a / 255f;
                        display[(y * image.width) + x] = new Color(alpha, alpha, alpha, 1f);
                    }
                }

                image.SetPixels(display);
                image.Apply();
                File.WriteAllBytes(path, image.EncodeToPNG());
            }
            finally
            {
                Object.DestroyImmediate(image);
            }
        }

        private static object[] BuildStraightBar(Assembly plugin, float width, float depth)
        {
            Type geometry = PluginType(plugin, "MenuLightGeometry");
            Vector3[] positive = { new(-.6f, 0f, -width * .5f), new(.6f, 0f, -width * .5f) };
            Vector3[] negative = { new(-.6f, 0f, width * .5f), new(.6f, 0f, width * .5f) };
            object core = geometry.GetMethod("CreateRibbon", Members).Invoke(
                null, new object[] { positive, negative, depth, null, true });
            object reflection = geometry.GetMethod("TopSurface", Members).Invoke(null, new[] { core });
            object glow = Activator.CreateInstance(
                PluginType(plugin, "ParabolicFloorLightGlowMeshData"), Members, null,
                new object[] { Array.Empty<Vector3>(), Array.Empty<int>(), Array.Empty<Color>(), Array.Empty<Vector2>() }, null);
            object bounds = Activator.CreateInstance(PluginType(plugin, "MenuLightReflectionBounds"));
            object meshes = Activator.CreateInstance(
                PluginType(plugin, "MenuLightMeshes"), Members, null,
                new[] { core, glow, reflection, (object)Vector3.zero, (object)Quaternion.identity, bounds }, null);
            object layout = core.GetType().GetField("SurfaceLayout", Members)?.GetValue(core);
            return new[] { layout, meshes };
        }

        private static Type PluginType(Assembly plugin, string name)
            => plugin.GetType("ChromaGLS.Settings." + name, true);

        private static object NewLight(Assembly plugin, string name)
        {
            object config = FerrofluidValidationRuntime.CreateConfig();
            Set(config, "MenuLightsJson", "[]");
            object store = Activator.CreateInstance(PluginType(plugin, "MenuLightStore"), Members, null, new[] { config }, null);
            return PluginType(plugin, "MenuLightStore").GetMethod("CreateDefault", Members)
                .Invoke(store, new object[] { Enum.Parse(PluginType(plugin, "MenuLightType"), name) });
        }

        private static object Create(Assembly plugin, object light)
        {
            object enclosure = Activator.CreateInstance(PluginType(plugin, "FerrofluidGrabEnclosure"), true);
            PluginType(plugin, "FerrofluidGrabEnclosure").GetField("Radius", Members).SetValue(enclosure, 3f);
            PluginType(plugin, "FerrofluidGrabEnclosure").GetField("FloorY", Members).SetValue(enclosure, 0f);
            PluginType(plugin, "FerrofluidGrabEnclosure").GetField("Center", Members).SetValue(enclosure, Vector3.zero);
            object[] arguments = { enclosure, Vector3.zero, Vector3.forward, light, null };
            Check(
                (bool)PluginType(plugin, "MenuLightGeometry").GetMethod("TryCreate", Members).Invoke(null, arguments),
                "The wrap check light must generate geometry.");
            return arguments[4];
        }

        private static void Set(object instance, string property, object value)
            => instance.GetType().GetProperty(property, Members).SetValue(instance, value);

        private static T Field<T>(object instance, string field)
            => (T)instance.GetType().GetField(field, Members).GetValue(instance);

        private static void Check(bool condition, string message)
        {
            if (!condition)
                throw new Exception(message);
        }
    }
}
