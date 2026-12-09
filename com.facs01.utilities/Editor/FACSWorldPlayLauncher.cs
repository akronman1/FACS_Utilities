#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FACS01.Utilities
{
    // Local world launch extension for FACS Utilities 25.5.27.
    // Distributed under the package's original Open Software License 3.0.
    [InitializeOnLoad]
    internal static class FACSWorldPlayLauncher
    {
        private const string Prefix = "[FACS World Play] ";
        private const string PathKey = "FACS.WorldPlay.PendingBundle";
        private const string SceneKey = "FACS.WorldPlay.PendingScene";
        // Editor-only handshake with CyanEmu. Remains valid after pending request is consumed.
        private const string TargetKey = "FACS.WorldPlay.TargetScene";
        private const string ReadyKey = "FACS.WorldPlay.Ready";
        private static bool queued;
        private static AssetBundle bundle;
        private static AsyncOperation sceneOperation;
        private static string requestedScene;

        internal static bool IsQueued => queued ||
            !string.IsNullOrEmpty(SessionState.GetString(PathKey, ""));

        static FACSWorldPlayLauncher()
        {
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            AssemblyReloadEvents.beforeAssemblyReload += BeforeAssemblyReload;
            // Covers reinitialization of the editor assembly during the transition.
            if (EditorApplication.isPlaying && IsQueued)
                EditorApplication.delayCall += StartPending;
        }

        internal static void Queue(string source, string scenePath)
        {
            if (IsQueued || EditorApplication.isPlayingOrWillChangePlaymode ||
                FACSLoadBundle.HasPendingProcesses)
                return;

            if (string.IsNullOrWhiteSpace(source) || !File.Exists(source) ||
                string.IsNullOrWhiteSpace(scenePath))
            {
                Debug.LogError(Prefix + "A local scene bundle and valid scene path are required.");
                return;
            }

            string fullPath = Path.GetFullPath(source);
            queued = true;
            // Do not change Play Mode from inside an IMGUI layout event.
            EditorApplication.delayCall += () => RequestPlay(fullPath, scenePath);
        }

        private static void RequestPlay(string source, string scenePath)
        {
            try
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode ||
                    EditorApplication.isCompiling || FACSLoadBundle.HasPendingProcesses)
                    return;

                // A normal scene reload is required so Stop returns the editor's
                // original scene setup. CyanEmu also uses a static constructor for SDK hooks.
                if (EditorSettings.enterPlayModeOptionsEnabled &&
                    (EditorSettings.enterPlayModeOptions & (EnterPlayModeOptions.DisableSceneReload |
                        EnterPlayModeOptions.DisableDomainReload)) != 0)
                {
                    EditorUtility.DisplayDialog("FACS World Play",
                        "Enable Reload Scene and Reload Domain in Project Settings > Editor > Enter Play Mode Options, then try again.", "OK");
                    return;
                }

                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                    return;

                if (!File.Exists(source))
                    throw new FileNotFoundException("Bundle is no longer available", source);

                FACSLoadBundleData.SaveData();
                // The old FACS preloaded handle is released by its normal
                // ExitingEditMode handler. Preserve only paths across domain reload.
                SessionState.SetString(PathKey, source);
                SessionState.SetString(SceneKey, scenePath);
                SessionState.SetString(TargetKey, scenePath);
                SessionState.SetBool(ReadyKey, false);
                Debug.Log(Prefix + "Queued " + source + " :: " + scenePath);
                EditorApplication.EnterPlaymode();
            }
            catch (Exception ex)
            {
                ClearPending();
                ClearHandshake();
                Debug.LogError(Prefix + ex);
            }
            finally { queued = false; }
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
                EditorApplication.delayCall += StartPending;
            else if (state == PlayModeStateChange.ExitingPlayMode)
            {
                ClearPending();
                ClearHandshake();
                EditorApplication.delayCall -= StartPending;
                EditorApplication.update -= PollScene;
                // Don't unload a bundle while Unity is still reading its scene.
                if (sceneOperation == null || sceneOperation.isDone)
                    ReleaseBundle();
            }
            else if (state == PlayModeStateChange.EnteredEditMode)
            {
                ClearPending();
                ClearHandshake();
                EditorApplication.delayCall -= StartPending;
                EditorApplication.update -= PollScene;
                sceneOperation = null;
                requestedScene = null;
                ReleaseBundle();
                queued = false;
            }
        }

        private static void StartPending()
        {
            if (!EditorApplication.isPlaying || EditorApplication.isCompiling)
                return;
            string source = SessionState.GetString(PathKey, "");
            string scenePath = SessionState.GetString(SceneKey, "");
            if (string.IsNullOrEmpty(source)) return;
            // Consume once even if both initialization and mode callbacks fire.
            ClearPending();
            try
            {
                Debug.Log(Prefix + "Opening local bundle in Play Mode: " + source);
                bundle = AssetBundle.LoadFromFile(source);
                if (!bundle)
                    throw new InvalidOperationException("AssetBundle.LoadFromFile returned null. Check the original FACS bundle was unloaded and the build platform matches.");
                if (!bundle.isStreamedSceneAssetBundle ||
                    Array.IndexOf(bundle.GetAllScenePaths(), scenePath) < 0)
                    throw new InvalidOperationException("The selected scene is not in this bundle: " + scenePath);

                requestedScene = scenePath;
                sceneOperation = SceneManager.LoadSceneAsync(scenePath, LoadSceneMode.Single);
                if (sceneOperation == null)
                    throw new InvalidOperationException("LoadSceneAsync returned null: " + scenePath);
                sceneOperation.allowSceneActivation = true;
                EditorApplication.update -= PollScene;
                EditorApplication.update += PollScene;
            }
            catch (Exception ex) { Fail(ex); }
        }

        private static void PollScene()
        {
            if (sceneOperation == null || !sceneOperation.isDone) return;
            EditorApplication.update -= PollScene;
            sceneOperation = null;
            try
            {
                Scene scene = SceneManager.GetSceneByPath(requestedScene);
                if (!scene.IsValid() || !scene.isLoaded)
                    throw new InvalidOperationException("World scene did not become loaded: " + requestedScene);
                Scene active = SceneManager.GetActiveScene();
                if (active.handle != scene.handle)
                {
                    bool changed = SceneManager.SetActiveScene(scene);
                    active = SceneManager.GetActiveScene();
                    if (!changed && active.handle != scene.handle)
                        Debug.LogWarning(Prefix + "SetActiveScene returned false; keeping the loaded world. " +
                            "world=" + scene.path + " (" + scene.handle + ") active=" +
                            active.path + " (" + active.handle + ")");
                }
#if VRC_SDK_VRCSDK2 || VRC_SDK_VRCSDK3
                // Match original FACS scene behavior; no upload/Blueprint linkage.
                foreach (GameObject root in scene.GetRootGameObjects())
                    foreach (var pipeline in root.GetComponentsInChildren<VRC.Core.PipelineManager>(true))
                        UnityEngine.Object.DestroyImmediate(pipeline, true);
#endif
                // Signal the exact loaded world, not the bootstrap scene, to the simulator.
                SessionState.SetString(TargetKey, scene.path);
                SessionState.SetBool(ReadyKey, true);
                Debug.Log(Prefix + "READY: " + scene.path +
                    "; active=" + SceneManager.GetActiveScene().path +
                    "; loadedScenes=" + SceneManager.sceneCount +
                    "; rootObjects=" + scene.rootCount);
                // Keep the bundle alive until Stop. No file is modified.
            }
            catch (Exception ex) { Fail(ex); }
        }

        private static void Fail(Exception ex)
        {
            Debug.LogError(Prefix + ex);
            ClearPending();
            ClearHandshake();
            EditorApplication.update -= PollScene;
            if (sceneOperation == null || sceneOperation.isDone) ReleaseBundle();
            sceneOperation = null;
            if (EditorApplication.isPlaying) EditorApplication.ExitPlaymode();
        }

        private static void ClearPending()
        {
            SessionState.EraseString(PathKey);
            SessionState.EraseString(SceneKey);
        }

        private static void ClearHandshake()
        {
            SessionState.EraseString(TargetKey);
            SessionState.EraseBool(ReadyKey);
        }

        private static void BeforeAssemblyReload()
        {
            EditorApplication.update -= PollScene;
            // Never destroy scene assets on a hot reload. The editor owns their lifetime.
            if (sceneOperation == null || sceneOperation.isDone) ReleaseBundle();
        }

        private static void ReleaseBundle()
        {
            // The scene is destroyed by Unity on Stop. Unload(false) keeps any
            // still-referenced resources alive until that normal teardown.
            if (bundle) bundle.Unload(false);
            bundle = null;
        }
    }
}
#endif
