#nullable enable

using UnityEngine;
using UnityEngine.Rendering;

namespace ChromaGLS.Settings
{
    internal sealed partial class FerrofluidGpuSimulation
    {
        internal const int MinSurfaceCacheSize = 128;
        internal const int MaxSurfaceCacheSize = 512;
        private const int SurfaceCacheSizeStep = 32;
        private const int SurfaceNormalPadding = 2;
        private static readonly int SurfaceNormalTextureId = Shader.PropertyToID("_SurfaceNormalTex");
        private static readonly int SurfacePositionTextureId = Shader.PropertyToID("_SurfacePositionTex");
        private static readonly int SurfaceNormalLogicalSizeId = Shader.PropertyToID("_SurfaceNormalLogicalSize");
        private const string ResolvedTapsKeyword = "FERROFLUID_RESOLVED_TAPS";
        private static readonly int ResolvedOffsetTextureId = Shader.PropertyToID("_ResolvedOffsetTex");
        private static readonly int ResolvedFilmTextureId = Shader.PropertyToID("_ResolvedFilmTex");

        private RenderTexture? _surfaceNormalCache;
        private RenderTexture? _surfacePositionCache;
        private RenderTargetIdentifier[]? _surfaceCacheTargets;
        private CommandBuffer? _surfaceNormalCommands;
        private int _surfaceNormalPass = -1;
        private int _surfaceCacheSize;
        private bool _useSurfaceNormals;
        private bool _surfaceNormalsReady;
        private RenderTexture? _resolvedOffsetTex;
        private RenderTexture? _resolvedFilmTex;
        private RenderTargetIdentifier[]? _resolvedTapTargets;
        private CommandBuffer? _resolvedTapCommands;
        private int _resolvedTapPass = -1;
        private bool _resolvedTapsEnabled;
        private bool _resolvedTapsPending;

        // Allocates or frees the baked continuous-normal cache on spikes/lifecycle transitions only.
        private void ConfigureSurfaceNormals(bool wanted)
        {
            if (wanted == _useSurfaceNormals)
            {
                return;
            }

            if (!wanted)
            {
                ReleaseSurfaceNormals();
                return;
            }

            _surfaceNormalPass = _surfaceMaterial.FindPass("FERROFLUID_SURFACE_NORMAL_CACHE");
            if (_surfaceNormalPass < 0)
            {
                throw new System.InvalidOperationException("The ferrofluid surface shader lacks the normal cache pass; rebuild the shader bundle.");
            }

            _useSurfaceNormals = true;
            _surfaceNormalCache = new RenderTexture(
                MaxSurfaceCacheSize + (2 * SurfaceNormalPadding),
                MaxSurfaceCacheSize + (2 * SurfaceNormalPadding),
                0,
                RenderTextureFormat.ARGBHalf,
                RenderTextureReadWrite.Linear)
            {
                name = "ChromaGLS Ferrofluid Surface Normals",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                useMipMap = false,
            };
            _surfaceNormalCache.Create();
            _surfacePositionCache = new RenderTexture(
                MaxSurfaceCacheSize + (2 * SurfaceNormalPadding),
                MaxSurfaceCacheSize + (2 * SurfaceNormalPadding),
                0,
                RenderTextureFormat.ARGBFloat,
                RenderTextureReadWrite.Linear)
            {
                name = "ChromaGLS Ferrofluid Surface Positions",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                useMipMap = false,
            };
            _surfacePositionCache.Create();
            _surfaceCacheTargets = new[] { (RenderTargetIdentifier)_surfaceNormalCache, (RenderTargetIdentifier)_surfacePositionCache };
            _surfaceNormalCommands = new CommandBuffer { name = "ChromaGLS Ferrofluid Surface Normals" };
            SetSurfaceCacheSize(MaxSurfaceCacheSize);
            _surfaceMaterial.SetTexture(SurfaceNormalTextureId, _surfaceNormalCache);
            RecordSnapshotTexture(_surfaceMaterial, SurfaceNormalTextureId, _surfaceNormalCache);
            _surfaceMaterial.SetTexture(SurfacePositionTextureId, _surfacePositionCache);
            RecordSnapshotTexture(_surfaceMaterial, SurfacePositionTextureId, _surfacePositionCache);
            _surfaceNormalsReady = false;

            if (_shape != FerrofluidSurfaceShape.Torus
                && _spikesAllowed
                && SystemInfo.supportedRenderTargetCount >= 2
                && SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RFloat))
            {
                _resolvedTapPass = _surfaceMaterial.FindPass("FERROFLUID_RESOLVE_SURFACE_TAPS");
                if (_resolvedTapPass < 0)
                {
                    throw new System.InvalidOperationException("The ferrofluid surface shader lacks the resolved tap pass; rebuild the shader bundle.");
                }

                _resolvedOffsetTex = CreateResolvedTapTexture(RenderTextureFormat.ARGBFloat, "ChromaGLS Ferrofluid Resolved Offsets");
                _resolvedFilmTex = CreateResolvedTapTexture(RenderTextureFormat.RFloat, "ChromaGLS Ferrofluid Resolved Film");
                _resolvedTapTargets = new[] { (RenderTargetIdentifier)_resolvedOffsetTex, (RenderTargetIdentifier)_resolvedFilmTex };
                _resolvedTapCommands = new CommandBuffer { name = "ChromaGLS Ferrofluid Resolved Taps" };
                _surfaceMaterial.SetTexture(ResolvedOffsetTextureId, _resolvedOffsetTex);
                RecordSnapshotTexture(_surfaceMaterial, ResolvedOffsetTextureId, _resolvedOffsetTex);
                _surfaceMaterial.SetTexture(ResolvedFilmTextureId, _resolvedFilmTex);
                RecordSnapshotTexture(_surfaceMaterial, ResolvedFilmTextureId, _resolvedFilmTex);
                _resolvedTapsPending = true;
            }
        }

