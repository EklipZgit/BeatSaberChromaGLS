using System;
using System.Collections.Generic;
using HarmonyLib;
using Tweening;

namespace ChromaGLS.HarmonyPatches
{
    [HarmonyPatch]
    internal static class GlsTweenSameFrameSyncPatch
    {
        private static readonly List<Tween> PendingTweens = new();
        private static readonly HashSet<Tween> PendingTweenSet = new();
        private static readonly List<Tween> FlushingTweens = new();
        private static int _manualUpdateDepth;

        [HarmonyPrefix]
        [HarmonyPatch(typeof(BeatmapCallbacksController), nameof(BeatmapCallbacksController.ManualUpdate))]
        private static void ManualUpdatePrefix()
        {
            _manualUpdateDepth++;
        }

        [HarmonyFinalizer]
        [HarmonyPatch(typeof(BeatmapCallbacksController), nameof(BeatmapCallbacksController.ManualUpdate))]
        private static Exception? ManualUpdateFinalizer(float songTime, Exception? __exception)
        {
            if (_manualUpdateDepth > 0)
                _manualUpdateDepth--;

            if (_manualUpdateDepth != 0)
                return __exception;

            if (__exception != null || PendingTweens.Count == 0)
            {
                PendingTweens.Clear();
                PendingTweenSet.Clear();
                return __exception;
            }

            FlushingTweens.AddRange(PendingTweens);
            PendingTweens.Clear();
            PendingTweenSet.Clear();

            try
            {
                for (int i = 0; i < FlushingTweens.Count; i++)
                {
                    Tween tween = FlushingTweens[i];
                    if (tween.isKilled)
                        continue;

                    tween.Update(songTime);
                    if (!tween.isKilled && tween.isComplete)
                        tween.Sample(1f);
                }
            }
            finally
            {
                FlushingTweens.Clear();
            }

            return null;
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(TweeningManager), nameof(TweeningManager.ResumeTween))]
        private static void RecordResumedTween(TweeningManager __instance, Tween tween)
        {
            RecordSongTimeTween(__instance, tween);
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(TweeningManager), nameof(TweeningManager.RestartTween))]
        private static void RecordRestartedTween(TweeningManager __instance, Tween tween)
        {
            RecordSongTimeTween(__instance, tween);
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(TweeningManager), nameof(TweeningManager.AddTween))]
        private static void RecordAddedTween(TweeningManager __instance, Tween tween)
        {
            RecordSongTimeTween(__instance, tween);
        }

        private static void RecordSongTimeTween(TweeningManager manager, Tween? tween)
        {
            if (_manualUpdateDepth == 0 || tween == null || manager is not SongTimeTweeningManager)
                return;

            if (PendingTweenSet.Add(tween))
                PendingTweens.Add(tween);
        }
    }
}
