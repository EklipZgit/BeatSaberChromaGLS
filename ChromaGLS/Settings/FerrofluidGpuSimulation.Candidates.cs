#nullable enable

using UnityEngine;
using UnityEngine.Rendering;

namespace ChromaGLS.Settings
{
    internal sealed partial class FerrofluidGpuSimulation
    {
        private static readonly int[] PrimitiveCandidateTextureIds =
        {
            Shader.PropertyToID("_PrimitiveCandidate0"),
            Shader.PropertyToID("_PrimitiveCandidate1"),
            Shader.PropertyToID("_PrimitiveCandidate2"),
            Shader.PropertyToID("_PrimitiveCandidate3"),
            Shader.PropertyToID("_PrimitiveCandidateBounds"),
        };

        private RenderTexture[]? _candidateTileTextures;
        private RenderTargetIdentifier[]? _candidateTileTargets;
        private CommandBuffer? _candidateCommands;
        private int _candidateTilePass = -1;
        private int _candidatePackPass = -1;
        private ComputeShader? _candidateComputeShader;
        private ComputeBuffer? _primitiveCandidateQueries;
        private ComputeBuffer? _primitiveCandidateBuffer;
        private int _candidateQueryKernel;
        private int _candidateFindKernel;
        private int _torusCandidateFindKernel;
        private bool _candidateQueriesDirty;

        private void InvalidatePrimitiveCandidateQueries()
        {
            if (_shape != FerrofluidSurfaceShape.Torus)
                _candidateQueriesDirty = true;
        }