        private RenderTexture CreateResolvedTapTexture(RenderTextureFormat format, string name)
        {
            RenderTexture texture = new(
                _heightMap!.width,
                _heightMap!.height,
                0,
                format,
                RenderTextureReadWrite.Linear)
            {
                name = name,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                useMipMap = false,
            };
            texture.Create();
            return texture;
        }

        internal void InvalidateResolvedSurfaceTaps() => _resolvedTapsPending = true;

        internal void EnsureResolvedSurfaceTaps(bool force = false)
        {
            if (_resolvedTapCommands == null)
            {
                return;
            }

            if (_resolvedOffsetTex == null || _resolvedOffsetTex.width != _heightMap!.width || _resolvedOffsetTex.height != _heightMap!.height)
            {
                if (_resolvedOffsetTex != null)
                {
                    _resolvedOffsetTex.Release();
                    UnityEngine.Object.Destroy(_resolvedOffsetTex);
                }

                if (_resolvedFilmTex != null)
                {
                    _resolvedFilmTex.Release();
                    UnityEngine.Object.Destroy(_resolvedFilmTex);
                }

                _resolvedOffsetTex = CreateResolvedTapTexture(RenderTextureFormat.ARGBFloat, "ChromaGLS Ferrofluid Resolved Offsets");
                _resolvedFilmTex = CreateResolvedTapTexture(RenderTextureFormat.RFloat, "ChromaGLS Ferrofluid Resolved Film");
                _resolvedTapTargets = new[] { (RenderTargetIdentifier)_resolvedOffsetTex, (RenderTargetIdentifier)_resolvedFilmTex };
                _surfaceMaterial.SetTexture(ResolvedOffsetTextureId, _resolvedOffsetTex);
                RecordSnapshotTexture(_surfaceMaterial, ResolvedOffsetTextureId, _resolvedOffsetTex);
                _surfaceMaterial.SetTexture(ResolvedFilmTextureId, _resolvedFilmTex);
                RecordSnapshotTexture(_surfaceMaterial, ResolvedFilmTextureId, _resolvedFilmTex);
                force = true;
            }

            if (!force && !_resolvedTapsPending)
            {
                return;
            }

            RenderTexture previous = RenderTexture.active;
            try
            {
                _resolvedTapCommands.Clear();
                _resolvedTapCommands.SetRenderTarget(_resolvedTapTargets!, BuiltinRenderTextureType.None);
                _resolvedTapCommands.SetViewport(new Rect(0f, 0f, _heightMap!.width, _heightMap!.height));
                _resolvedTapCommands.DrawProcedural(
                    _renderer.localToWorldMatrix,
                    _surfaceMaterial,
                    _resolvedTapPass,
                    MeshTopology.Triangles,
                    3);
                Graphics.ExecuteCommandBuffer(_resolvedTapCommands);
            }
            finally
            {
                RenderTexture.active = previous;
            }

            _resolvedTapsPending = false;
            if (!_resolvedTapsEnabled)
            {
                _surfaceMaterial.EnableKeyword(ResolvedTapsKeyword);
                _resolvedTapsEnabled = true;
            }
        }

