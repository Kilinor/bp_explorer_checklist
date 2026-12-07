using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace BPChecklist.Tests
{
    // ChecklistApp is in Assembly-CSharp, which this assembly can't reference, so it is driven by reflection.
    // Awake never runs in edit mode: no files, no readers, no web requests.
    public class StatusLineTests
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

        Type appType;
        GameObject host;
        Component app;
        Text status;

        [SetUp]
        public void SetUp()
        {
            appType = Type.GetType("BPChecklist.ChecklistApp, Assembly-CSharp", true);
            host = new GameObject("StatusLineTests", typeof(RectTransform));
            app = host.AddComponent(appType);
            status = new GameObject("Status", typeof(RectTransform)).AddComponent<Text>();
            status.transform.SetParent(host.transform);
            Set("statusText", status);
        }

        [TearDown]
        public void TearDown() { UnityEngine.Object.DestroyImmediate(host); }

        [TestCase(false)]
        [TestCase(true)]
        public void A_Finished_Run_Is_Not_Shown_As_Paused(bool wasPaused)
        {
            Set("progress", new ProgressData { elapsed = 90f, finished = true, wasPaused = wasPaused });

            Update();

            Assert.AreEqual("Finished", status.text);
        }

        [Test]
        public void A_Stopped_Unfinished_Run_Is_Shown_As_Paused()
        {
            Set("progress", new ProgressData { elapsed = 90f });

            Update();

            Assert.AreEqual("Paused", status.text);
        }

        void Update() { appType.GetMethod("UpdateStatusLine", Hidden).Invoke(app, null); }

        void Set(string field, object value) { appType.GetField(field, Hidden).SetValue(app, value); }
    }
}
