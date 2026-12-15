using System;
using System.Reflection;
using System.Reflection.Emit;
using CustomJSONData.CustomBeatmap;
using HarmonyLib;
using Newtonsoft.Json;

#if !PRE_V1_37_1
using _IndexFilter = BeatmapSaveDataVersion3.IndexFilter;
#else
using _IndexFilter = BeatmapSaveDataVersion3.BeatmapSaveData.IndexFilter;
#endif

namespace ChromaGLS.Helpers
{
    internal static class CustomJsonDataCompat
    {
        private static readonly Version Version3 = new(3, 0, 0);
        private static readonly Assembly CjdAssembly = typeof(CustomData).Assembly;
        private static readonly Type SaveDataType = CjdAssembly.GetType("CustomJSONData.CustomBeatmap.Version3CustomBeatmapSaveData", false)
            ?? CjdAssembly.GetType("CustomJSONData.CustomBeatmap.CustomBeatmapSaveData", false)
            ?? throw new TypeLoadException("Could not resolve CustomJSONData V3 save-data type.");

        private static readonly Func<JsonReader, _IndexFilter?> DeserializeIndexFilterDelegate =
            (Func<JsonReader, _IndexFilter?>)Delegate.CreateDelegate(
                typeof(Func<JsonReader, _IndexFilter?>),
                GetRequiredSaveDataMethod("DeserializeIndexFilter"));

        private static readonly CustomLightColorEventFactory CreateCustomLightColorEventDelegate = CreateCustomLightColorEventFactory();

#if V1_29_1
        private delegate CustomLightColorBeatmapEventData CustomLightColorEventFactory(
            float time,
            int groupId,
            int elementId,
            BeatmapEventTransitionType transitionType,
            EnvironmentColorType colorType,
            float brightness,
            int strobeBeatFrequency,
            CustomData customData,
            Version version);
#elif PRE_V1_37_1
        private delegate CustomLightColorBeatmapEventData CustomLightColorEventFactory(
            float time,
            int groupId,
            int elementId,
            BeatmapEventTransitionType transitionType,
            EnvironmentColorType colorType,
            float brightness,
            int strobeBeatFrequency,
            float strobeBrightness,
            bool strobeFade,
            CustomData customData,
            Version version);
#else
        private delegate CustomLightColorBeatmapEventData CustomLightColorEventFactory(
            float time,
            int groupId,
            int elementId,
            bool usePreviousValue,
            EaseType easeType,
            EnvironmentColorType colorType,
            float brightness,
            int strobeBeatFrequency,
            float strobeBrightness,
            bool strobeFade,
            CustomData customData,
            Version version);
#endif

        internal static MethodInfo GetRequiredSaveDataMethod(string methodName)
        {
            return AccessTools.Method(SaveDataType, methodName)
                ?? throw new MissingMethodException(SaveDataType.FullName, methodName);
        }

        internal static _IndexFilter? DeserializeIndexFilter(JsonReader reader) =>
            DeserializeIndexFilterDelegate(reader);

#if PRE_V1_37_1
        internal static CustomLightColorBeatmapEventData CreateCustomLightColorEvent(
            LightColorBeatmapEventData source,
            CustomData customData)
        {
#if V1_29_1
            return CreateCustomLightColorEventDelegate(
                source.time,
                source.groupId,
                source.elementId,
                source.transitionType,
                source.colorType,
                source.brightness,
                source.strobeBeatFrequency,
                customData,
                Version3);
#else
            return CreateCustomLightColorEventDelegate(
                source.time,
                source.groupId,
                source.elementId,
                source.transitionType,
                source.colorType,
                source.brightness,
                source.strobeBeatFrequency,
                source.strobeBrightness,
                source.strobeFade,
                customData,
                Version3);
#endif
        }
#else
        internal static CustomLightColorBeatmapEventData CreateCustomLightColorEvent(
            LightColorBeatmapEventData source,
            EaseType easeType,
            CustomData customData)
        {
            return CreateCustomLightColorEventDelegate(
                source.time,
                source.groupId,
                source.elementId,
                source.usePreviousValue,
                easeType,
                source.colorType,
                source.brightness,
                source.strobeBeatFrequency,
                source.strobeBrightness,
                source.strobeFade,
                customData,
                Version3);
        }
#endif

        private static CustomLightColorEventFactory CreateCustomLightColorEventFactory()
        {
#if V1_29_1
            Type[] baseParameterTypes =
            [
                typeof(float), typeof(int), typeof(int), typeof(BeatmapEventTransitionType),
                typeof(EnvironmentColorType), typeof(float), typeof(int), typeof(CustomData),
            ];
#elif PRE_V1_37_1
            Type[] baseParameterTypes =
            [
                typeof(float), typeof(int), typeof(int), typeof(BeatmapEventTransitionType),
                typeof(EnvironmentColorType), typeof(float), typeof(int), typeof(float), typeof(bool), typeof(CustomData),
            ];
#else
            Type[] baseParameterTypes =
            [
                typeof(float), typeof(int), typeof(int), typeof(bool), typeof(EaseType),
                typeof(EnvironmentColorType), typeof(float), typeof(int), typeof(float), typeof(bool), typeof(CustomData),
            ];
#endif
            Type[] versionedParameterTypes = new Type[baseParameterTypes.Length + 1];
            Array.Copy(baseParameterTypes, versionedParameterTypes, baseParameterTypes.Length);
            versionedParameterTypes[baseParameterTypes.Length] = typeof(Version);
            ConstructorInfo? constructor = typeof(CustomLightColorBeatmapEventData).GetConstructor(versionedParameterTypes)
                ?? typeof(CustomLightColorBeatmapEventData).GetConstructor(baseParameterTypes);
            if (constructor == null)
                throw new MissingMethodException(typeof(CustomLightColorBeatmapEventData).FullName, ".ctor");

            DynamicMethod method = new(
                "CreateCustomLightColorBeatmapEventData",
                typeof(CustomLightColorBeatmapEventData),
                versionedParameterTypes,
                typeof(CustomJsonDataCompat).Module,
                true);
            ILGenerator il = method.GetILGenerator();
            for (int index = 0; index < constructor.GetParameters().Length; index++)
            {
                switch (index)
                {
                    case 0:
                        il.Emit(OpCodes.Ldarg_0);
                        break;
                    case 1:
                        il.Emit(OpCodes.Ldarg_1);
                        break;
                    case 2:
                        il.Emit(OpCodes.Ldarg_2);
                        break;
                    case 3:
                        il.Emit(OpCodes.Ldarg_3);
                        break;
                    default:
                        il.Emit(OpCodes.Ldarg_S, (byte)index);
                        break;
                }
            }

            il.Emit(OpCodes.Newobj, constructor);
            il.Emit(OpCodes.Ret);
            return (CustomLightColorEventFactory)method.CreateDelegate(typeof(CustomLightColorEventFactory));
        }
    }
}
