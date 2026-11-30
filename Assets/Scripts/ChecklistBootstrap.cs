using UnityEngine;

namespace BPChecklist
{
    /// <summary>
    /// Makes the checklist show up in any scene: if no ChecklistApp exists once a scene has loaded, one is created.
    /// (So Assets/Scenes/Checklist.unity only needs a camera, and your own scenes work without any setup.)
    /// </summary>
    public static class ChecklistBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void EnsureApp()
        {
#if UNITY_2023_1_OR_NEWER
            bool exists = Object.FindFirstObjectByType<ChecklistApp>() != null;
#else
            bool exists = Object.FindObjectOfType<ChecklistApp>() != null;
#endif
            if (exists) return;
            new GameObject("Checklist").AddComponent<ChecklistApp>();
        }
    }
}
