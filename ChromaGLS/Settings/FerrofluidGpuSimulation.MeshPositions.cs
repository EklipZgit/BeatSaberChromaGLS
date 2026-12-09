#nullable enable

using UnityEngine;
using UnityEngine.Rendering;

namespace ChromaGLS.Settings
{
    internal sealed partial class FerrofluidGpuSimulation
    {
        private const string MeshPositionKeyword = "FERROFLUID_MESH_POSITIONS";

        private const int MeshPositionMinimumVertexCount = 257 * 257;

        private RenderTexture? _meshPositionTexture;
        private ComputeBuffer? _meshPositionCoordinates;
        private CommandBuffer? _meshPositionCommands;
        private Mesh? _bakedMeshPositions;
        private int _meshPositionPass = -1;
        private bool _meshPositionsEnabled;

        private void InitializeMeshPositions()
        {
            if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Direct3D11
                || !SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBFloat)
                || !SystemInfo.supportsComputeShaders)
            {
                return;
            }

            _meshPositionPass = _surfaceMaterial.FindPass("FERROFLUID_BAKE_MESH_POSITIONS");
            if (_meshPositionPass >= 0)
                _meshPositionCommands = new CommandBuffer { name = "ChromaGLS Ferrofluid Mesh Positions" };
        }

        internal void InvalidateMeshPositions()
            => _bakedMeshPositions = null;

        // Rebakes the exact displaced grid once per presented mesh; the depth, beauty, and shadow
        // draws then read world positions with integer loads instead of per-vertex field taps.
        internal void PrepareMeshPositions()
        {
            // The 128 tier costs less with direct displacement; 256 is the first measured win.
            if (_meshPositionCommands == null || !_useSurfaceNormals || _surfaceMesh.vertexCount < MeshPositionMinimumVertexCount)
            {
                DisableMeshPositions();
                return;
            }

            if (_bakedMeshPositions != _surfaceMesh)
            {
                RenderTexture target = PrepareMeshPositionTexture();
                int side = Mathf.RoundToInt(Mathf.Sqrt(_surfaceMesh.vertexCount));
                _surfaceMaterial.SetFloat("_MeshPositionResolution", side - 1);
                RecordSnapshotFloat(_surfaceMaterial, "_MeshPositionResolution", side - 1);
                int row = side == target.width ? 0 : _primitiveLod;
                _surfaceMaterial.SetInt("_MeshPositionCoordinateOffset", row * target.width);
                _meshPositionCommands.Clear();
                _meshPositionCommands.SetRenderTarget(target);
                _meshPositionCommands.SetViewport(new Rect(0f, 0f, side, side));
                _meshPositionCommands.DrawProcedural(
                    _renderer.localToWorldMatrix,
                    _surfaceMaterial,
                    _meshPositionPass,
                    MeshTopology.Triangles,
                    3);
                RenderTexture previous = RenderTexture.active;
                try
                {
                    Graphics.ExecuteCommandBuffer(_meshPositionCommands);
                }
                finally
                {
                    RenderTexture.active = previous;
                }

                _bakedMeshPositions = _surfaceMesh;
            }

            if (!_meshPositionsEnabled)
            {
                _surfaceMaterial.EnableKeyword(MeshPositionKeyword);
                _meshPositionsEnabled = true;
            }
        }

        internal void DisableMeshPositions()
        {
            if (_meshPositionsEnabled)
            {
                _surfaceMaterial.DisableKeyword(MeshPositionKeyword);
                _meshPositionsEnabled = false;
            }
        }

        private RenderTexture PrepareMeshPositionTexture()
        {
            int size = _surfaceResolution + 1;
            if (_meshPositionTexture != null && _meshPositionTexture.width == size)
                return _meshPositionTexture;

            ReleaseMeshPositionTexture();
            RenderTexture texture = CreateRenderTexture(
                "ChromaGLS Ferrofluid Mesh Positions",
                size,
                FilterMode.Point,
                TextureWrapMode.Clamp);
            _meshPositionTexture = texture;
            _surfaceMaterial.SetTexture("_MeshPositionTex", texture);
            RecordSnapshotTexture(_surfaceMaterial, "_MeshPositionTex", texture);
            PrepareMeshPositionCoordinates(size);
            return texture;
        }

        private void PrepareMeshPositionCoordinates(int side)
        {
            var coordinates = new float[side * (1 + PrimitiveLodResolutions.Length)];
            for (int row = 0; row <= PrimitiveLodResolutions.Length; row++)
            {
                int resolution = row == 0 ? side - 1 : PrimitiveLodResolutions[row - 1];
                if (resolution >= side)
                    continue;

                int start = row * side;
                for (int column = 0; column <= resolution; column++)
                    coordinates[start + column] = (float)column / resolution;
            }

            var buffer = new ComputeBuffer(coordinates.Length, sizeof(float));
            buffer.SetData(coordinates);
            _meshPositionCoordinates = buffer;
            _surfaceMaterial.SetBuffer("_MeshPositionCoordinates", buffer);
        }

        private void ReleaseMeshPositionTexture()
        {
            _meshPositionCoordinates?.Release();
            _meshPositionCoordinates = null;
            if (_meshPositionTexture == null)
                return;

            _meshPositionTexture.Release();
            UnityEngine.Object.Destroy(_meshPositionTexture);
            _meshPositionTexture = null;
        }

        private void ReleaseMeshPositions()
        {
            DisableMeshPositions();
            if (_meshPositionCommands != null)
            {
                _meshPositionCommands.Release();
                _meshPositionCommands = null;
            }

            ReleaseMeshPositionTexture();
        }
    }
}
