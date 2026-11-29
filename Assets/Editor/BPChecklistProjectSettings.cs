#if UNITY_EDITOR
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
        const string AppliedKey = "BPChecklist.windowSettingsApplied";

        static BPChecklistProjectSettings()
        {
            EditorApplication.delayCall += () =>
            {
                if (EditorPrefs.GetBool(AppliedKey, false)) return;
                Apply();
                EditorPrefs.SetBool(AppliedKey, true);
            };
        }

        [MenuItem("BP Checklist/Apply window settings")]
        public static void Apply()
        {
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 380;
            PlayerSettings.defaultScreenHeight = 640;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = true;
            Debug.Log("[BPChecklist] Player settings: windowed, 380x640, resizable, run in background.");
        }
    }
}
#endif
