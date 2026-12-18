#nullable enable

using UnityEngine;

namespace ChromaGLS.Settings
{
    internal sealed partial class FerrofluidGpuSimulation
    {
        private const float PrimitiveLodReturnMargin = 1.15f;
        private const float PrimitivePrototypeWidth = 0.9f;
        private static readonly int[] PrimitiveLodResolutions = { 352, 256, 128 };
        private static readonly int[] TorusLodResolutions = { 160, 128, 96 };
        private static readonly int[] FluidLodResolutions = { 256, 192, 128, 96, 64 };
        private static readonly float[] PrimitiveLodDropHeights = { 0.75f, 0.35f, 0.16f };
        private static readonly float[] TorusLodDropHeights = { 0.30f, 0.15f, 0.05f };
        private static readonly float[] FluidLodDropHeights = { 0.36f, 0.21f, 0.11f, 0.07f, 0.045f };

        private Mesh _configuredSurfaceMesh;
        private Mesh[]? _primitiveLodMeshes;
        private int _primitiveLod;
        private float _presentationHalfExtent;
        private bool _deferPrimitiveNormals;

        internal Bounds PresentationBounds => _renderer.bounds;

        private int[] MeshLodResolutions => !_spikesAllowed
            ? FluidLodResolutions
            : _shape == FerrofluidSurfaceShape.Torus ? TorusLodResolutions : PrimitiveLodResolutions;

        private float[] MeshLodDropHeights => !_spikesAllowed
            ? FluidLodDropHeights
            : _shape == FerrofluidSurfaceShape.Torus ? TorusLodDropHeights : PrimitiveLodDropHeights;

        internal Mesh ShadowOnlyMesh
            => _primitiveLodMeshes != null && MeshLodResolutions[MeshLodResolutions.Length - 1] < _surfaceResolution
                ? _primitiveLodMeshes[_primitiveLodMeshes.Length - 1]
                : _configuredSurfaceMesh;

        // LOD meshes are built once when the session toggle enables them; the configured
        // resolution stays the owner of the exact mesh used when adaptive is off.
        internal void SetPrimitiveMeshLodEnabled(bool enabled)
        {
            if (enabled == (_primitiveLodMeshes != null))
                return;
            if (enabled)
            {
                int[] resolutions = MeshLodResolutions;
                _primitiveLodMeshes = new Mesh[resolutions.Length];
                for (int i = 0; i < _primitiveLodMeshes.Length; i++)
                    _primitiveLodMeshes[i] = CreateSurfaceMesh(resolutions[i]);
                if (_deferPrimitiveNormals)
                    RefreshPresentationBounds();
                return;
            }

            _primitiveLod = 0;
            SetPresentationMesh(_configuredSurfaceMesh);
            ReleasePrimitiveLodMeshes();
        }

        private void ReleasePrimitiveLodMeshes()
        {
            if (_primitiveLodMeshes == null)
                return;

            foreach (Mesh mesh in _primitiveLodMeshes)
                UnityEngine.Object.Destroy(mesh);
            _primitiveLodMeshes = null;
        }

        private Mesh ResolvePrimitivePresentationMesh()
            => _primitiveLod > 0
                && MeshLodResolutions[_primitiveLod - 1] < _surfaceResolution
                    ? _primitiveLodMeshes![_primitiveLod - 1]
                    : _configuredSurfaceMesh;

        private void SetPresentationMesh(Mesh mesh)
        {
            if (_surfaceMesh == mesh)
                return;

            _surfaceMesh = mesh;
            _meshFilter.sharedMesh = mesh;
        }

        internal static int SelectPrimitiveMeshLod(int current, float relativeHeight)
            => SelectMeshLod(current, relativeHeight, PrimitiveLodDropHeights);

        internal static int SelectFluidMeshLod(int current, float relativeHeight)
            => SelectMeshLod(current, relativeHeight, FluidLodDropHeights);

        internal static int SelectTorusMeshLod(int current, float relativeHeight)
            => SelectMeshLod(current, relativeHeight, TorusLodDropHeights);

