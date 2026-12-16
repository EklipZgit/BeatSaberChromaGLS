using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ChromaGLS.Settings
{
    // Renders the red glowing anti-aliased grid on the invisible enclosure walls. The mesh is a
    // unit-height strip following the perimeter outline; the manager scales y to cover the toys.
    internal sealed class FerrofluidEnclosureGrid : IDisposable
    {
        internal const float TargetGridSpacing = 0.075f;
        internal const float DefaultFadeRadius = 1.4f;
        internal const float DefaultLineHalfWidth = 0.00175f;
        internal const float DefaultFalloffPower = 3.0f;
        internal const float DefaultToyInnerRadius = 0.275f;
        private const int HalfArcSegments = 64;
        private const int FrontArcSegments = HalfArcSegments * 2;
        private const float HeightPadding = 0.05f;
        private const float CropEpsilon = 0.00001f;
        private static readonly Vector4 InactiveToy = new(0f, 0f, 0f, -1f);
        private static readonly int GridSpacingId = Shader.PropertyToID("_GridSpacing");
        private static readonly int GridHalfWidthId = Shader.PropertyToID("_GridHalfWidth");
        private static readonly int FadeRadiusId = Shader.PropertyToID("_FadeRadius");
        private static readonly int FalloffPowerId = Shader.PropertyToID("_FalloffPower");
        private static readonly int Toy0Id = Shader.PropertyToID("_Toy0");
        private static readonly int Toy1Id = Shader.PropertyToID("_Toy1");
        private static readonly int Toy2Id = Shader.PropertyToID("_Toy2");
        private static readonly int Toy3Id = Shader.PropertyToID("_Toy3");

        private readonly GameObject _root;
        private readonly MeshRenderer _renderer;
        private readonly Mesh _mesh;
        private readonly Material _material;
        private readonly MaterialPropertyBlock _block = new();
        private readonly FerrofluidGrabEnclosure _enclosure;

        internal FerrofluidEnclosureGrid(FerrofluidGrabEnclosure enclosure, Scene scene, Shader shader)
        {
            _enclosure = enclosure;
            _root = new GameObject("ChromaGLS Ferrofluid Enclosure Grid", typeof(MeshFilter), typeof(MeshRenderer));
            if (scene.IsValid() && _root.scene != scene)
                SceneManager.MoveGameObjectToScene(_root, scene);
            _root.transform.SetPositionAndRotation(
                new Vector3(enclosure.Center.x, enclosure.FloorY, enclosure.Center.z),
                Quaternion.LookRotation(enclosure.RearNormal, Vector3.up));
            _mesh = CreateMesh(enclosure, out float horizontalSpacing);
            _root.GetComponent<MeshFilter>().sharedMesh = _mesh;
            _material = new Material(shader)
            {
                hideFlags = HideFlags.DontSave,
                enableInstancing = true,
            };
            _material.SetVector(GridSpacingId, new Vector4(horizontalSpacing, TargetGridSpacing, 0f, 0f));
            _material.SetFloat(GridHalfWidthId, DefaultLineHalfWidth);
            _material.SetFloat(FadeRadiusId, DefaultFadeRadius);
            _material.SetFloat(FalloffPowerId, DefaultFalloffPower);
            _material.SetVector(Toy0Id, InactiveToy);
            _material.SetVector(Toy1Id, InactiveToy);
            _material.SetVector(Toy2Id, InactiveToy);
            _material.SetVector(Toy3Id, InactiveToy);
            _renderer = _root.GetComponent<MeshRenderer>();
            _renderer.sharedMaterial = _material;
            _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            _renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            _renderer.enabled = false;
        }

        // Traces the open-seam perimeter clockwise viewed from +Y in enclosure-local XZ (point.y
        // is the local z): rear center, left rear arc, left straight wall, front arc, right
        // straight wall, right rear arc, back to rear center. Arc lengths shift so s = 0 sits at
        // the front center and s = +/-half perimeter at the rear-center seam.
        internal static void BuildPerimeterOutline(
            FerrofluidGrabEnclosure enclosure,
            out Vector2[] points,
            out float[] arcLengths,
            out float totalPerimeter)
        {
            float rearZ = Vector3.Dot(enclosure.RearPoint - enclosure.Center, enclosure.RearNormal);
            if (rearZ > -enclosure.RearExtension - enclosure.Radius + CropEpsilon)
                BuildCroppedOutline(enclosure, rearZ, out points);
            else
                BuildStadiumOutline(enclosure, out points);

            int count = points.Length;
            arcLengths = new float[count];
            totalPerimeter = 0f;
            for (int i = 1; i < count; i++)
            {
                totalPerimeter += Vector2.Distance(points[i - 1], points[i]);
                arcLengths[i] = totalPerimeter;
            }

            float half = totalPerimeter * 0.5f;
            for (int i = 0; i < count; i++)
                arcLengths[i] -= half;
        }

        internal static float EvaluateHorizontalSpacing(float totalPerimeter, float targetSpacing = TargetGridSpacing)
        {
            int pairCount = Mathf.Max(1, Mathf.RoundToInt(totalPerimeter / (2f * targetSpacing)));
            return totalPerimeter / (2f * pairCount);
        }

        internal static float EvaluateProximity(
            float distance,
            float innerRadius,
            float fadeRadius = DefaultFadeRadius,
            float falloffPower = DefaultFalloffPower)
        {
            float t = Mathf.Clamp01((distance - innerRadius) / Mathf.Max(fadeRadius - innerRadius, 0.0001f));
            return Mathf.Pow(1f - t, falloffPower);
        }

        // Horizontal gap between the toy surface and the nearest wall; negative when the toy
        // intersects or passes the boundary. High toys keep the horizontal distance here, which
        // only ever overestimates their reach because the wall rises without a cap.
        internal static float EvaluateWallGap(FerrofluidGrabEnclosure enclosure, Vector3 position, float innerRadius)
        {
            Vector3 radial = FerrofluidGrabPhysics.EvaluateEnclosureRadial(enclosure, position);
            float gap = Mathf.Abs(enclosure.Radius - radial.magnitude);
            float rearZ = Vector3.Dot(enclosure.RearPoint - enclosure.Center, enclosure.RearNormal);
            if (rearZ > -enclosure.RearExtension - enclosure.Radius + CropEpsilon)
                gap = Mathf.Min(gap, Mathf.Abs(Vector3.Dot(position - enclosure.RearPoint, enclosure.RearNormal)));
            return gap - innerRadius;
        }

        internal static bool EvaluateVisibility(
            FerrofluidGrabEnclosure enclosure,
            Vector4[] toys,
            int toyCount,
            float fadeRadius,
            out float wallHeight)
        {
            wallHeight = 0f;
            if (toyCount <= 0)
                return false;

            float highestY = float.NegativeInfinity;
            for (int i = 0; i < toyCount; i++)
            {
                Vector4 toy = toys[i];
                if (toy.w < 0f)
                    continue;
                if (EvaluateWallGap(enclosure, new Vector3(toy.x, toy.y, toy.z), toy.w) >= fadeRadius - toy.w)
                    continue;
                highestY = Mathf.Max(highestY, toy.y);
            }

            if (float.IsNegativeInfinity(highestY))
                return false;

            wallHeight = Mathf.Max(0.05f, (highestY + fadeRadius - enclosure.FloorY) + HeightPadding);
            return true;
        }

        internal static Mesh CreateMesh(FerrofluidGrabEnclosure enclosure, out float horizontalSpacing)
        {
            BuildMeshData(enclosure, out Vector3[] vertices, out Vector2[] uvs, out int[] triangles, out horizontalSpacing);
            Mesh mesh = new()
            {
                name = "ChromaGLS Ferrofluid Enclosure Grid Mesh",
                vertices = vertices,
                uv = uvs,
                triangles = triangles,
                hideFlags = HideFlags.DontSave,
            };
            mesh.RecalculateBounds();
            return mesh;
        }

        // The pure vertex/index build stays separate from Mesh construction so managed tests can
        // verify the strip geometry without a live Unity engine.
        internal static void BuildMeshData(
            FerrofluidGrabEnclosure enclosure,
            out Vector3[] vertices,
            out Vector2[] uvs,
            out int[] triangles,
            out float horizontalSpacing)
        {
            BuildPerimeterOutline(enclosure, out Vector2[] points, out float[] arcLengths, out float totalPerimeter);
            horizontalSpacing = EvaluateHorizontalSpacing(totalPerimeter);
            int count = points.Length;
            vertices = new Vector3[count * 2];
            uvs = new Vector2[count * 2];
            for (int i = 0; i < count; i++)
            {
                int lower = i * 2;
                vertices[lower] = new Vector3(points[i].x, 0f, points[i].y);
                vertices[lower + 1] = new Vector3(points[i].x, 1f, points[i].y);
                uvs[lower] = new Vector2(arcLengths[i], 0f);
                uvs[lower + 1] = new Vector2(arcLengths[i], 1f);
            }

            triangles = new int[(count - 1) * 6];
            for (int i = 0; i < count - 1; i++)
            {
                int lower = i * 2;
                int upper = lower + 1;
                int lowerNext = lower + 2;
                int upperNext = lower + 3;
                int index = i * 6;
                triangles[index] = lower;
                triangles[index + 1] = upper;
                triangles[index + 2] = lowerNext;
                triangles[index + 3] = lowerNext;
                triangles[index + 4] = upper;
                triangles[index + 5] = upperNext;
            }
        }

        internal void UpdateToys(Vector4[] toys, int toyCount)
        {
            if (!EvaluateVisibility(_enclosure, toys, toyCount, DefaultFadeRadius, out float wallHeight))
            {
                _renderer.enabled = false;
                return;
            }

            _root.transform.localScale = new Vector3(1f, wallHeight, 1f);
            _block.SetVector(Toy0Id, toyCount > 0 ? toys[0] : InactiveToy);
            _block.SetVector(Toy1Id, toyCount > 1 ? toys[1] : InactiveToy);
            _block.SetVector(Toy2Id, toyCount > 2 ? toys[2] : InactiveToy);
            _block.SetVector(Toy3Id, toyCount > 3 ? toys[3] : InactiveToy);
            _renderer.SetPropertyBlock(_block);
            _renderer.enabled = true;
        }

        public void Dispose()
        {
            if (_renderer != null)
            {
                _renderer.enabled = false;
                _renderer.sharedMaterial = null;
            }

            if (_root != null)
            {
                MeshFilter filter = _root.GetComponent<MeshFilter>();
                if (filter != null)
                    filter.sharedMesh = null;
            }

            UnityEngine.Object.Destroy(_mesh);
            UnityEngine.Object.Destroy(_material);
            UnityEngine.Object.Destroy(_root);
        }

        private static void BuildStadiumOutline(FerrofluidGrabEnclosure enclosure, out Vector2[] points)
        {
            float radius = enclosure.Radius;
            float extension = enclosure.RearExtension;
            float rearCenterZ = -extension - radius;
            if (extension == 0f)
            {
                // Pure circle: 256 uniform segments, 128 per semicircle, rear center seam exact.
                const int circleSegments = FrontArcSegments * 2;
                points = new Vector2[circleSegments + 1];
                for (int i = 0; i < circleSegments; i++)
                {
                    float angle = i * Mathf.PI * 2f / circleSegments;
                    points[i] = new Vector2(-Mathf.Sin(angle) * radius, -Mathf.Cos(angle) * radius);
                }

                points[circleSegments] = new Vector2(0f, rearCenterZ);
                return;
            }

            List<Vector2> outline = new((HalfArcSegments * 2) + FrontArcSegments + 4)
            {
                new Vector2(0f, rearCenterZ),
            };

            // Left rear quarter arc: rear center to the left tangent point, heading left first.
            for (int i = 1; i <= HalfArcSegments; i++)
                outline.Add(RearArcPoint(radius, extension, i * Mathf.PI * 0.5f / HalfArcSegments, left: true));

            // Left straight wall runs forward from the rear tangent to the front tangent.
            outline.Add(new Vector2(-radius, 0f));

            // Front semicircle passes through front center heading towards +X.
            for (int i = 1; i <= FrontArcSegments; i++)
                outline.Add(FrontArcPoint(radius, i * Mathf.PI / FrontArcSegments));

            // Right straight wall runs backwards to the rear tangent.
            outline.Add(new Vector2(radius, -extension));

            // Right rear quarter arc: right tangent point back towards the rear center.
            for (int i = HalfArcSegments - 1; i >= 1; i--)
                outline.Add(RearArcPoint(radius, extension, i * Mathf.PI * 0.5f / HalfArcSegments, left: false));

            outline.Add(new Vector2(0f, rearCenterZ));
            points = outline.ToArray();
        }

        private static void BuildCroppedOutline(FerrofluidGrabEnclosure enclosure, float rearZ, out Vector2[] points)
        {
            BuildStadiumOutline(enclosure, out Vector2[] stadium);
            int loopCount = stadium.Length - 1;
            List<Vector2> clipped = new(loopCount + 2);
            Vector2 previous = stadium[loopCount - 1];
            bool previousInside = previous.y >= rearZ;
            for (int i = 0; i < loopCount; i++)
            {
                Vector2 current = stadium[i];
                bool inside = current.y >= rearZ;
                if (inside != previousInside)
                {
                    float fraction = (rearZ - previous.y) / (current.y - previous.y);
                    if (fraction > 0f && fraction < 1f)
                        clipped.Add(Vector2.LerpUnclamped(previous, current, fraction));
                }

                if (inside)
                    clipped.Add(current);
                previous = current;
                previousInside = inside;
            }

            if (clipped.Count < 3)
                throw new InvalidOperationException("Ferrofluid enclosure rear plane removes the wall region.");

            // The closing chord at z == rearZ crosses x = 0; split it there so the open strip
            // starts and ends on the rear-center seam exactly like the uncropped outline.
            int chordStart = -1;
            for (int i = 0; i < clipped.Count; i++)
            {
                Vector2 a = clipped[i];
                Vector2 b = clipped[(i + 1) % clipped.Count];
                if (Mathf.Abs(a.y - rearZ) < CropEpsilon && Mathf.Abs(b.y - rearZ) < CropEpsilon
                    && a.x > 0f && b.x < 0f)
                {
                    chordStart = i;
                    break;
                }
            }

            if (chordStart < 0)
                throw new InvalidOperationException("Ferrofluid enclosure rear plane produced no rear chord edge.");

            List<Vector2> opened = new(clipped.Count + 2);
            Vector2 midpoint = new(0f, rearZ);
            opened.Add(midpoint);
            for (int step = 1; step <= clipped.Count; step++)
                opened.Add(clipped[(chordStart + step) % clipped.Count]);
            opened.Add(midpoint);
            points = opened.ToArray();
        }

        private static Vector2 RearArcPoint(float radius, float extension, float angle, bool left)
        {
            float x = Mathf.Sin(angle) * radius;
            return new Vector2(left ? -x : x, -extension - (Mathf.Cos(angle) * radius));
        }

        private static Vector2 FrontArcPoint(float radius, float angle)
            => new(-Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius);
    }
}
