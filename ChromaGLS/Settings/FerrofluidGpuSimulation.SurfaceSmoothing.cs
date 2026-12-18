#nullable enable

using UnityEngine;

namespace ChromaGLS.Settings
{
    internal sealed partial class FerrofluidGpuSimulation
    {
        private const int FrustumPlaneCount = 6;
        internal const int FarSurfaceSmoothingWidth = 3;
        internal const int MaxSurfaceSmoothingWidth = 10;

        private static readonly int SurfaceFrustumPlanesId = Shader.PropertyToID("_SurfaceFrustumPlanes");
        private static readonly int SurfaceFrustumCountsId = Shader.PropertyToID("_SurfaceFrustumCounts");
        private static readonly int SurfaceVisibilityLeftEyeId = Shader.PropertyToID("_SurfaceVisibilityLeftEye");
        private static readonly int SurfaceVisibilityRightEyeId = Shader.PropertyToID("_SurfaceVisibilityRightEye");
        private static readonly int SurfaceVisibilityBodyId = Shader.PropertyToID("_SurfaceVisibilityBody");
        private static readonly int SurfaceDisplacementBoundsId = Shader.PropertyToID("_SurfaceDisplacementBounds");
        private static readonly int ShadowSmoothingWidthId = Shader.PropertyToID("_ShadowSmoothingWidth");
        private static readonly int SurfaceSmoothingWidthId = Shader.PropertyToID("_SurfaceSmoothingWidth");

        private Vector4[] _surfaceFrustumPlanes = null!;
        private ComputeBuffer? _surfaceDisplacementBounds;
        private int _surfaceDisplacementKernel;
        private bool _surfaceDisplacementPending = true;
        private bool _adaptiveSurfaceSmoothing;
        private bool _surfaceFrustumClipped;
        private Vector4 _surfaceFrustumCounts;
        private Vector4 _surfaceVisibilityLeftEye;
        private Vector4 _surfaceVisibilityRightEye;
        private Vector4 _surfaceVisibilityBody;
        private int _manualSurfaceSmoothingWidth;
        private int _closeSurfaceSmoothingWidth;
        private float _closeSurfaceSmoothingDistance;
        private float _mediumSurfaceSmoothingDistance;
        private float _farSurfaceSmoothingDistance;
        private int _surfaceSmoothingWidth;

        internal bool HasClippedSurface => _surfaceFrustumClipped;

        internal int SurfaceSmoothingWidth => _surfaceSmoothingWidth;

        internal int ShadowSmoothingWidth => _adaptiveSurfaceSmoothing ? FarSurfaceSmoothingWidth : _manualSurfaceSmoothingWidth;

        internal static int SelectSurfaceSmoothingWidth(float distance, float closeDistance, float mediumDistance, float farDistance, int closeWidth)
        {
            int mediumWidth = FarSurfaceSmoothingWidth + ((closeWidth - FarSurfaceSmoothingWidth) / 2);
            float width = EvaluateDistanceCurve(distance, closeDistance, mediumDistance, farDistance, closeWidth, mediumWidth, FarSurfaceSmoothingWidth);
            return Mathf.FloorToInt(width + 0.5f);
        }

        private static float EvaluateDistanceCurve(
            float distance,
            float closeDistance,
            float mediumDistance,
            float farDistance,
            float closeValue,
            float mediumValue,
            float farValue)
            => distance <= mediumDistance
                ? Mathf.Lerp(closeValue, mediumValue, Mathf.InverseLerp(closeDistance, mediumDistance, distance))
                : Mathf.Lerp(mediumValue, farValue, Mathf.InverseLerp(mediumDistance, farDistance, distance));

        private void ConfigureSurfaceSmoothing(Config config)
        {
            _adaptiveSurfaceSmoothing = _deferPrimitiveNormals && _spikesAllowed && config.FerrofluidSpikesEnabled && config.FerroAdaptiveSmoothing;
            _closeSurfaceSmoothingWidth = Mathf.Clamp(config.FerroSmoothingCloseWidth, FarSurfaceSmoothingWidth, MaxSurfaceSmoothingWidth);
            _closeSurfaceSmoothingDistance = config.FerroSmoothingCloseDistance;
            _mediumSurfaceSmoothingDistance = config.FerroSmoothingMediumDistance;
            _farSurfaceSmoothingDistance = config.FerroSmoothingFarDistance;
            _surfaceMaterial.SetFloat(ShadowSmoothingWidthId, ShadowSmoothingWidth);
            SetSurfaceSmoothingWidth(_manualSurfaceSmoothingWidth);
        }

