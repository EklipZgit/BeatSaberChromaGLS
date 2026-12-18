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
        private ComputeBuffer? _exactNeighborBuffer;
        private int _neighborSlabKernel;
        private int _solveStepKernel;
        private int _solveTorusStepKernel;
        private float _neighborHalfKernelScale;
        private int _pressurePass = 0;
        private int _forcePass = 1;

        // The slab broad phase only exists for primitive shapes on compute-capable devices;
        // torus and unsupported targets keep the dense pressure/force passes.
        private void InitializePrimitiveNeighbors(ComputeShader? shader)
        {
            if (_shape == FerrofluidSurfaceShape.Torus)
            {
                if (shader == null || !SystemInfo.supportsComputeShaders)
                    return;

                _solveTorusStepKernel = shader.FindKernel("SolveTorusStep");
                if (_solveTorusStepKernel < 0)
                    throw new System.InvalidOperationException("The ferrofluid neighbor slab compute shader lacks the SolveTorusStep kernel; rebuild the shader bundle.");

                _neighborSlabShader = shader;
                return;
            }

            if (!SystemInfo.supportsComputeShaders)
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

            _solveStepKernel = shader.FindKernel("SolvePrimitiveStep");
            if (_solveStepKernel < 0)
            {
                throw new System.InvalidOperationException("The ferrofluid neighbor slab compute shader lacks the SolvePrimitiveStep kernel; rebuild the shader bundle.");
            }

            _pressurePass = _simulationMaterial!.FindPass("PRESSURE_SLABS");
            if (_pressurePass < 0)
            {
                throw new System.InvalidOperationException("The ferrofluid simulation shader lacks the slab pressure pass; rebuild the shader bundle.");
            }

            _forcePass = _simulationMaterial!.FindPass("FORCE_SLABS");
            if (_forcePass < 0)
            {
                throw new System.InvalidOperationException("The ferrofluid simulation shader lacks the slab force pass; rebuild the shader bundle.");
            }

            // Sized for the largest lattice; the dispatch count and particle stride track edits.
            _neighborSlabs = new ComputeBuffer((((PrimitiveMaxLatticeAxis * PrimitiveMaxLatticeAxis) + 31) / 32) * NeighborSlabsPerWord, sizeof(uint))
            {
                name = "ChromaGLS Ferrofluid Neighbor Slabs",
            };
            _simulationMaterial!.SetBuffer(NeighborSlabsId, _neighborSlabs);
            _exactNeighborBuffer = new ComputeBuffer(512 * 32, sizeof(uint))
            {
                name = "ChromaGLS Ferrofluid Exact Neighbors",
            };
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

        // Fuses site kinematics, slabs, pressure + exact neighbors, force, integrate, and
        // sphere compression into one dispatch when the lattice fits a single thread group.
        private bool TrySolvePrimitiveStepCompute(float deltaTimeMilliseconds)
        {
            if (_neighborSlabShader == null || _exactNeighborBuffer == null || _solveStepKernel < 0
                || _particleCount > 512 || _siteSurface == null || _siteVelocity == null || _restSurface == null)
                return false;

            ComputeShader shader = _neighborSlabShader;
            shader.SetFloat("_NeighborHalfKernelScale", _neighborHalfKernelScale);
            shader.SetInt("_ParticleCount", _particleCount);
            shader.SetInt("_ParticleTextureSize", _particleTextureSize);
            shader.SetFloat("_DeltaTimeMilliseconds", deltaTimeMilliseconds);
            shader.SetFloat("_SphereCompressionEnabled", _sphereCompressionEnabled ? 1f : 0f);
            shader.SetFloat("_SurfaceShapeMode", _simulationMaterial!.GetFloat(SurfaceShapeModeId));
            shader.SetFloat("_SurfaceRoundness", _simulationMaterial!.GetFloat(SurfaceRoundnessId));
            shader.SetVector("_PrimitiveYawCosSin", _simulationMaterial!.GetVector(PrimitiveYawCosSinId));
            shader.SetFloat("_PrimitivePressureSpacing", _simulationMaterial!.GetFloat("_PrimitivePressureSpacing"));
            shader.SetFloat("_PrimitiveRestDensityReady", _simulationMaterial!.GetFloat(PrimitiveRestDensityReadyId));
            shader.SetFloat("_H", _simulationMaterial!.GetFloat("_H"));
            shader.SetFloat("_HSQ", _simulationMaterial!.GetFloat("_HSQ"));
            shader.SetFloat("_Mass", _simulationMaterial!.GetFloat("_Mass"));
            shader.SetFloat("_RestDensity", _simulationMaterial!.GetFloat("_RestDensity"));
            shader.SetFloat("_GasConstant", _simulationMaterial!.GetFloat("_GasConstant"));
            shader.SetFloat("_Viscosity", _simulationMaterial!.GetFloat("_Viscosity"));
            shader.SetFloat("_Poly6", _simulationMaterial!.GetFloat("_Poly6"));
            shader.SetFloat("_SpikyGradient", _simulationMaterial!.GetFloat("_SpikyGradient"));
            shader.SetFloat("_ViscosityLaplacian", _simulationMaterial!.GetFloat("_ViscosityLaplacian"));
            shader.SetFloat("_PointerStrength", _simulationMaterial!.GetFloat(PointerStrengthId));
            shader.SetFloat("_SecondaryMagneticFieldStrength", _simulationMaterial!.GetFloat(SecondaryMagneticFieldStrengthId));
            shader.SetFloat("_PointerRadius", _simulationMaterial!.GetFloat("_PointerRadius"));
            shader.SetFloat("_MaximumSlide", _simulationMaterial!.GetFloat("_MaximumSlide"));
            shader.SetFloat("_SlideFraction", _simulationMaterial!.GetFloat("_SlideFraction"));
            shader.SetFloat("_SlideFalloffExponent", _simulationMaterial!.GetFloat("_SlideFalloffExponent"));
            shader.SetFloat("_Elasticity", _simulationMaterial!.GetFloat("_Elasticity"));
            shader.SetFloat("_Damping", _simulationMaterial!.GetFloat("_Damping"));
            shader.SetFloat("_PrimitiveHomeElasticityGain", _simulationMaterial!.GetFloat(PrimitiveHomeElasticityGainId));
            shader.SetFloat("_PrimitiveHomeQuadraticGain", _simulationMaterial!.GetFloat(PrimitiveHomeQuadraticGainId));
            shader.SetFloat("_PrimitiveHomeFarStretchGain", _simulationMaterial!.GetFloat(PrimitiveHomeFarStretchGainId));
            shader.SetFloat("_PrimitiveHomeSoftRange", _simulationMaterial!.GetFloat(PrimitiveHomeSoftRangeId));
            shader.SetFloat("_PrimitiveHomeTravelLimit", _simulationMaterial!.GetFloat(PrimitiveHomeTravelLimitId));
            shader.SetFloat("_PrimitiveHomeDampingGain", _simulationMaterial!.GetFloat(PrimitiveHomeDampingGainId));
            shader.SetFloat("_SphereTransportStepScale", _simulationMaterial!.GetFloat(SphereTransportStepScaleId));
            shader.SetFloat("_SphereCompressionStrength", _simulationMaterial!.GetFloat(SphereCompressionStrengthId));
            shader.SetVector("_PrimitiveMagnetPosition", _simulationMaterial!.GetVector(PrimitiveMagnetPositionId));
            shader.SetVector("_PrimitiveHandPosition", _simulationMaterial!.GetVector(PrimitiveHandPositionId));
            shader.SetVector("_PrimitiveLinearVelocityDelta", _simulationMaterial!.GetVector(PrimitiveLinearVelocityDeltaId));
            shader.SetVector("_PrimitiveAngularVelocityDelta", _simulationMaterial!.GetVector(PrimitiveAngularVelocityDeltaId));
            shader.SetVector("_PrimitivePreviousAngularVelocity", _simulationMaterial!.GetVector(PrimitivePreviousAngularVelocityId));
            shader.SetVector("_PrimitiveAngularVelocity", _simulationMaterial!.GetVector(PrimitiveAngularVelocityId));
            shader.SetMatrix("_PrimitiveFrameRotation", _simulationMaterial!.GetMatrix(PrimitiveFrameRotationId));
            shader.SetTexture(_solveStepKernel, "_StateTex", _currentState!);
            shader.SetTexture(_solveStepKernel, "_RestPositionTex", _restPositionTexture!);
            shader.SetTexture(_solveStepKernel, "_RestSurfaceTex", _restSurface);
            shader.SetTexture(_solveStepKernel, "_NextStateOut", _nextState!);
            shader.SetTexture(_solveStepKernel, "_DensityPressureOut", _densityPressure!);
            shader.SetTexture(_solveStepKernel, "_ForceOut", _force!);
            shader.SetTexture(_solveStepKernel, "_SiteSurfaceOut", _siteSurface);
            shader.SetTexture(_solveStepKernel, "_SiteVelocityOut", _siteVelocity);
            shader.SetBuffer(_solveStepKernel, "_ExactNeighbors", _exactNeighborBuffer);
            shader.Dispatch(_solveStepKernel, 1, 1, 1);

            (_currentState!, _nextState!) = (_nextState!, _currentState!);
            _siteKinematicsFresh = true;
            _simulationMaterial!.SetTexture(StateTextureId, _currentState!);
            RecordSnapshotTexture(_simulationMaterial!, StateTextureId, _currentState!);
            _simulationMaterial!.SetTexture(DensityPressureTextureId, _densityPressure!);
            RecordSnapshotTexture(_simulationMaterial!, DensityPressureTextureId, _densityPressure!);
            _simulationMaterial!.SetTexture(ForceTextureId, _force!);
            RecordSnapshotTexture(_simulationMaterial!, ForceTextureId, _force!);
            _simulationMaterial!.SetTexture(SiteSurfaceTextureId, _siteSurface);
            RecordSnapshotTexture(_simulationMaterial!, SiteSurfaceTextureId, _siteSurface);
            _simulationMaterial!.SetFloat(DeltaTimeMillisecondsId, deltaTimeMilliseconds);
            RecordSnapshotFloat(_simulationMaterial!, DeltaTimeMillisecondsId, deltaTimeMilliseconds);
            return true;
        }

        // Fuses torus pressure, force, and integration into one dispatch when the lattice fits
        // a single thread group. Larger custom densities keep the existing multi-pass solver.
        private bool TrySolveTorusStepCompute(float deltaTimeMilliseconds)
        {
            if (_neighborSlabShader == null || _solveTorusStepKernel < 0 || _particleCount > 512)
                return false;

            ComputeShader shader = _neighborSlabShader;
            shader.SetInt("_ParticleCount", _particleCount);
            shader.SetInt("_ParticleTextureSize", _particleTextureSize);
            shader.SetFloat("_DeltaTimeMilliseconds", deltaTimeMilliseconds);
            shader.SetVector("_DomainScale", _simulationMaterial!.GetVector(DomainScaleId));
            shader.SetVector("_PointerPosition", _simulationMaterial!.GetVector(PointerPositionId));
            shader.SetVector("_SecondaryPointerPosition", _simulationMaterial!.GetVector(SecondaryPointerPositionId));
            shader.SetFloat("_H", _simulationMaterial!.GetFloat("_H"));
            shader.SetFloat("_HSQ", _simulationMaterial!.GetFloat("_HSQ"));
            shader.SetFloat("_Mass", _simulationMaterial!.GetFloat("_Mass"));
            shader.SetFloat("_RestDensity", _simulationMaterial!.GetFloat("_RestDensity"));
            shader.SetFloat("_GasConstant", _simulationMaterial!.GetFloat("_GasConstant"));
            shader.SetFloat("_Viscosity", _simulationMaterial!.GetFloat("_Viscosity"));
            shader.SetFloat("_Poly6", _simulationMaterial!.GetFloat("_Poly6"));
            shader.SetFloat("_SpikyGradient", _simulationMaterial!.GetFloat("_SpikyGradient"));
            shader.SetFloat("_ViscosityLaplacian", _simulationMaterial!.GetFloat("_ViscosityLaplacian"));
            shader.SetFloat("_PointerStrength", _simulationMaterial!.GetFloat(PointerStrengthId));
            shader.SetFloat("_SecondaryMagneticFieldStrength", _simulationMaterial!.GetFloat(SecondaryMagneticFieldStrengthId));
            shader.SetFloat("_PointerRadius", _simulationMaterial!.GetFloat("_PointerRadius"));
            shader.SetFloat("_MaximumSlide", _simulationMaterial!.GetFloat("_MaximumSlide"));
            shader.SetFloat("_SlideFraction", _simulationMaterial!.GetFloat("_SlideFraction"));
            shader.SetFloat("_SlideFalloffExponent", _simulationMaterial!.GetFloat("_SlideFalloffExponent"));
            shader.SetFloat("_Elasticity", _simulationMaterial!.GetFloat("_Elasticity"));
            shader.SetFloat("_Damping", _simulationMaterial!.GetFloat("_Damping"));
            shader.SetTexture(_solveTorusStepKernel, "_StateTex", _currentState!);
            shader.SetTexture(_solveTorusStepKernel, "_RestPositionTex", _restPositionTexture!);
            shader.SetTexture(_solveTorusStepKernel, "_NextStateOut", _nextState!);
            shader.SetTexture(_solveTorusStepKernel, "_DensityPressureOut", _densityPressure!);
            shader.SetTexture(_solveTorusStepKernel, "_ForceOut", _force!);
            shader.Dispatch(_solveTorusStepKernel, 1, 1, 1);

            (_currentState!, _nextState!) = (_nextState!, _currentState!);
            _simulationMaterial!.SetTexture(StateTextureId, _currentState!);
            RecordSnapshotTexture(_simulationMaterial!, StateTextureId, _currentState!);
            _simulationMaterial!.SetTexture(DensityPressureTextureId, _densityPressure!);
            RecordSnapshotTexture(_simulationMaterial!, DensityPressureTextureId, _densityPressure!);
            _simulationMaterial!.SetTexture(ForceTextureId, _force!);
            RecordSnapshotTexture(_simulationMaterial!, ForceTextureId, _force!);
            _simulationMaterial!.SetFloat(DeltaTimeMillisecondsId, deltaTimeMilliseconds);
            RecordSnapshotFloat(_simulationMaterial!, DeltaTimeMillisecondsId, deltaTimeMilliseconds);
            return true;
        }

        private void ReleasePrimitiveNeighbors()
        {
            if (_neighborSlabs != null)
            {
                _neighborSlabs.Release();
                _neighborSlabs = null;
            }

            if (_exactNeighborBuffer != null)
            {
                _exactNeighborBuffer.Release();
                _exactNeighborBuffer = null;
            }

            _neighborSlabShader = null;
        }
    }
}
