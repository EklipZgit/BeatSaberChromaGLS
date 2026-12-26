using System;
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
    internal readonly struct RibbonColliderInfo
    {
        internal readonly int ColliderInstanceId;
        internal readonly Vector3 Position;
        internal readonly Quaternion Rotation;
        internal readonly Quaternion InverseRotation;
        internal readonly float CurveCoefficient;
        internal readonly float LeftExtent;
        internal readonly float RightExtent;

        internal RibbonColliderInfo(
            int colliderInstanceId,
            Vector3 position,
            Quaternion rotation,
            float curveCoefficient,
            float leftExtent,
            float rightExtent)
        {
            ColliderInstanceId = colliderInstanceId;
            Position = position;
            Rotation = rotation;
            InverseRotation = Quaternion.Inverse(rotation);
            CurveCoefficient = curveCoefficient;
            LeftExtent = leftExtent;
            RightExtent = rightExtent;
        }
    }

    // Committed menu lights publish their core geometry and visibility here; the physics world mirrors
    // each live source as a nonconvex MeshCollider inside its own local scene so fidget bodies can
    // collide with menu lights without colliders ever entering the visual/menu scene.
    internal sealed class MenuLightCollisionSource : IDisposable
    {
        private static readonly List<MenuLightCollisionSource> _sources = new();

        internal MenuLightCollisionSource(MenuLightMeshes meshes, bool enabled)
        {
            Meshes = meshes;
            Enabled = enabled;
            _sources.Add(this);
            Changed?.Invoke(this, true);
        }

        internal static event Action<MenuLightCollisionSource, bool>? Changed;

        internal static event Action<MenuLightCollisionSource>? Removed;

        internal static IReadOnlyList<MenuLightCollisionSource> Sources => _sources;

        internal MenuLightMeshes Meshes { get; private set; }

        internal bool Enabled { get; private set; }

        internal void Update(MenuLightMeshes meshes)
        {
            Meshes = meshes;
            Changed?.Invoke(this, true);
        }

        internal void SetEnabled(bool enabled)
        {
            if (Enabled == enabled)
                return;

            Enabled = enabled;
            Changed?.Invoke(this, false);
        }

        public void Dispose()
        {
            if (!_sources.Remove(this))
                return;

            Removed?.Invoke(this);
        }
    }

    // Owns the physics-scene copies: one static proxy per registered source, sharing a grippy,
    // soft light material; the sphere keeps its independently tuned response.
    internal sealed class FerrofluidMenuLightContacts : IDisposable
    {
        private readonly FerrofluidPhysicsWorld _world;
        private readonly FerroMaterial _material;
        private readonly Dictionary<MenuLightCollisionSource, Proxy> _proxies = new();
        private volatile RibbonColliderInfo[] _ribbonColliders = Array.Empty<RibbonColliderInfo>();
        private bool _disposed;

        internal FerrofluidMenuLightContacts(FerrofluidPhysicsWorld world)
        {
            _world = world;
            _material = CreateContactMaterial();
            MenuLightCollisionSource.Changed += OnSourceChanged;
            MenuLightCollisionSource.Removed += OnSourceRemoved;
            foreach (MenuLightCollisionSource source in MenuLightCollisionSource.Sources)
                OnSourceChanged(source, true);
        }

        internal RibbonColliderInfo[] RibbonColliders => _ribbonColliders;

        internal static FerroMaterial CreateContactMaterial()
            => new("ChromaGLS Menu Light Contact")
            {
                dynamicFriction = .2f,
                staticFriction = .5f,
                frictionCombine = FerroMaterialCombine.Minimum,

                // A softer light limits cube rebound. The sphere's higher Maximum
                // combine keeps its independently tuned response.
                bounciness = .3f,
                bounceCombine = FerroMaterialCombine.Minimum,
                hideFlags = HideFlags.DontSave,
            };

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            MenuLightCollisionSource.Changed -= OnSourceChanged;
            MenuLightCollisionSource.Removed -= OnSourceRemoved;
            foreach (Proxy proxy in _proxies.Values)
                proxy.Dispose();
            _proxies.Clear();
            _ribbonColliders = Array.Empty<RibbonColliderInfo>();
            UnityEngine.Object.Destroy(_material);
        }

        private void OnSourceChanged(MenuLightCollisionSource source, bool geometryChanged)
        {
            if (!_proxies.TryGetValue(source, out Proxy? proxy))
                _proxies.Add(source, new Proxy(_world, source, _material));
            else if (geometryChanged)
                proxy.SetGeometry(source);
            else
                proxy.SetEnabled(source.Enabled);

            RebuildRibbonColliders();
        }

        private void OnSourceRemoved(MenuLightCollisionSource source)
        {
            if (!_proxies.TryGetValue(source, out Proxy? proxy))
                return;

            _proxies.Remove(source);
            proxy.Dispose();
            RebuildRibbonColliders();
        }

        private void RebuildRibbonColliders()
        {
            if (_proxies.Count == 0)
            {
                _ribbonColliders = Array.Empty<RibbonColliderInfo>();
                return;
            }

            List<RibbonColliderInfo> ribbons = new();
            foreach (Proxy proxy in _proxies.Values)
            {
                MenuLightRibbonProfile profile = proxy.Meshes.RibbonProfile;
                if (!proxy.Enabled || !profile.IsParabola)
                    continue;

                ribbons.Add(new RibbonColliderInfo(
                    proxy.ColliderInstanceId,
                    proxy.Meshes.Position,
                    proxy.Meshes.Rotation,
                    profile.CurveCoefficient,
                    profile.LeftExtent,
                    profile.RightExtent));
            }

            _ribbonColliders = ribbons.ToArray();
        }

        private sealed class Proxy : IDisposable
        {
            private const float SubfloorSkirtDepth = .03f;
            private readonly GameObject _root;
            private readonly MeshCollider _collider;
            private readonly Mesh _mesh;

            internal Proxy(FerrofluidPhysicsWorld world, MenuLightCollisionSource source, FerroMaterial material)
            {
                _root = new GameObject("ChromaGLS Menu Light Contact");
                _root.layer = FerrofluidGrabPhysics.EnclosureLayer;
                world.MoveRootToScene(_root);
                _collider = _root.AddComponent<MeshCollider>();
                _collider.convex = false;
                _collider.sharedMaterial = material;
                _mesh = new Mesh
                {
                    name = "ChromaGLS Menu Light Contact Mesh",
                    hideFlags = HideFlags.DontSave,
                };
                SetGeometry(source);
            }

            internal MenuLightMeshes Meshes { get; private set; }

            internal int ColliderInstanceId => _collider.GetInstanceID();

            internal bool Enabled => _collider.enabled;

            // Rebasing sharedMesh around the vertex swap keeps the previous triangle batch from
            // being cooked against the new vertex data or vice versa.
            internal void SetGeometry(MenuLightCollisionSource source)
            {
                Meshes = source.Meshes;
                _collider.sharedMesh = null;
                _mesh.Clear();
                Vector3[] vertices = source.Meshes.Core.Vertices;
                if (source.Meshes.IsFloorLight)
                {
                    // The floor owns support at y=0. Bury the light's lower rim beyond the contact margin,
                    // leaving its top and every exposed side at their authored positions.
                    vertices = (Vector3[])vertices.Clone();
                    for (int i = 0; i < vertices.Length; i++)
                    {
                        if (vertices[i].y < 0f)
                            vertices[i].y -= SubfloorSkirtDepth;
                    }
                }

                _mesh.vertices = vertices;
                _mesh.triangles = source.Meshes.Core.Triangles;
                _mesh.RecalculateBounds();
                _collider.sharedMesh = _mesh;

                // Unity rejects a thin contact offset until the collider has a shape.
                _collider.contactOffset = source.Meshes.IsFloorLight
                    ? FerrofluidGrabPhysics.PrecisionContactOffset
                    : .001f;
                _root.transform.SetPositionAndRotation(source.Meshes.Position, source.Meshes.Rotation);
                _collider.enabled = source.Enabled;
            }

            internal void SetEnabled(bool enabled)
                => _collider.enabled = enabled;

            public void Dispose()
            {
                // The physics scene can destroy the collider before the menu manager shuts down.
                if (_collider != null)
                {
                    _collider.enabled = false;
                    _collider.sharedMesh = null;
                }

                if (_mesh != null)
                    UnityEngine.Object.Destroy(_mesh);
                if (_root != null)
                    UnityEngine.Object.Destroy(_root);
            }
        }
    }
}