        internal static int ResolveFluidMeshResolution(int lod, int configuredResolution)
            => lod > 0 && FluidLodResolutions[lod - 1] < configuredResolution
                ? FluidLodResolutions[lod - 1]
                : configuredResolution;

        internal static int ResolveTorusMeshResolution(int lod, int configuredResolution)
            => lod > 0 && TorusLodResolutions[lod - 1] < configuredResolution
                ? TorusLodResolutions[lod - 1]
                : configuredResolution;

        private static int SelectMeshLod(int current, float relativeHeight, float[] dropHeights)
        {
            while (current > 0 && relativeHeight >= dropHeights[current - 1] * PrimitiveLodReturnMargin)
                current--;
            while (current < dropHeights.Length && relativeHeight < dropHeights[current])
                current++;
            return current;
        }

        internal float CalculatePrimitiveScreenHeight(Camera camera)
        {
            Transform body = _renderer.transform;
            Transform view = camera.transform;
            float radius;
            float depth;
            if (_shape == FerrofluidSurfaceShape.Torus)
            {
                Bounds bounds = PresentationBounds;
                Vector3 center = bounds.center;
                radius = bounds.extents.magnitude;
                depth = Vector3.Dot(center - view.position, view.forward);
            }
            else
            {
                Vector3 scale = body.lossyScale;
                float diameter = Mathf.Max(Mathf.Abs(scale.x), Mathf.Max(Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
                radius = diameter * (_shape == FerrofluidSurfaceShape.RoundedCube ? 0.7f : 0.5f);
                depth = Vector3.Dot(body.position - view.position, view.forward);
            }

            float projectionY = Mathf.Abs(camera.projectionMatrix.m11);
            if (camera.stereoEnabled)
            {
                projectionY = Mathf.Max(
                    projectionY,
                    Mathf.Max(
                        Mathf.Abs(camera.GetStereoProjectionMatrix(Camera.StereoscopicEye.Left).m11),
                        Mathf.Abs(camera.GetStereoProjectionMatrix(Camera.StereoscopicEye.Right).m11)));
            }

            return camera.orthographic
                ? radius * projectionY
                : (depth <= radius ? float.PositiveInfinity : radius * projectionY / Mathf.Sqrt((depth * depth) - (radius * radius)));
        }

        internal void UpdatePrimitiveMeshLod(float relativeHeight)
        {
            if (!_spikesAllowed)
                relativeHeight *= _config.FluidMeshScreenScale;
            int lod = SelectMeshLod(_primitiveLod, relativeHeight, MeshLodDropHeights);
            if (lod == _primitiveLod)
                return;

            _primitiveLod = lod;
            SetPresentationMesh(ResolvePrimitivePresentationMesh());
        }

        internal void EnableCameraPresentation()
        {
            _deferPrimitiveNormals = true;
            RefreshPresentationBounds();
            InitializeMeshPositions();
            if (!_spikesAllowed)
                return;

            ConfigureSurfaceSmoothing(_config);
            if (_adaptiveSurfaceSmoothing)
                ConfigureSurfaceNormals(true);
            InitializeSurfaceVisibility();
        }

        private void RefreshPresentationBounds()
        {
            if (_shape == FerrofluidSurfaceShape.Torus)
            {
                if (!_hasTorusLocalBounds)
                    return;

                _configuredSurfaceMesh.bounds = _torusLocalBounds;
                if (_primitiveLodMeshes != null)
                {
                    foreach (Mesh mesh in _primitiveLodMeshes)
                        mesh.bounds = _torusLocalBounds;
                }

                return;
            }

            // The toy scales uniformly. Leave twice the existing shadow deformation envelope for spike overshoot.
            _presentationHalfExtent = Mathf.Max(_presentationHalfExtent, 0.5f + ((2f * _shadowDeformationPerScale) / PrimitivePrototypeWidth));
            Bounds bounds = new(Vector3.zero, Vector3.one * (2f * _presentationHalfExtent));
            _configuredSurfaceMesh.bounds = bounds;
            if (_primitiveLodMeshes != null)
            {
                foreach (Mesh mesh in _primitiveLodMeshes)
                    mesh.bounds = bounds;
            }
        }
    }
}
