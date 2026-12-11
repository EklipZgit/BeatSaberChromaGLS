#if FERROFLUID_TWEAKS
using System;
using System.Collections.Generic;
using HarmonyLib;

namespace ChromaGLS.HarmonyPatches
{
    internal static class FpfcFrameTimingPatch
    {
        private static readonly HashSet<FirstPersonFlyingController> ActiveControllers = new();

        internal static event Action? Changed;

        internal static bool Active => ActiveControllers.Count > 0;

        [HarmonyPatch(typeof(FirstPersonFlyingController), "OnEnable")]
        internal static class EnablePatch
        {
            private static void Postfix(FirstPersonFlyingController __instance)
            {
                if (ActiveControllers.Add(__instance))
                    Changed?.Invoke();
            }
        }

        [HarmonyPatch(typeof(FirstPersonFlyingController), "OnDisable")]
        internal static class DisablePatch
        {
            private static void Postfix(FirstPersonFlyingController __instance)
            {
                if (ActiveControllers.Remove(__instance))
                    Changed?.Invoke();
            }
        }
    }
}
#endif
