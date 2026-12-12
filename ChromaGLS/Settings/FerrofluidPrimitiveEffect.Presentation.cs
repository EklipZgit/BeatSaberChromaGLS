#nullable enable

using UnityEngine;

namespace ChromaGLS.Settings
{
    internal sealed partial class FerrofluidPrimitiveEffect
    {
        private Plane[]? _presentationPlanes;
        private bool _normalsPending = true;
        private Mesh? _shadowMaskMesh;

        private void EnableCameraPresentation()
        {
            _presentationPlanes = new Plane[6];
            _simulation!.EnableCameraPresentation();
            if (isActiveAndEnabled)
                Camera.onPreCull += PrepareCameraPresentation;
        }

        private void UpdatePresentation()
        {
            if (_presentationPlanes == null)
            {
                _floorShadow?.Update();
                return;
            }

            _normalsPending = true;
            _shadowMaskMesh = null;
            _simulation!.InvalidateResolvedSurfaceTaps();
            _simulation.InvalidateMeshPositions();
            _simulation.InvalidateSurfaceDisplacementBounds();
            _floorShadow?.UpdateGeometry();
        }

        private void PrepareCameraPresentation(Camera camera)
        {
#if FERROFLUID_TWEAKS
            long preCullStart = FerrofluidStutterCounters.BeginTimer();
#endif
            FerrofluidGpuSimulation simulation = _simulation!;
            FerrofluidFloorShadow? shadow = _floorShadow;
            int layers = camera.cullingMask;
            bool drawsBody = (layers & (1 << gameObject.layer)) != 0;
            bool drawsShadow = shadow != null && (layers & (1 << shadow.Layer)) != 0;
            if (!drawsBody && !drawsShadow)
                return;

            Bounds bodyBounds = simulation.PresentationBounds;
            Bounds shadowBounds = drawsShadow ? shadow!.Bounds : default;
            bool bodyVisible = false;
            bool shadowVisible = false;
            IncludeFrustum(camera.cullingMatrix, bodyBounds, shadowBounds, drawsBody, drawsShadow, ref bodyVisible, ref shadowVisible);
            if (camera.stereoEnabled && ((drawsBody && !bodyVisible) || (drawsShadow && !shadowVisible)))
            {
                IncludeEye(camera, Camera.StereoscopicEye.Left, bodyBounds, shadowBounds, drawsBody, drawsShadow, ref bodyVisible, ref shadowVisible);
                IncludeEye(camera, Camera.StereoscopicEye.Right, bodyBounds, shadowBounds, drawsBody, drawsShadow, ref bodyVisible, ref shadowVisible);
            }

            if (!bodyVisible && !shadowVisible)
                return;

            simulation.EnsurePresentationHeightMap();
            bool spikePresentation = simulation.SupportsSpikePresentation;
            bool shareBodyMesh = !spikePresentation;
            if (_useMeshLod && (bodyVisible || (!spikePresentation && shadowVisible)))
                simulation.UpdatePrimitiveMeshLod(simulation.CalculatePrimitiveScreenHeight(camera));
            if (bodyVisible && spikePresentation)
            {
                if (simulation.PrepareCameraSmoothing(camera, bodyBounds, _presentationPlanes!))
                {
                    _normalsPending = true;
                    simulation.InvalidateMeshPositions();
                }

                if (_normalsPending)
                {
                    simulation.RenderSurfaceNormals();
                    _normalsPending = false;
                }

                shareBodyMesh = !simulation.HasClippedSurface && simulation.SurfaceSmoothingWidth == simulation.ShadowSmoothingWidth;
            }

            if (bodyVisible && shareBodyMesh)
                simulation.PrepareMeshPositions();

            // The mask also feeds the toy's reflections, even if its projected floor quad is off screen.
            if (shadow != null && (bodyVisible || shadowVisible))
            {
                Mesh mesh = shareBodyMesh ? simulation.SurfaceMesh : simulation.ShadowOnlyMesh;
                if (_shadowMaskMesh != mesh)
                {
                    // A spike outside the view can still cast a visible shadow.
                    if (!bodyVisible || !shareBodyMesh)
                        simulation.DisableMeshPositions();
                    if (simulation.SupportsSpikePresentation)
                        simulation.EnsureResolvedSurfaceTaps();
                    shadow.RenderMask(mesh);
                    _shadowMaskMesh = mesh;
                }
            }

            if (bodyVisible && !shareBodyMesh)
                simulation.PrepareMeshPositions();
#if FERROFLUID_TWEAKS
            FerrofluidStutterCounters.AddPreCull(preCullStart);
#endif
        }

        private void IncludeEye(
            Camera camera,
            Camera.StereoscopicEye eye,
            Bounds bodyBounds,
            Bounds shadowBounds,
            bool drawsBody,
            bool drawsShadow,
            ref bool bodyVisible,
            ref bool shadowVisible)
        {
            Matrix4x4 matrix = camera.GetStereoProjectionMatrix(eye) * camera.GetStereoViewMatrix(eye);
            IncludeFrustum(matrix, bodyBounds, shadowBounds, drawsBody, drawsShadow, ref bodyVisible, ref shadowVisible);
        }

        private void IncludeFrustum(
            Matrix4x4 matrix,
            Bounds bodyBounds,
            Bounds shadowBounds,
            bool drawsBody,
            bool drawsShadow,
            ref bool bodyVisible,
            ref bool shadowVisible)
        {
            Plane[] planes = _presentationPlanes!;
            GeometryUtility.CalculateFrustumPlanes(matrix, planes);
            bodyVisible |= drawsBody && GeometryUtility.TestPlanesAABB(planes, bodyBounds);
            shadowVisible |= drawsShadow && GeometryUtility.TestPlanesAABB(planes, shadowBounds);
        }
    }
}
