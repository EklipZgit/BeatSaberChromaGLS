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

        // Primitive candidate tiles render once per height pass through a single five-target draw;
        // the torus and devices without five color targets keep the per-texel pass-5 fallback.
        private void InitializePrimitiveCandidates()
        {
            if (_shape == FerrofluidSurfaceShape.Torus || SystemInfo.supportedRenderTargetCount < 5)
            {
                return;
            }

            _candidateTilePass = _simulationMaterial.FindPass("PRIMITIVE_CANDIDATE_TILES");
            if (_candidateTilePass < 0)
            {
                throw new System.InvalidOperationException("The ferrofluid simulation shader lacks the primitive candidate tiles pass; rebuild the shader bundle.");
            }

            _candidatePackPass = _simulationMaterial.FindPass("PACK_PRIMITIVE_CANDIDATES");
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
                _simulationMaterial.SetTexture(PrimitiveCandidateTextureIds[index], _candidateTileTextures[index]);
            }

            _candidateCommands = new CommandBuffer { name = "ChromaGLS Ferrofluid Primitive Candidates" };
            _candidateCommands.SetRenderTarget(_candidateTileTargets, BuiltinRenderTextureType.None);
            _candidateCommands.DrawProcedural(
                Matrix4x4.identity,
                _simulationMaterial,
                _candidateTilePass,
                MeshTopology.Triangles,
                3);
            _simulationMaterial.SetFloat("_PrimitiveCandidatesSorted", 1f);
            RecordSnapshotFloat(_simulationMaterial, "_PrimitiveCandidatesSorted", 1f);
        }

        private void RenderCoarseCandidates()
        {
            if (_candidateCommands == null)
            {
                Graphics.Blit(Texture2D.blackTexture, _coarseCandidates, _simulationMaterial, 5);
                return;
            }

            RenderTexture previous = RenderTexture.active;
            try
            {
                Graphics.ExecuteCommandBuffer(_candidateCommands);
                Graphics.Blit(Texture2D.blackTexture, _coarseCandidates, _simulationMaterial, _candidatePackPass);
            }
            finally
            {
                RenderTexture.active = previous;
            }
        }

        private void ReleasePrimitiveCandidates()
        {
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
