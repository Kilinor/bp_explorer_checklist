using System;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace BPChecklist.Tests
{
    // RefreshSettingsLive runs every frame while the settings panel is open; its info texts must not be rebuilt each time.
    // ChecklistApp is driven by reflection (see IgtStartWiringTests); only the IGT line is wired, which is enough to see the throttle.
    public class SettingsInfoRefreshTests
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

        Type appType, igtType;
        GameObject host;
        Component app, igt;
        Text igtInfo;

        [SetUp]
        public void SetUp()
        {
            appType = Type.GetType("BPChecklist.ChecklistApp, Assembly-CSharp", true);
            igtType = Type.GetType("BPChecklist.IgtReader, Assembly-CSharp", true);
            host = new GameObject("SettingsInfoRefreshTests", typeof(RectTransform));
            app = host.AddComponent(appType);
            igt = host.AddComponent(igtType);
            igtInfo = new GameObject("IgtInfo", typeof(RectTransform)).AddComponent<Text>();
            igtInfo.transform.SetParent(host.transform);
            Set("igt", igt);
            Set("igtInfo", igtInfo);
            Set("settingsGo", host);
            SetStatus("IGT: first");
        }

        [TearDown]
        public void TearDown() { UnityEngine.Object.DestroyImmediate(host); }

        [Test]
        public void First_Refresh_Shows_The_Status()
        {
            Refresh();
            Assert.AreEqual("IGT: first", igtInfo.text);
        }

        [Test]
        public void Refreshing_Every_Frame_Does_Not_Rebuild_The_Text_Each_Time()
        {
            Refresh();
            SetStatus("IGT: second");
            Refresh();   // same instant, a few microseconds later
            Assert.AreEqual("IGT: first", igtInfo.text);
        }

        [Test]
        public void Text_Catches_Up_Once_The_Throttle_Is_Due()
        {
            Refresh();
            SetStatus("IGT: second");
            Refresh();
            appType.GetField("infoThrottle", Hidden).FieldType.GetMethod("Reset").Invoke(appType.GetField("infoThrottle", Hidden).GetValue(app), null);
            Refresh();
            Assert.AreEqual("IGT: second", igtInfo.text);
        }

        void Refresh() { appType.GetMethod("RefreshSettingsLive", Hidden).Invoke(app, null); }
        void Set(string name, object value) { appType.GetField(name, Hidden).SetValue(app, value); }
        void SetStatus(string s) { igtType.GetField("status", Hidden).SetValue(igt, s); }
    }
}