        internal static int SelectSurfaceCacheSize(
            float distance,
            float closeDistance,
            float mediumDistance,
            float farDistance,
            int closeSize,
            int mediumSize,
            int farSize)
        {
            float size = EvaluateDistanceCurve(distance, closeDistance, mediumDistance, farDistance, closeSize, mediumSize, farSize);
            int bucket = Mathf.FloorToInt((size / SurfaceCacheSizeStep) + 0.5f);
            return Mathf.Clamp(bucket * SurfaceCacheSizeStep, MinSurfaceCacheSize, MaxSurfaceCacheSize);
        }

        private bool SetSurfaceCacheSize(int size)
        {
            if (size == _surfaceCacheSize)
                return false;

            _surfaceCacheSize = size;
            _surfaceMaterial.SetFloat(SurfaceNormalLogicalSizeId, size);
            RecordSnapshotFloat(_surfaceMaterial, SurfaceNormalLogicalSizeId, size);
            return true;
        }

        // Rebakes the continuous field normal + film each presentation; the beauty keyword stays
        // off until the first full bake is submitted so startup frames keep exact vertex normals.
        internal void RenderSurfaceNormals()
        {
            if (!_useSurfaceNormals)
            {
                return;
            }

            EnsureResolvedSurfaceTaps(force: true);
            RenderTexture previous = RenderTexture.active;
            try
            {
                _surfaceNormalCommands!.Clear();
                _surfaceNormalCommands.SetRenderTarget(_surfaceCacheTargets!, BuiltinRenderTextureType.None);

                // The targets stay allocated at full size so crossing a distance bucket only changes the bake area.
                int side = _surfaceCacheSize + (2 * SurfaceNormalPadding);
                _surfaceNormalCommands.SetViewport(new Rect(0f, 0f, side, side));
                _surfaceNormalCommands.DrawProcedural(
                    _renderer.localToWorldMatrix,
                    _surfaceMaterial,
                    _surfaceNormalPass,
                    MeshTopology.Triangles,
                    3);
                Graphics.ExecuteCommandBuffer(_surfaceNormalCommands);
            }
            finally
            {
                RenderTexture.active = previous;
            }

            if (!_surfaceNormalsReady)
            {
                _surfaceMaterial.EnableKeyword("FERROFLUID_CACHED_NORMALS");
                _surfaceNormalsReady = true;
            }
        }

        private void ReleaseSurfaceNormals()
        {
            _surfaceMaterial.DisableKeyword(ResolvedTapsKeyword);
            _surfaceMaterial.SetTexture(ResolvedOffsetTextureId, (Texture?)null);
            RecordSnapshotTexture(_surfaceMaterial, ResolvedOffsetTextureId, null);
            _surfaceMaterial.SetTexture(ResolvedFilmTextureId, (Texture?)null);
            RecordSnapshotTexture(_surfaceMaterial, ResolvedFilmTextureId, null);
            _resolvedTapTargets = null;
            _resolvedTapsEnabled = false;
            _resolvedTapsPending = false;
            if (_resolvedTapCommands != null)
            {
                _resolvedTapCommands.Release();
                _resolvedTapCommands = null;
            }

            if (_resolvedOffsetTex != null)
            {
                _resolvedOffsetTex.Release();
                UnityEngine.Object.Destroy(_resolvedOffsetTex);
                _resolvedOffsetTex = null;
            }

            if (_resolvedFilmTex != null)
            {
                _resolvedFilmTex.Release();
                UnityEngine.Object.Destroy(_resolvedFilmTex);
                _resolvedFilmTex = null;
            }

            _resolvedTapPass = -1;
            _surfaceMaterial.DisableKeyword("FERROFLUID_CACHED_NORMALS");
            _surfaceMaterial.SetTexture(SurfaceNormalTextureId, (Texture?)null);
            RecordSnapshotTexture(_surfaceMaterial, SurfaceNormalTextureId, null);
            _surfaceMaterial.SetTexture(SurfacePositionTextureId, (Texture?)null);
            RecordSnapshotTexture(_surfaceMaterial, SurfacePositionTextureId, null);
            _surfaceCacheTargets = null;
            if (_surfaceNormalCommands != null)
            {
                _surfaceNormalCommands.Release();
                _surfaceNormalCommands = null;
            }

            if (_surfaceNormalCache != null)
            {
                _surfaceNormalCache.Release();
                UnityEngine.Object.Destroy(_surfaceNormalCache);
                _surfaceNormalCache = null;
            }

            if (_surfacePositionCache != null)
            {
                _surfacePositionCache.Release();
                UnityEngine.Object.Destroy(_surfacePositionCache);
                _surfacePositionCache = null;
            }

            _surfaceNormalPass = -1;
            _surfaceCacheSize = 0;
            _useSurfaceNormals = false;
            _surfaceNormalsReady = false;
        }
    }
}
