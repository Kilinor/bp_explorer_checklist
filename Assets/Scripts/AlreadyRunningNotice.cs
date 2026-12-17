using UnityEngine;

namespace BPChecklist
{
    /// <summary>
    /// What a second instance shows (#149): one line, then it quits. Plain IMGUI, so it needs no canvas, font or data
    /// file of the app it is giving way to.
    /// </summary>
    public class AlreadyRunningNotice : MonoBehaviour
    {
        const float ShownSeconds = 3f;
        float quitAt;

        void Start() { quitAt = Time.realtimeSinceStartup + ShownSeconds; }

        void Update()
        {
            if (Time.realtimeSinceStartup < quitAt) return;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        void OnGUI()
        {
            var style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, wordWrap = true, fontSize = 16 };
            GUI.Label(new Rect(0, 0, Screen.width, Screen.height), "Blue Prince checklist is already running.\nClosing this copy.", style);
        }
    }
}