        private void InitializeSurfaceVisibility()
        {
            _surfaceFrustumPlanes = new Vector4[2 * FrustumPlaneCount];
            if (_neighborSlabShader == null || _shape == FerrofluidSurfaceShape.Torus)
                return;

            _surfaceDisplacementKernel = _neighborSlabShader.FindKernel("MeasurePrimitiveDisplacement");
            _surfaceDisplacementBounds = new ComputeBuffer(1, 2 * sizeof(float))
            {
                name = "ChromaGLS Ferrofluid Surface Displacement Bounds",
            };
            _surfaceMaterial.SetBuffer(SurfaceDisplacementBoundsId, _surfaceDisplacementBounds);
        }

        internal void InvalidateSurfaceDisplacementBounds()
            => _surfaceDisplacementPending = true;

        private void MeasureSurfaceDisplacement()
        {
            if (!_surfaceDisplacementPending)
                return;

            ComputeShader shader = _neighborSlabShader!;
            int kernel = _surfaceDisplacementKernel;
            shader.SetInt(ParticleCountId, _particleCount);
            shader.SetInt(ParticleTextureSizeId, _particleTextureSize);
            shader.SetTexture(kernel, SpringStateTextureId, _springCurrent!);
            shader.SetTexture(kernel, SiteBulgeTextureId, _siteBulge!);
            shader.SetBuffer(kernel, SurfaceDisplacementBoundsId, _surfaceDisplacementBounds!);
            shader.Dispatch(kernel, 1, 1, 1);
            _surfaceDisplacementPending = false;
        }

        private bool SetSurfaceSmoothingWidth(int width)
        {
            if (width == _surfaceSmoothingWidth)
                return false;

            _surfaceSmoothingWidth = width;
            _surfaceMaterial.SetFloat(SurfaceSmoothingWidthId, width);
            RecordSnapshotFloat(_surfaceMaterial, "_SurfaceSmoothingWidth", width);
            return true;
        }

