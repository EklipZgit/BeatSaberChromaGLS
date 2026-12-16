using System;
using System.Reflection;
using ChromaGLS.Helpers;
using HarmonyLib;
using Newtonsoft.Json;

namespace ChromaGLS.HarmonyPatches
{
    internal static class GlsNodeEasingDeserializePatch
    {
        private static NodeEasingReader WrapReader(ref JsonReader reader, bool fxCollection)
        {
            NodeEasingReader wrapper = new(reader, fxCollection);
            reader = wrapper;
            return wrapper;
        }

        // Only the wrapper's buffered replay is disposable; the underlying reader belongs to the map
        // parser and must stay open at the matching end token.
        private static void DisposeState(NodeEasingReader state) => ((IDisposable)state).Dispose();

        [HarmonyPatch]
        internal static class RotationPatch
        {
            [HarmonyTargetMethod]
            private static MethodBase TargetMethod() =>
                CustomJsonDataCompat.GetRequiredSaveDataMethod("DeserializeLightRotationEventBoxGroupArray");

            private static void Prefix(ref JsonReader reader, out NodeEasingReader __state) =>
                __state = WrapReader(ref reader, false);

            private static void Finalizer(NodeEasingReader __state) => DisposeState(__state);
        }

        [HarmonyPatch]
        internal static class TranslationPatch
        {
            [HarmonyTargetMethod]
            private static MethodBase TargetMethod() =>
                CustomJsonDataCompat.GetRequiredSaveDataMethod("DeserializeLightTranslationEventBoxGroupArray");

            private static void Prefix(ref JsonReader reader, out NodeEasingReader __state) =>
                __state = WrapReader(ref reader, false);

            private static void Finalizer(NodeEasingReader __state) => DisposeState(__state);
        }

#if !V1_29_1
        [HarmonyPatch]
        internal static class FloatFxPatch
        {
            [HarmonyTargetMethod]
            private static MethodBase TargetMethod() =>
                CustomJsonDataCompat.GetRequiredSaveDataMethod("DeserializeFxEventCollection");

            private static void Prefix(ref JsonReader reader, out NodeEasingReader __state) =>
                __state = WrapReader(ref reader, true);

            private static void Finalizer(NodeEasingReader __state) => DisposeState(__state);
        }
#endif
    }
}