        // Primitive candidates are searched on the compute shader when available, keeping the
        // tile search entirely in shared memory and registers. The torus and devices without
        // compute fall back to the five-target raster tiles, and devices without five color
        // targets keep the per-texel pass-5 fallback.
        private void InitializePrimitiveCandidates(ComputeShader? shader)
        {
            if (_shape == FerrofluidSurfaceShape.Torus)
            {
                _candidateQueryKernel = -1;
                _candidateFindKernel = -1;
                _candidateQueriesDirty = false;
                if (shader != null && SystemInfo.supportsComputeShaders)
                {
                    _candidateComputeShader = shader;
                    _torusCandidateFindKernel = shader.FindKernel("FindTorusCandidates");
                    if (_torusCandidateFindKernel < 0)
                        throw new System.InvalidOperationException("The ferrofluid neighbor slab compute shader lacks the FindTorusCandidates kernel; rebuild the shader bundle.");

                    _primitiveCandidateQueries = new ComputeBuffer(1, 3 * sizeof(float))
                    {
                        name = "ChromaGLS Ferrofluid Candidate Queries",
                    };
                    _primitiveCandidateBuffer = new ComputeBuffer(PrimitiveCandidateMapSize * PrimitiveCandidateMapSize, 10 * sizeof(uint))
                    {
                        name = "ChromaGLS Ferrofluid Candidate Tiles",
                    };
                    _simulationMaterial!.SetBuffer("_PrimitiveCandidateQueries", _primitiveCandidateQueries);
                    _simulationMaterial!.SetBuffer("_PrimitiveCandidateBuffer", _primitiveCandidateBuffer);
                    _simulationMaterial!.SetFloat(CoarseCandidateSizeId, PrimitiveCandidateMapSize);
                    RecordSnapshotFloat(_simulationMaterial!, CoarseCandidateSizeId, PrimitiveCandidateMapSize);
                    _simulationMaterial!.EnableKeyword("FERROFLUID_PRIMITIVE_CANDIDATE_BUFFER");
                }

                return;
            }

            if (shader != null && SystemInfo.supportsComputeShaders)
            {
                _candidateComputeShader = shader;
                _candidateQueryKernel = shader.FindKernel("BuildPrimitiveCandidateQueries");
                if (_candidateQueryKernel < 0)
                    throw new System.InvalidOperationException("The ferrofluid neighbor slab compute shader lacks the BuildPrimitiveCandidateQueries kernel; rebuild the shader bundle.");

                _candidateFindKernel = shader.FindKernel("FindPrimitiveCandidates");
                if (_candidateFindKernel < 0)
                    throw new System.InvalidOperationException("The ferrofluid neighbor slab compute shader lacks the FindPrimitiveCandidates kernel; rebuild the shader bundle.");

                _primitiveCandidateQueries = new ComputeBuffer(PrimitiveCandidateMapSize * PrimitiveCandidateMapSize, 3 * sizeof(float))
                {
                    name = "ChromaGLS Ferrofluid Candidate Queries",
                };
                _primitiveCandidateBuffer = new ComputeBuffer(PrimitiveCandidateMapSize * PrimitiveCandidateMapSize, 10 * sizeof(uint))
                {
                    name = "ChromaGLS Ferrofluid Candidate Tiles",
                };
                _simulationMaterial!.SetBuffer("_PrimitiveCandidateQueries", _primitiveCandidateQueries);
                _simulationMaterial!.SetBuffer("_PrimitiveCandidateBuffer", _primitiveCandidateBuffer);
                _simulationMaterial!.EnableKeyword("FERROFLUID_PRIMITIVE_CANDIDATE_BUFFER");
                _candidateQueriesDirty = true;
                return;
            }

            if (SystemInfo.supportedRenderTargetCount < 5)
            {
                return;
            }

            _candidateTilePass = _simulationMaterial!.FindPass("PRIMITIVE_CANDIDATE_TILES");
            if (_candidateTilePass < 0)
            {
                throw new System.InvalidOperationException("The ferrofluid simulation shader lacks the primitive candidate tiles pass; rebuild the shader bundle.");
            }

            _candidatePackPass = _simulationMaterial!.FindPass("PACK_PRIMITIVE_CANDIDATES");
            if (_candidatePackPass < 0)
            {
                throw new System.InvalidOperationException("The ferrofluid simulation shader lacks the primitive candidate pack pass; rebuild the shader bundle.");
            }

            _candidateTileTextures = new RenderTexture[PrimitiveCandidateTextureIds.Length];
            _candidateTileTargets = new RenderTargetIdentifier[PrimitiveCandidateTextureIds.Length];
            for (int index = 0; index < PrimitiveCandidateTextureIds.Length; index++)
            {
                _candidateTileTextures[index] = CreateRenderTexture(
                    index < 4 ? $"ChromaGLS Ferrofluid Candidate IDs {index}" : "ChromaGLS Ferrofluid Candidate Bounds",
                    PrimitiveCandidateMapSize,
                    FilterMode.Point,
                    TextureWrapMode.Clamp);
                _candidateTileTargets[index] = (RenderTargetIdentifier)_candidateTileTextures[index];
                _simulationMaterial!.SetTexture(PrimitiveCandidateTextureIds[index], _candidateTileTextures[index]);
            }

            _candidateCommands = new CommandBuffer { name = "ChromaGLS Ferrofluid Primitive Candidates" };
            _candidateCommands.SetRenderTarget(_candidateTileTargets, BuiltinRenderTextureType.None);
            _candidateCommands.DrawProcedural(
                Matrix4x4.identity,
                _simulationMaterial!,
                _candidateTilePass,
                MeshTopology.Triangles,
                3);
            _simulationMaterial!.SetFloat("_PrimitiveCandidatesSorted", 1f);
            RecordSnapshotFloat(_simulationMaterial!, "_PrimitiveCandidatesSorted", 1f);
        }

