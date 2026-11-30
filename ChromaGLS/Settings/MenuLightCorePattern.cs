using System.IO;
using System.Reflection;
using UnityEngine;

namespace ChromaGLS.Settings
{
    internal static class MenuLightCorePattern
    {
        private const string TextureResourceName = "ChromaGLS.Settings.menu-light-circles.png";
        private const float TileSizeMeters = 2f;

        // A solid-white patch in the embedded pattern texture, in the same meter units as
        // the planar floor UVs; pinning side faces to this constant keeps them unpatterned.
        internal static readonly Vector2 UnpatternedUV = new(1.6103515625f, .9990234375f);

        private static Texture2D? _texture;

        internal static Texture2D GetTexture()
        {
            if (_texture != null)
                return _texture;

            Assembly assembly = typeof(MenuLightCorePattern).Assembly;
            using Stream? stream = assembly.GetManifestResourceStream(TextureResourceName);
            if (stream == null)
                throw new InvalidDataException($"Embedded resource {TextureResourceName} was not found.");

            byte[] bytes = new byte[stream.Length];
            int offset = 0;
            while (offset < bytes.Length)
            {
                int read = stream.Read(bytes, offset, bytes.Length - offset);
                if (read == 0)
                    throw new EndOfStreamException($"Read {offset} of {bytes.Length} pattern bytes.");

                offset += read;
            }

            Texture2D texture = new(2, 2, TextureFormat.RGBA32, true, true);
            ImageConversion.LoadImage(texture, bytes, true);
            texture.name = "ChromaGLS Menu Light Core Pattern";
            texture.hideFlags = HideFlags.DontSave;
            texture.wrapMode = TextureWrapMode.Repeat;
            texture.filterMode = FilterMode.Trilinear;
            texture.anisoLevel = 4;
            _texture = texture;
            return texture;
        }

        // The pattern is fixed to the light: light-local positions drive the UVs, so the
        // indexed source mesh is expanded to one sequential vertex per index. Ribbon
        // geometry supplies a metric surface net (with explicit cuts at unjoined edges)
        // whose UVs are normalized against its generated atlas; legacy and solid meshes
        // fall back to each triangle's dominant-face projection.
        internal static Mesh CreateMesh(ParabolicFloorLightMeshData data, string name)
        {
            Mesh mesh = new() { name = name };
            AssignMesh(mesh, data);
            return mesh;
        }

        internal static void AssignMesh(Mesh mesh, ParabolicFloorLightMeshData data)
        {
            int count = data.Triangles.Length;
            Vector3[] vertices = new Vector3[count];
            Color[] colors = new Color[count];
            Vector2[] uv = new Vector2[count];
            int[] triangles = new int[count];
            for (int index = 0; index < count; index += 3)
            {
                int aIndex = data.Triangles[index];
                int bIndex = data.Triangles[index + 1];
                int cIndex = data.Triangles[index + 2];
                Vector3 a = data.Vertices[aIndex];
                Vector3 b = data.Vertices[bIndex];
                Vector3 c = data.Vertices[cIndex];
                vertices[index] = a;
                vertices[index + 1] = b;
                vertices[index + 2] = c;
                colors[index] = data.Colors[aIndex];
                colors[index + 1] = data.Colors[bIndex];
                colors[index + 2] = data.Colors[cIndex];
                if (data.SurfaceLayout != null && data.SurfaceUV != null)
                {
                    uv[index] = data.SurfaceLayout.NormalizeUV(data.SurfaceUV[index]);
                    uv[index + 1] = data.SurfaceLayout.NormalizeUV(data.SurfaceUV[index + 1]);
                    uv[index + 2] = data.SurfaceLayout.NormalizeUV(data.SurfaceUV[index + 2]);
                }
                else if (data.PatternUV != null)
                {
                    uv[index] = data.PatternUV[aIndex] / TileSizeMeters;
                    uv[index + 1] = data.PatternUV[bIndex] / TileSizeMeters;
                    uv[index + 2] = data.PatternUV[cIndex] / TileSizeMeters;
                }
                else
                {
                    Vector3 normal = Vector3.Cross(b - a, c - a);
                    float nx = Mathf.Abs(normal.x);
                    float ny = Mathf.Abs(normal.y);
                    float nz = Mathf.Abs(normal.z);
                    uv[index] = FaceUV(a, nx, ny, nz);
                    uv[index + 1] = FaceUV(b, nx, ny, nz);
                    uv[index + 2] = FaceUV(c, nx, ny, nz);
                }

                triangles[index] = index;
                triangles[index + 1] = index + 1;
                triangles[index + 2] = index + 2;
            }

            // Clear before reassigning when the vertex count shrinks; stale triangles must not reference removed verts.
            if (mesh.vertexCount != vertices.Length)
                mesh.Clear();

            mesh.vertices = vertices;
            mesh.triangles = triangles;
            mesh.colors = colors;
            mesh.uv = uv;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
        }

        internal static void Release()
        {
            if (_texture == null)
                return;

            Object.Destroy(_texture);
            _texture = null;
        }

        private static Vector2 FaceUV(Vector3 vertex, float nx, float ny, float nz)
        {
            if (ny >= nx && ny >= nz)
                return new Vector2(vertex.x, vertex.z) / TileSizeMeters;

            if (nx >= nz)
                return new Vector2(vertex.z, vertex.y) / TileSizeMeters;

            return new Vector2(vertex.x, vertex.y) / TileSizeMeters;
        }
    }
}