        internal bool PrepareCameraSmoothing(Camera camera, Bounds bounds, Plane[] planes)
        {
            Vector3 center = bounds.center;
            float distance = _adaptiveSurfaceSmoothing || _useSurfaceNormals ? Vector3.Distance(camera.transform.position, center) : 0f;
            bool widthChanged = _adaptiveSurfaceSmoothing && SetSurfaceSmoothingWidth(SelectSurfaceSmoothingWidth(
                distance,
                _closeSurfaceSmoothingDistance,
                _mediumSurfaceSmoothingDistance,
                _farSurfaceSmoothingDistance,
                _closeSurfaceSmoothingWidth));
            bool cacheChanged = _useSurfaceNormals && SetSurfaceCacheSize(SelectSurfaceCacheSize(
                distance,
                _config.FerroCacheCloseDistance,
                _config.FerroCacheMediumDistance,
                _config.FerroCacheFarDistance,
                _config.FerroCacheCloseSize,
                _config.FerroCacheMediumSize,
                _config.FerroCacheFarSize));
            bool wasClipped = _surfaceFrustumClipped;
            bool planesChanged = false;
            int firstEye = 0;
            int secondEye = -1;
            float diameter = _shape == FerrofluidSurfaceShape.Torus
                ? bounds.size.magnitude
                : Mathf.Abs(_renderer.transform.lossyScale.x);
            Vector4 leftEye = Vector4.zero;
            Vector4 rightEye = Vector4.zero;
            bool canOcclude = _shape != FerrofluidSurfaceShape.Torus && _surfaceDisplacementBounds != null && !camera.orthographic && _lastFadeAlpha >= 0.999f;
            if (_useSurfaceNormals)
            {
                if (camera.stereoEnabled)
                {
                    Matrix4x4 leftView = camera.GetStereoViewMatrix(Camera.StereoscopicEye.Left);
                    Matrix4x4 rightView = camera.GetStereoViewMatrix(Camera.StereoscopicEye.Right);
                    GeometryUtility.CalculateFrustumPlanes(camera.GetStereoProjectionMatrix(Camera.StereoscopicEye.Left) * leftView, planes);
                    firstEye = CollectSurfaceFrustumPlanes(planes, bounds, 0, ref planesChanged);
                    if (canOcclude)
                        leftEye = CalculateOcclusionEye(leftView.inverse.GetColumn(3), planes[4], center, diameter);
                    GeometryUtility.CalculateFrustumPlanes(camera.GetStereoProjectionMatrix(Camera.StereoscopicEye.Right) * rightView, planes);
                    secondEye = CollectSurfaceFrustumPlanes(planes, bounds, FrustumPlaneCount, ref planesChanged);
                    if (canOcclude)
                        rightEye = CalculateOcclusionEye(rightView.inverse.GetColumn(3), planes[4], center, diameter);
                }
                else
                {
                    Matrix4x4 view = camera.worldToCameraMatrix;
                    GeometryUtility.CalculateFrustumPlanes(camera.projectionMatrix * view, planes);
                    firstEye = CollectSurfaceFrustumPlanes(planes, bounds, 0, ref planesChanged);
                    if (canOcclude)
                        leftEye = CalculateOcclusionEye(view.inverse.GetColumn(3), planes[4], center, diameter);
                }
            }

            bool leftEyeUnrestricted = firstEye == 0 && leftEye.w == 0f;
            bool rightEyeUnrestricted = secondEye == 0 && rightEye.w == 0f;
            _surfaceFrustumClipped = !leftEyeUnrestricted && !rightEyeUnrestricted && (firstEye >= 0 || secondEye >= 0);
            if (!_surfaceFrustumClipped)
            {
                if (wasClipped)
                    _surfaceMaterial.SetVector(SurfaceFrustumCountsId, Vector4.zero);
                return widthChanged || cacheChanged || wasClipped;
            }

            bool useDisplacement = _surfaceDisplacementBounds != null;
            if (useDisplacement)
                MeasureSurfaceDisplacement();

            Vector4 body = new(center.x, center.y, center.z, diameter);
            float padding = _shape == FerrofluidSurfaceShape.Torus
                ? 2f * _shadowDeformationPerScale * _absSourceWorldScale
                : (_presentationHalfExtent - 0.5f) * diameter;
            Vector4 counts = new(firstEye, secondEye, padding, _shape == FerrofluidSurfaceShape.Torus ? 1f : useDisplacement ? 2f : 1f);
            if (wasClipped && !planesChanged && counts == _surfaceFrustumCounts && body == _surfaceVisibilityBody
                && leftEye == _surfaceVisibilityLeftEye && rightEye == _surfaceVisibilityRightEye)
            {
                return widthChanged || cacheChanged;
            }

            _surfaceFrustumCounts = counts;
            _surfaceVisibilityLeftEye = leftEye;
            _surfaceVisibilityRightEye = rightEye;
            _surfaceVisibilityBody = body;
            _surfaceMaterial.SetVector(SurfaceVisibilityLeftEyeId, leftEye);
            _surfaceMaterial.SetVector(SurfaceVisibilityRightEyeId, rightEye);
            _surfaceMaterial.SetVector(SurfaceVisibilityBodyId, body);
            _surfaceMaterial.SetVectorArray(SurfaceFrustumPlanesId, _surfaceFrustumPlanes);
            _surfaceMaterial.SetVector(SurfaceFrustumCountsId, counts);
            return true;
        }

        private static Vector4 CalculateOcclusionEye(Vector3 eye, Plane nearPlane, Vector3 center, float diameter)
        {
            // A near plane inside the core can clip away the surface that would hide rear spikes.
            if (nearPlane.GetDistanceToPoint(center) < 0.5f * diameter)
                return Vector4.zero;

            Vector3 eyeToCenter = center - eye;
            float distance = eyeToCenter.magnitude;
            Vector3 axis = eyeToCenter / distance;
            return new Vector4(axis.x, axis.y, axis.z, distance);
        }

        private int CollectSurfaceFrustumPlanes(Plane[] planes, Bounds bounds, int offset, ref bool changed)
        {
            int count = 0;
            Vector3 extents = bounds.extents;
            foreach (Plane plane in planes)
            {
                Vector3 normal = plane.normal;
                float radius = (Mathf.Abs(normal.x) * extents.x) + (Mathf.Abs(normal.y) * extents.y) + (Mathf.Abs(normal.z) * extents.z);
                float distance = plane.GetDistanceToPoint(bounds.center);
                if (distance < -radius)
                    return -1;
                if (distance < radius)
                {
                    Vector4 value = new(normal.x, normal.y, normal.z, plane.distance);
                    int index = offset + count++;
                    changed |= _surfaceFrustumPlanes[index] != value;
                    _surfaceFrustumPlanes[index] = value;
                }
            }

            return count;
        }
    }
}
