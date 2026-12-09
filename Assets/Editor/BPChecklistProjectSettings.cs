#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace BPChecklist.EditorTools
{
    /// <summary>
    /// Sets the Player settings the checklist wants: windowed, resizable, small default size, runs in background,
    /// and the app icon (Assets/Icons/AppIcon.png; source in tools/icon/AppIcon.svg).
    /// Applied once automatically; run again from the menu: BP Checklist > Apply window settings.
    /// </summary>
    [InitializeOnLoad]
    public static class BPChecklistProjectSettings
    {
        const string AppliedKey = "BPChecklist.windowSettingsApplied.v2";   // v2: re-apply once for the smaller window
        const string IconAppliedKey = "BPChecklist.iconApplied.v1";
        const string IconPath = "Assets/Icons/AppIcon.png";

        static BPChecklistProjectSettings()
        {
            EditorApplication.delayCall += () =>
            {
                if (!EditorPrefs.GetBool(AppliedKey, false))
                {
                    Apply();
                    EditorPrefs.SetBool(AppliedKey, true);
                }
                // separately, so projects that already had the window settings still get the icon once;
                // only marked done when the texture was there to set (it may still be importing on first open)
                if (!EditorPrefs.GetBool(IconAppliedKey, false) && ApplyIcon())
                    EditorPrefs.SetBool(IconAppliedKey, true);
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
            ApplyIcon();
            Debug.Log("[BPChecklist] Player settings: windowed, 340x580, resizable, run in background; checklist scene in build.");
        }

        /// <summary>Use Assets/Icons/AppIcon.png as the default icon (executable, window and taskbar on every platform).</summary>
        [MenuItem("BP Checklist/Apply app icon")]
        public static bool ApplyIcon()
        {
            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(IconPath);
            if (icon == null)
            {
                Debug.LogWarning("[BPChecklist] App icon not found at " + IconPath + "; use BP Checklist > Apply app icon once it has imported.");
                return false;
            }
            PlayerSettings.SetIcons(UnityEditor.Build.NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
            AssetDatabase.SaveAssets();
            Debug.Log("[BPChecklist] App icon set from " + IconPath + ".");
            return true;
        }
    }
}
#endif
