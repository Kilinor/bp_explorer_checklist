#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace BPChecklist.EditorTools
{
    /// <summary>
    /// Sets the Player settings the checklist wants: windowed, resizable, small default size, runs in background.
    /// Applied once automatically; run again from the menu: BP Checklist > Apply window settings.
    /// </summary>
    [InitializeOnLoad]
    public static class BPChecklistProjectSettings
    {
        const string AppliedKey = "BPChecklist.windowSettingsApplied.v2";   // v2: re-apply once for the smaller window

        static BPChecklistProjectSettings()
        {
            EditorApplication.delayCall += () =>
            {
                if (EditorPrefs.GetBool(AppliedKey, false)) return;
                Apply();
                EditorPrefs.SetBool(AppliedKey, true);
            };
        }

        [MenuItem("BP Checklist/Play checklist")]
        public static void Play()
        {
            if (System.IO.File.Exists("Assets/Scenes/Checklist.unity"))
                UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/Checklist.unity");
            EditorApplication.isPlaying = true;
        }

        [MenuItem("BP Checklist/Apply window settings")]
        public static void Apply()
        {
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 340;
            PlayerSettings.defaultScreenHeight = 580;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = true;

            // make sure the checklist scene is part of the build
            const string scenePath = "Assets/Scenes/Checklist.unity";
            if (File.Exists(scenePath))
            {
                var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
                if (!scenes.Exists(sc => sc.path == scenePath))
                {
                    scenes.Add(new EditorBuildSettingsScene(scenePath, true));
                    EditorBuildSettings.scenes = scenes.ToArray();
                }
            }
            Debug.Log("[BPChecklist] Player settings: windowed, 340x580, resizable, run in background; checklist scene in build.");
        }
    }
}
#endif
