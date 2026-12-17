using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace ChromaGLS.FerrofluidBundle
{
    // Editor validation entry points request PlayMode: edit-mode teardown diagnostics pollute the
    // run, while the play loop tears objects down naturally. The pending validation survives the
    // domain reload through SessionState so EnteredPlayMode can dispatch the actual checks.
    internal static class FerrofluidValidationRunner
    {
        private const string PendingTypeKey = "ChromaGLS.FerrofluidBundle.PendingValidationType";

        [InitializeOnLoadMethod]
        private static void HookPlayModeState()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        }

        // PlayMode and async runners must never be launched with -quit: Unity exits before the
        // play loop finishes, silently skipping every check. Failing fast with exit code 2 keeps
        // a mistyped invocation from idling forever or reporting a silent success.
        internal static void RejectQuitFlag(string entryName)
        {
            foreach (string argument in Environment.GetCommandLineArgs())
            {
                if (!string.Equals(argument, "-quit", StringComparison.OrdinalIgnoreCase))
                    continue;

                Debug.LogError(
                    $"{entryName} must not be launched with -quit: Unity exits before PlayMode finishes and no validation runs. " +
                    "Use 'pwsh ./RunUnityValidation.ps1 -Validation <Name>' or omit -quit; every validation exits batchmode itself through FerrofluidValidationRunner.");
                EditorApplication.Exit(2);
                return;
            }
        }

        internal static void Run(Type validationType)
        {
            try
            {
                RejectQuitFlag(validationType.Name);
                SessionState.SetString(PendingTypeKey, validationType.FullName!);
                if (EditorApplication.isPlaying)
                    Execute(validationType);
                else if (!EditorApplication.isPlayingOrWillChangePlaymode)
                    EditorApplication.EnterPlaymode();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                Finish(1);
            }
        }

        // Synchronous edit-mode entry points complete inside the executeMethod call itself, so a
        // direct exit is always safe whether or not the caller passed -quit.
        internal static void RunImmediate(Action validation, string? name = null)
        {
            try
            {
                validation();
                if (Application.isBatchMode)
                    EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                if (Application.isBatchMode)
                    EditorApplication.Exit(1);
                else
                    throw;
            }
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            try
            {
                if (state != PlayModeStateChange.EnteredPlayMode)
                    return;

                string pending = SessionState.GetString(PendingTypeKey, string.Empty);
                if (string.IsNullOrEmpty(pending))
                    return;

                Type validationType = FindValidationType(pending);
                if (validationType != null)
                    Execute(validationType);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                Finish(1);
            }
        }

        private static Type FindValidationType(string name)
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type candidate = assembly.GetType(name);
                if (candidate != null)
                    return candidate;
            }

            return null;
        }

        private static void Execute(Type validationType)
        {
            try
            {
                MethodInfo method = validationType.GetMethod(
                    "RunRuntime",
                    BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if (method == null)
                    throw new Exception($"{validationType.Name} has no parameterless static RunRuntime method.");

                object result = method.Invoke(null, null);
                if (result is IEnumerator frames)
                {
                    GameObject host = new("Ferrofluid frame validation");
                    host.AddComponent<FerrofluidValidationFrameRunner>().Begin(frames, Finish);
                    return;
                }
            }
            catch (Exception exception)
            {
                Debug.LogException(exception is TargetInvocationException { InnerException: not null } wrapped
                    ? wrapped.InnerException!
                    : exception);
                Finish(1);
                return;
            }

            Finish(0);
        }

        private static void Finish(int code)
        {
            SessionState.EraseString(PendingTypeKey);
            EditorApplication.Exit(code);
        }
    }
}
