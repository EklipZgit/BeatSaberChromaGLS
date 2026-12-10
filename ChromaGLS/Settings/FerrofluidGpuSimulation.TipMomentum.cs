#nullable enable

using UnityEngine;
using UnityEngine.Rendering;

namespace ChromaGLS.Settings
{
    internal sealed partial class FerrofluidGpuSimulation
    {
        private static readonly int PrimitiveTipStateValidId = Shader.PropertyToID("_PrimitiveTipStateValid");
        private static readonly int PrimitiveTipHomeSpringId = Shader.PropertyToID("_PrimitiveTipHomeSpring");
        private static readonly int PrimitiveTipHomeLimitId = Shader.PropertyToID("_PrimitiveTipHomeLimit");
        private static readonly int PrimitiveTipFrameRotationId = Shader.PropertyToID("_PrimitiveTipFrameRotation");
        private static readonly int TipVelocityTextureId = Shader.PropertyToID("_TipVelocityTex");

        private RenderTexture? _tipVelocityA;
        private RenderTexture? _tipVelocityB;
        private RenderTexture? _tipVelocityCurrent;
        private CommandBuffer? _tipUpdateA;
        private CommandBuffer? _tipUpdateB;
        private bool _tipStateValid;

        private void InitializeTipMomentum()
        {
            if (_shape == FerrofluidSurfaceShape.Torus || SystemInfo.supportedRenderTargetCount < 2)
                return;

            int pass = _surfaceMaterial.FindPass("FERROFLUID_TIP_MOMENTUM");
            if (pass < 0)
                throw new System.InvalidOperationException("The ferrofluid shader lacks the tip momentum pass. Rebuild the shader bundle.");

            _tipVelocityA = CreateRenderTexture("ChromaGLS Ferrofluid Tip Velocities A", _particleTextureSize, FilterMode.Point, TextureWrapMode.Clamp);
            _tipVelocityB = CreateRenderTexture("ChromaGLS Ferrofluid Tip Velocities B", _particleTextureSize, FilterMode.Point, TextureWrapMode.Clamp);
            _tipUpdateA = CreateTipUpdateCommands(_springStateA!, _tipVelocityA, pass);
            _tipUpdateB = CreateTipUpdateCommands(_springStateB!, _tipVelocityB, pass);
        }

        private CommandBuffer CreateTipUpdateCommands(RenderTexture spring, RenderTexture velocity, int pass)
        {
            var commands = new CommandBuffer { name = "ChromaGLS Ferrofluid Tip Momentum" };
            commands.SetRenderTarget(new RenderTargetIdentifier[] { spring, velocity }, BuiltinRenderTextureType.None);
            commands.DrawProcedural(Matrix4x4.identity, _surfaceMaterial, pass, MeshTopology.Triangles, 3);
            return commands;
        }

        private void AdvanceTipMomentum()
        {
            bool writeToA = ReferenceEquals(_springNext, _springStateA);
            RenderTexture active = RenderTexture.active;
            try
            {
                Graphics.ExecuteCommandBuffer(writeToA ? _tipUpdateA! : _tipUpdateB!);
            }
            finally
            {
                RenderTexture.active = active;
            }

            _tipVelocityCurrent = writeToA ? _tipVelocityA : _tipVelocityB;
            _surfaceMaterial.SetTexture(TipVelocityTextureId, _tipVelocityCurrent);
            RecordSnapshotTexture(_surfaceMaterial, TipVelocityTextureId, _tipVelocityCurrent);
            if (!_tipStateValid)
                SetTipStateValid(true);
        }

        private void SetTipStateValid(bool valid)
        {
            _tipStateValid = valid;
            float value = valid ? 1f : 0f;
            _surfaceMaterial.SetFloat(PrimitiveTipStateValidId, value);
            RecordSnapshotFloat(_surfaceMaterial, PrimitiveTipStateValidId, value);
        }

        private void ReleaseTipMomentum()
        {
            if (_tipUpdateA == null)
                return;

            _tipUpdateA.Release();
            _tipUpdateB!.Release();
            _tipUpdateA = null;
            _tipUpdateB = null;
            _tipVelocityA!.Release();
            _tipVelocityB!.Release();
            UnityEngine.Object.Destroy(_tipVelocityA);
            UnityEngine.Object.Destroy(_tipVelocityB);
            _tipVelocityA = null;
            _tipVelocityB = null;
            _tipVelocityCurrent = null;
            _surfaceMaterial.SetTexture(TipVelocityTextureId, null);
            RecordSnapshotTexture(_surfaceMaterial, TipVelocityTextureId, null);
            SetTipStateValid(false);
        }
    }
}