        private void RenderCoarseCandidates()
        {
            if (_candidateComputeShader != null && _primitiveCandidateBuffer != null)
            {
                ComputeShader shader = _candidateComputeShader;
                if (_shape != FerrofluidSurfaceShape.Torus && _candidateQueriesDirty && _candidateQueryKernel >= 0)
                {
                    shader.SetInt("_CoarseCandidateSize", PrimitiveCandidateMapSize);
                    shader.SetFloat("_SurfaceShapeMode", (float)_shape);
                    shader.SetFloat("_SurfaceRoundness", _simulationMaterial!.GetFloat(SurfaceRoundnessId));
                    shader.SetVector("_PrimitiveYawCosSin", _simulationMaterial!.GetVector(PrimitiveYawCosSinId));
                    shader.SetBuffer(_candidateQueryKernel, "_PrimitiveCandidateQueries", _primitiveCandidateQueries);
                    shader.Dispatch(_candidateQueryKernel, 8, 8, 1);
                    _candidateQueriesDirty = false;
                }

                shader.SetInt("_ParticleCount", _particleCount);
                shader.SetInt("_ParticleTextureSize", _particleTextureSize);
                shader.SetInt("_CoarseCandidateSize", PrimitiveCandidateMapSize);
                shader.SetFloat("_HeightMapScale", HeightMapScaleFactor);
                int kernel = _candidateFindKernel;
                if (_shape == FerrofluidSurfaceShape.Torus)
                {
                    kernel = _torusCandidateFindKernel;
                    shader.SetVector("_PerimeterSegments", _simulationMaterial!.GetVector(PerimeterSegmentsId));
                    shader.SetFloat("_CornerRadius", _simulationMaterial!.GetFloat(CornerRadiusId));
                    shader.SetFloat("_RadialRadius", _simulationMaterial!.GetFloat(RadialRadiusId));
                    shader.SetTexture(kernel, "_StateTex", _currentState!);
                }
                else
                {
                    shader.SetFloat("_PrimitiveCellMetric", _simulationMaterial!.GetFloat(PrimitiveCellMetricId));
                    shader.SetTexture(kernel, "_SiteSurfaceTex", _siteSurface!);
                    shader.SetBuffer(kernel, "_PrimitiveCandidateQueries", _primitiveCandidateQueries);
                }

                shader.SetBuffer(kernel, "_PrimitiveCandidateBuffer", _primitiveCandidateBuffer);
                shader.Dispatch(kernel, 8, 8, 1);
                return;
            }

            if (_candidateCommands == null)
            {
                Graphics.Blit(Texture2D.blackTexture, _coarseCandidates!, _simulationMaterial!, 5);
                return;
            }

            RenderTexture previous = RenderTexture.active;
            try
            {
                Graphics.ExecuteCommandBuffer(_candidateCommands);
                Graphics.Blit(Texture2D.blackTexture, _coarseCandidates!, _simulationMaterial!, _candidatePackPass);
            }
            finally
            {
                RenderTexture.active = previous;
            }
        }

        private void ReleasePrimitiveCandidates()
        {
            if (_simulationMaterial != null)
                _simulationMaterial.DisableKeyword("FERROFLUID_PRIMITIVE_CANDIDATE_BUFFER");
            if (_primitiveCandidateQueries != null)
            {
                _primitiveCandidateQueries.Release();
                _primitiveCandidateQueries = null;
            }

            if (_primitiveCandidateBuffer != null)
            {
                _primitiveCandidateBuffer.Release();
                _primitiveCandidateBuffer = null;
            }

            _candidateComputeShader = null;
            _candidateQueryKernel = -1;
            _candidateFindKernel = -1;
            _torusCandidateFindKernel = -1;
            if (_candidateCommands != null)
            {
                _candidateCommands.Release();
                _candidateCommands = null;
            }

            if (_candidateTileTextures != null)
            {
                foreach (RenderTexture texture in _candidateTileTextures)
                {
                    texture.Release();
                    UnityEngine.Object.Destroy(texture);
                }

                _candidateTileTextures = null;
            }

            _candidateTileTargets = null;
            _candidateTilePass = -1;
            _candidatePackPass = -1;
        }
    }
}
