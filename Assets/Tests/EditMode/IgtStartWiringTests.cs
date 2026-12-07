using System;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace BPChecklist.Tests
{
    // ChecklistApp is in Assembly-CSharp, which this assembly can't reference, so it is driven by reflection.
    // Awake never runs in edit mode, and badChecklist stops Save: no files, no readers, no web requests.
    public class IgtStartWiringTests
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

        Type appType;
        GameObject host;
        Component app;

        [SetUp]
        public void SetUp()
        {
            appType = Type.GetType("BPChecklist.ChecklistApp, Assembly-CSharp", true);
            host = new GameObject("IgtStartWiringTests", typeof(RectTransform));
            app = host.AddComponent(appType);
            Set("font", Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
            Set("progress", new ProgressData());
            Set("badChecklist", true);
            Set("pbFile", new PbFile(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")), json => null, best => ""));

            Type srcType = Type.GetType("BPChecklist.SpeedrunComClient, Assembly-CSharp", true);
            Component src = host.AddComponent(srcType);
            srcType.GetProperty("Settings").SetValue(src, new SrcSettings(), null);
            srcType.GetProperty("Result").SetValue(src, new SrcResult(), null);
            Set("src", src);

            Type watcherType = Type.GetType("BPChecklist.RegionWatcher, Assembly-CSharp", true);
            Set("startWatcher", host.AddComponent(watcherType));
            Set("stopWatcher", host.AddComponent(watcherType));
            Set("igt", host.AddComponent(Type.GetType("BPChecklist.IgtReader, Assembly-CSharp", true)));

            Call("BuildHeader", host.transform);
        }

        [TearDown]
        public void TearDown() { UnityEngine.Object.DestroyImmediate(host); }

        [Test]
        public void IGT_Joins_A_Run_The_Step_Counter_Watcher_Started()
        {
            Call("OnStartIconAppeared");
            Call("OnIgtStarted");

            Assert.IsTrue(IgtDriven);
        }

        [Test]
        public void IGT_Joins_When_The_Reader_Sees_The_Start_Late()
        {
            Call("OnStartIconAppeared");
            Clocks(run: 60, igt: 61);
            Call("OnIgtStarted");

            Assert.IsTrue(IgtDriven);
        }

        [Test]
        public void IGT_Does_Not_Join_On_A_Later_Day()
        {
            Call("OnStartIconAppeared");
            Clocks(run: 900, igt: 0.52);
            Call("OnIgtStarted");

            Assert.IsFalse(IgtDriven);
        }

        [Test]
        public void IGT_Does_Not_Join_On_A_Later_Day_Seen_Again()
        {
            Call("OnStartIconAppeared");
            Clocks(run: 900, igt: 0.52);
            Call("OnIgtStarted");
            Clocks(run: 0, igt: 0);
            Call("OnIgtStarted");

            Assert.IsFalse(IgtDriven);
        }

        [Test]
        public void IGT_Does_Not_Join_A_Run_Started_By_Hand()
        {
            Call("OnStartPauseClicked");
            Call("OnIgtStarted");

            Assert.IsFalse(IgtDriven);
        }

        [Test]
        public void A_Late_Watcher_Sighting_Does_Not_Let_IGT_Join_A_Run_Started_By_Hand()
        {
            Call("OnStartPauseClicked");
            Call("OnStartIconAppeared");
            Call("OnIgtStarted");

            Assert.IsFalse(IgtDriven);
        }

        bool IgtDriven { get { return (bool)appType.GetField("igtDriven", Hidden).GetValue(app); } }

        // seconds on the run clock and on the game's timer, as OnIgtStarted will read them
        void Clocks(double run, double igt)
        {
            ((ProgressData)appType.GetField("progress", Hidden).GetValue(app)).rta = run;
            object reader = appType.GetField("igt", Hidden).GetValue(app);
            reader.GetType().GetField("current", Hidden).SetValue(reader, igt);
        }

        void Call(string method, params object[] args) { appType.GetMethod(method, Hidden).Invoke(app, args); }

        void Set(string field, object value) { appType.GetField(field, Hidden).SetValue(app, value); }
    }
}
