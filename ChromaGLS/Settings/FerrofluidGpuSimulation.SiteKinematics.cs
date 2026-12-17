#nullable enable

using UnityEngine;
using UnityEngine.Rendering;

namespace ChromaGLS.Settings
{
    internal sealed partial class FerrofluidGpuSimulation
    {
        private static readonly int SiteVelocityTextureId = Shader.PropertyToID("_SiteVelocityTex");

        private RenderTexture? _siteVelocity;
        private CommandBuffer? _siteKinematicsCommands;

        private void InitializeSiteKinematics()
        {
            if (_siteSurface == null || SystemInfo.supportedRenderTargetCount < 2)
                return;

            int pass = _simulationMaterial!.FindPass("SITE_KINEMATICS");
            if (pass < 0)
                throw new System.InvalidOperationException("The ferrofluid simulation shader lacks the site kinematics pass. Rebuild the shader bundle.");

            _siteVelocity = CreateRenderTexture("ChromaGLS Ferrofluid Site Velocities", _particleTextureSize, FilterMode.Point, TextureWrapMode.Clamp, randomWrite: true);
            _siteKinematicsCommands = new CommandBuffer { name = "ChromaGLS Ferrofluid Site Kinematics" };
            _siteKinematicsCommands.SetRenderTarget(new RenderTargetIdentifier[] { _siteSurface, _siteVelocity }, BuiltinRenderTextureType.None);
            _siteKinematicsCommands.DrawProcedural(Matrix4x4.identity, _simulationMaterial!, pass, MeshTopology.Triangles, 3);
            _simulationMaterial!.SetTexture(SiteVelocityTextureId, _siteVelocity);
            RecordSnapshotTexture(_simulationMaterial!, SiteVelocityTextureId, _siteVelocity);
            _simulationMaterial!.EnableKeyword("FERROFLUID_SITE_VELOCITY");
            _surfaceMaterial.SetTexture(SiteVelocityTextureId, _siteVelocity);
            RecordSnapshotTexture(_surfaceMaterial, SiteVelocityTextureId, _siteVelocity);
            _surfaceMaterial.EnableKeyword("FERROFLUID_SITE_VELOCITY");
        }

        private void RenderSiteKinematics()
        {
            if (_siteKinematicsCommands == null)
            {
                Graphics.Blit(Texture2D.blackTexture, _siteSurface, _simulationMaterial!, 4);
                return;
            }

            RenderTexture previous = RenderTexture.active;
            try
            {
                Graphics.ExecuteCommandBuffer(_siteKinematicsCommands);
            }
            finally
            {
                RenderTexture.active = previous;
            }
        }

        private void ReleaseSiteKinematics()
        {
            if (_siteKinematicsCommands != null)
            {
                _siteKinematicsCommands.Release();
                _siteKinematicsCommands = null;
            }

            if (_siteVelocity != null)
            {
                _siteVelocity.Release();
                UnityEngine.Object.Destroy(_siteVelocity);
                _siteVelocity = null;
            }
        }
    }
}
