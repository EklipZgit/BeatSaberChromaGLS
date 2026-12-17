#if !V1_29_1
using System.Collections.Generic;
using UnityEngine;
#if PRE_V1_42_1
using FerroMaterial = UnityEngine.PhysicMaterial;
using FerroMaterialCombine = UnityEngine.PhysicMaterialCombine;
#else
using FerroMaterial = UnityEngine.PhysicsMaterial;
using FerroMaterialCombine = UnityEngine.PhysicsMaterialCombine;
#endif

namespace ChromaGLS.Settings
{
    // A shared static wall lets the solver resolve wall, floor, light, and grab
    // contacts together instead of feeding separate reflected velocities back in.
    internal sealed class FerrofluidEnclosureContacts : System.IDisposable
    {
        private const int ArcSegments = 256;
        private const int VerticalSegments = 5;
        private const float WallHalfHeight = 1000f;

        private readonly GameObject _root;
        private readonly MeshCollider _collider;
        private readonly Mesh _mesh;
        private readonly FerroMaterial _material;

        internal FerrofluidEnclosureContacts(FerrofluidPhysicsWorld world, FerrofluidGrabEnclosure enclosure)
        {
            _root = new GameObject("ChromaGLS Ferrofluid Walls")
            {
                layer = FerrofluidGrabPhysics.EnclosureLayer,
            };
            world.MoveRootToScene(_root);
            _root.transform.SetPositionAndRotation(
                new Vector3(enclosure.Center.x, enclosure.FloorY, enclosure.Center.z),
                Quaternion.LookRotation(enclosure.RearNormal, Vector3.up));
            _material = new FerroMaterial("ChromaGLS Ferrofluid Wall Contact")
            {
                dynamicFriction = FerrofluidGrabPhysics.WallFriction,
                staticFriction = FerrofluidGrabPhysics.WallFriction,
                frictionCombine = FerroMaterialCombine.Minimum,
                bounciness = 0f,
                bounceCombine = FerroMaterialCombine.Minimum,
                hideFlags = HideFlags.DontSave,
            };
            _mesh = CreateMesh(enclosure);
            _collider = _root.AddComponent<MeshCollider>();
            _collider.convex = false;
            _collider.contactOffset = .001f;
            _collider.sharedMesh = _mesh;
            _collider.sharedMaterial = _material;
            ColliderInstanceId = _collider.GetInstanceID();
        }

        internal int ColliderInstanceId { get; }

        internal void SetFriction(float friction)
        {
            float clamped = Mathf.Clamp01(friction);
            _material.dynamicFriction = clamped;
            _material.staticFriction = clamped;
        }

        public void Dispose()
        {
            if (_collider != null)
            {
                _collider.enabled = false;
                _collider.sharedMesh = null;
            }

            Object.Destroy(_mesh);
            Object.Destroy(_material);
            Object.Destroy(_root);
        }

        private static Mesh CreateMesh(FerrofluidGrabEnclosure enclosure)
        {
            List<Vector3> outline = new((ArcSegments * 2) + 2);
            for (int i = 0; i <= ArcSegments; i++)
                outline.Add(ArcPoint(enclosure.Radius, (-Mathf.PI * .5f) + (i * Mathf.PI / ArcSegments)));
            for (int i = 0; i <= ArcSegments; i++)
            {
                if (enclosure.RearExtension == 0f && (i == 0 || i == ArcSegments))
                    continue;

                outline.Add(ArcPoint(enclosure.Radius, (Mathf.PI * .5f) + (i * Mathf.PI / ArcSegments))
                    - (Vector3.forward * enclosure.RearExtension));
            }

            // Constructors also represent a circle cropped by an independent rear plane.
            float rearZ = Vector3.Dot(enclosure.RearPoint - enclosure.Center, enclosure.RearNormal);
            List<Vector3> clipped = new(outline.Count + 2);
            Vector3 previous = outline[outline.Count - 1];
            bool previousInside = previous.z >= rearZ;
            foreach (Vector3 current in outline)
            {
                bool inside = current.z >= rearZ;
                if (inside != previousInside)
                {
                    float fraction = (rearZ - previous.z) / (current.z - previous.z);
                    if (fraction > 0f && fraction < 1f)
                        clipped.Add(Vector3.LerpUnclamped(previous, current, fraction));
                }

                if (inside)
                    clipped.Add(current);
                previous = current;
                previousInside = inside;
            }

            if (clipped.Count < 3)
                throw new System.InvalidOperationException("Ferrofluid enclosure rear plane removes the wall region.");

            // PhysX warns about edges over 500 m. Subdivide the static height without
            // adding colliders or rebuilding geometry during simulation.
            int stride = clipped.Count;
            Vector3[] vertices = new Vector3[stride * (VerticalSegments + 1)];
            int[] triangles = new int[stride * VerticalSegments * 6];
            for (int level = 0; level <= VerticalSegments; level++)
            {
                float height = Mathf.Lerp(-WallHalfHeight, WallHalfHeight, (float)level / VerticalSegments);
                for (int i = 0; i < stride; i++)
                    vertices[(level * stride) + i] = clipped[i] + (Vector3.up * height);
            }

            for (int level = 0; level < VerticalSegments; level++)
            {
                for (int i = 0; i < stride; i++)
                {
                    int next = (i + 1) % stride;
                    int lower = (level * stride) + i;
                    int upper = lower + stride;
                    int lowerNext = (level * stride) + next;
                    int index = ((level * stride) + i) * 6;
                    triangles[index] = lower;
                    triangles[index + 1] = upper;
                    triangles[index + 2] = lowerNext;
                    triangles[index + 3] = lowerNext;
                    triangles[index + 4] = upper;
                    triangles[index + 5] = lowerNext + stride;
                }
            }

            Mesh mesh = new()
            {
                name = "ChromaGLS Ferrofluid Wall Mesh",
                vertices = vertices,
                triangles = triangles,
                hideFlags = HideFlags.DontSave,
            };
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Vector3 ArcPoint(float radius, float angle)
            => new(Mathf.Sin(angle) * radius, 0f, Mathf.Cos(angle) * radius);
    }
}
#endif
