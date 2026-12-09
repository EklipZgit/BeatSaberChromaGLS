#nullable enable

using UnityEngine;

namespace ChromaGLS.Settings
{
    internal sealed partial class FerrofluidGpuSimulation
    {
        private const int NeighborSlabsPerWord = 48;
        private static readonly int NeighborSlabsId = Shader.PropertyToID("_NeighborSlabs");

        private ComputeShader? _neighborSlabShader;
        private ComputeBuffer? _neighborSlabs;
        private int _neighborSlabKernel;
        private float _neighborHalfKernelScale;
        private int _pressurePass = 0;
        private int _forcePass = 1;

        // The slab broad phase only exists for primitive shapes on compute-capable devices;
        // torus and unsupported targets keep the dense pressure/force passes.
        private void InitializePrimitiveNeighbors(ComputeShader? shader)
        {
            if (_shape == FerrofluidSurfaceShape.Torus || !SystemInfo.supportsComputeShaders)
            {
                return;
            }

            if (shader == null)
            {
                throw new System.InvalidOperationException("The ferrofluid neighbor slab compute shader is missing; rebuild the shader bundle.");
            }

            _neighborSlabKernel = shader.FindKernel("BuildNeighborSlabs");
            if (_neighborSlabKernel < 0)
            {
                throw new System.InvalidOperationException("The ferrofluid neighbor slab compute shader lacks the BuildNeighborSlabs kernel; rebuild the shader bundle.");
            }

            _pressurePass = _simulationMaterial.FindPass("PRESSURE_SLABS");
            if (_pressurePass < 0)
            {
                throw new System.InvalidOperationException("The ferrofluid simulation shader lacks the slab pressure pass; rebuild the shader bundle.");
            }

            _forcePass = _simulationMaterial.FindPass("FORCE_SLABS");
            if (_forcePass < 0)
            {
                throw new System.InvalidOperationException("The ferrofluid simulation shader lacks the slab force pass; rebuild the shader bundle.");
            }

            // Sized for the largest lattice; the dispatch count and particle stride track edits.
            _neighborSlabs = new ComputeBuffer((((PrimitiveMaxLatticeAxis * PrimitiveMaxLatticeAxis) + 31) / 32) * NeighborSlabsPerWord, sizeof(uint))
            {
                name = "ChromaGLS Ferrofluid Neighbor Slabs",
            };
            _simulationMaterial.SetBuffer(NeighborSlabsId, _neighborSlabs);
            _neighborSlabShader = shader;
        }

        private void RenderPrimitiveNeighborSlabs()
        {
            if (_neighborSlabShader == null || _neighborSlabs == null)
            {
                return;
            }

            _neighborSlabShader.SetFloat("_NeighborHalfKernelScale", _neighborHalfKernelScale);
            _neighborSlabShader.SetInt("_ParticleCount", _particleCount);
            _neighborSlabShader.SetInt("_ParticleTextureSize", _particleTextureSize);
            _neighborSlabShader.SetTexture(_neighborSlabKernel, "_SiteSurfaceTex", _siteSurface!);
            _neighborSlabShader.SetBuffer(_neighborSlabKernel, "_NeighborSlabs", _neighborSlabs);
            _neighborSlabShader.Dispatch(_neighborSlabKernel, (_particleCount + 31) / 32, 1, 1);
        }

        private void ReleasePrimitiveNeighbors()
        {
            if (_neighborSlabs != null)
            {
                _neighborSlabs.Release();
                _neighborSlabs = null;
            }

            _neighborSlabShader = null;
        }
    }
}
