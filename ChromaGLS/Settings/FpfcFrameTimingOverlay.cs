#if FERROFLUID_TWEAKS
using System;
#if !PRE_V1_42_1
using System.ComponentModel;
#endif
using ChromaGLS.HarmonyPatches;
using SiraUtil.Tools.FPFC;
using UnityEngine;
using Zenject;

namespace ChromaGLS.Settings
{
    internal sealed class FpfcFrameTimingOverlay : MonoBehaviour
    {
        private const double RefreshSeconds = 0.25;
        private IFPFCSettings _fpfc = null!;
        private GUIStyle _labelStyle = null!;
        private GUIStyle _shadowStyle = null!;
        private readonly GUIContent _label = new();
        private double _elapsed;
        private int _frames;
#if !PRE_V1_40_8
        private bool _gpuTimingEnabled;
        private readonly FrameTiming[] _gpuTiming = new FrameTiming[1];
#endif

        [Inject]
        private void Initialize(IFPFCSettings fpfc)
        {
            _labelStyle = new GUIStyle { fontSize = 14, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            _labelStyle.normal.textColor = Color.white;
            _shadowStyle = new GUIStyle(_labelStyle);
            _shadowStyle.normal.textColor = Color.black;
            _fpfc = fpfc;
#if !PRE_V1_40_8
            _gpuTimingEnabled = FrameTimingManager.IsFeatureEnabled();
#endif
#if PRE_V1_42_1
            _fpfc.Changed += HandleFpfcChanged;
#else
            _fpfc.PropertyChanged += HandleFpfcChanged;
#endif
            FpfcFrameTimingPatch.Changed += RefreshVisibility;
            RefreshVisibility();
        }

        private void OnDestroy()
        {
#if PRE_V1_42_1
            _fpfc.Changed -= HandleFpfcChanged;
#else
            _fpfc.PropertyChanged -= HandleFpfcChanged;
#endif
            FpfcFrameTimingPatch.Changed -= RefreshVisibility;
        }

#if PRE_V1_42_1
        private void HandleFpfcChanged(IFPFCSettings settings) => RefreshVisibility();
#else
        private void HandleFpfcChanged(object sender, PropertyChangedEventArgs args) => RefreshVisibility();
#endif

        private void RefreshVisibility()
        {
            bool visible = _fpfc.Enabled || FpfcFrameTimingPatch.Active;
            if (enabled == visible)
                return;

            _elapsed = 0.0;
            _frames = 0;
            _label.text = string.Empty;
            enabled = visible;
        }

        private void Update()
        {
            _elapsed += Time.unscaledDeltaTime;
            _frames++;
            if (_elapsed < RefreshSeconds)
                return;

            double gpuMilliseconds = 0.0;
#if !PRE_V1_40_8
            if (_gpuTimingEnabled)
            {
                // Read the previous timing request after the GPU query has had time to complete.
                if (FrameTimingManager.GetLatestTimings(1, _gpuTiming) == 1)
                    gpuMilliseconds = _gpuTiming[0].gpuFrameTime;
                FrameTimingManager.CaptureFrameTimings();
            }
#endif
            _label.text = FormatReadout(_frames, _elapsed, gpuMilliseconds);
            _elapsed = 0.0;
            _frames = 0;
        }

        internal static string FormatReadout(int frames, double elapsed, double gpuMilliseconds)
        {
            double fps = frames / elapsed;
            double frameMilliseconds = 1000.0 * elapsed / frames;
            return gpuMilliseconds > 0.0
                ? FormattableString.Invariant($"{fps:F0} FPS   {frameMilliseconds:F2} ms frame   {gpuMilliseconds:F2} ms GPU")
                : FormattableString.Invariant($"{fps:F0} FPS   {frameMilliseconds:F2} ms frame");
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint)
                return;

            float y = Screen.height - 30f;
            GUI.Label(new Rect(13f, y + 1f, 320f, 20f), _label, _shadowStyle);
            GUI.Label(new Rect(12f, y, 320f, 20f), _label, _labelStyle);
        }
    }
}
#endif
