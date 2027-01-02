using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace BPChecklist.Tests
{
    // #182: ticking "Stop timer" by hand (row or Next button) takes two taps and always stops the clock.
    // ChecklistApp is in Assembly-CSharp, so it is driven by reflection. badChecklist stops Save; pb.json is a temp file.
    [TestFixture(RunCategory.ExplorerPercent)]
    [TestFixture(RunCategory.JrExplorer)]
    public class StopTimerTests
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        const string Stop = RunCategory.StopItemId;

        readonly string category;
        Type appType;
        GameObject host;
        Component app;
        PbFile pbFile;
        string pbPath;

        public StopTimerTests(string category) { this.category = category; }

        [SetUp]
        public void SetUp()
        {
            appType = Type.GetType("BPChecklist.ChecklistApp, Assembly-CSharp", true);
            pbPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json");
            host = new GameObject("StopTimerTests", typeof(RectTransform));
            app = host.AddComponent(appType);

            var section = new ChecklistSection { title = "Finish" };
            var definition = new ChecklistDefinition();
            definition.sections.Add(section);
            foreach (var id in new[] { "step", Stop })
            {
                section.items.Add(new ChecklistItem { id = id, text = id });
                ((List<string>)Get("order")).Add(id);
                ((Dictionary<string, ItemState>)Get("states"))[id] = new ItemState { id = id };
            }

            Set("font", Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
            Set("def", definition);
            Set("progress", new ProgressData { collapsed = new List<string>() });
            Set("badChecklist", true);
            pbFile = new PbFile(pbPath, json => JsonUtility.FromJson<PersonalBest>(json), best => JsonUtility.ToJson(best));
            pbFile.Load();
            Set("pbFile", pbFile);

            Type srcType = Type.GetType("BPChecklist.SpeedrunComClient, Assembly-CSharp", true);
            Component src = host.AddComponent(srcType);
            srcType.GetProperty("Settings").SetValue(src, new SrcSettings { runCategory = category }, null);
            srcType.GetProperty("Result").SetValue(src, new SrcResult(), null);
            Set("src", src);
            Set("stopWatcher", host.AddComponent(Type.GetType("BPChecklist.RegionWatcher, Assembly-CSharp", true)));
            Set("igt", host.AddComponent(Type.GetType("BPChecklist.IgtReader, Assembly-CSharp", true)));

            Call("BuildUI");
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(host);
            foreach (var path in Directory.GetFiles(Path.GetTempPath(), Path.GetFileName(pbPath) + "*")) File.Delete(path);
        }

        [Test]
        public void One_Tap_Only_Asks()
        {
            StartRun();

            TapRow(Stop);

            AssertAsking();
        }

        [Test]
        public void Two_Taps_Stop_The_Clock_Tick_The_Row_And_Record_The_Finish()
        {
            StartRun();

            TapRow(Stop);
            TapRow(Stop);

            AssertFinished();
        }

        [Test]
        public void An_Expired_Question_Is_Asked_Again()
        {
            StartRun();
            TapRow(Stop);

            Set("stopArmedUntil", -1f); // 3 seconds later
            Call("Update");
            Assert.AreEqual("", Label("pauseHintText"));

            TapRow(Stop);
            AssertAsking();
        }

        [Test]
        public void The_Next_Button_Asks_Too()
        {
            StartRun();
            Call("OnNextClicked"); // the step before

            Call("OnNextClicked");
            AssertAsking();

            Call("OnNextClicked");
            AssertFinished();
        }

        [Test]
        public void A_Paused_Run_Finished_By_Hand_Is_Unofficial()
        {
            StartRun();
            Call("OnStartPauseClicked");
            Call("OnStartPauseClicked"); // confirms the early pause

            TapRow(Stop);
            TapRow(Stop);

            Assert.IsTrue(Progress.finished);
            Assert.IsNull(pbFile.Best);
        }

        [Test]
        public void Reset_Drops_The_Question()
        {
            StartRun();
            TapRow(Stop);

            Call("OnResetClicked");
            Call("OnResetClicked");

            Assert.AreEqual("", Label("pauseHintText"));
            StartRun();
            TapRow(Stop);
            AssertAsking();
        }

        [Test]
        public void With_No_Run_One_Tap_Just_Ticks()
        {
            TapRow(Stop);

            Assert.IsTrue(Row(Stop).isOn);
            Assert.IsFalse(Progress.finished);
        }

        [Test]
        public void The_Trophy_Watcher_Stops_Without_Asking()
        {
            if (category == RunCategory.JrExplorer) Assert.Pass("the watcher never arms in Jr Explorer");
            StartRun();

            Call("OnTrophyTitleShown");

            AssertFinished();
        }

        [Test]
        public void The_Question_Lasts_About_Three_Seconds()
        {
            StartRun();

            TapRow(Stop);

            Assert.AreEqual(3f, (float)Get("stopArmedUntil") - Time.unscaledTime, 0.5f);
        }

        [Test]
        public void Pause_Drops_The_Stop_Question_And_Shows_The_Warning()
        {
            StartRun();
            TapRow(Stop);

            Call("OnStartPauseClicked");

            Assert.IsFalse((bool)Get("stopArmed"));
            Call("UpdateStatusLine");
            Assert.AreEqual("Confirm pause", Label("statusText"));
            StringAssert.StartsWith("Under 2 h", Label("pauseHintText"));
        }

        [Test]
        public void Stop_Drops_The_Pause_Question()
        {
            StartRun();
            Call("OnStartPauseClicked");

            TapRow(Stop);

            Assert.IsFalse((bool)Get("pauseArmed"));
            Assert.AreNotEqual("Sure?", StartLabel());
            AssertAsking();
        }

        // ---- helpers

        void StartRun()
        {
            Call("OnStartPauseClicked");
            Progress.rta = 600;
            Progress.elapsed = 600f;
            Set("rtaClock", new System.Diagnostics.Stopwatch());
        }

        string StartLabel()
        {
            object button = Get("startBtn");
            return ((Text)button.GetType().GetField("label").GetValue(button)).text;
        }

        void TapRow(string id) { Row(id).isOn = !Row(id).isOn; }

        void AssertAsking()
        {
            Assert.IsTrue((bool)Get("running"));
            Assert.IsFalse(Progress.finished);
            Assert.IsFalse(Row(Stop).isOn);
            Assert.IsFalse(((Dictionary<string, ItemState>)Get("states"))[Stop].done);
            Call("UpdateStatusLine");
            Assert.AreEqual("Confirm stop", Label("statusText"));
            Assert.AreEqual("Tap Stop timer again to finish the run.", Label("pauseHintText"));
        }

        void AssertFinished()
        {
            Assert.IsFalse((bool)Get("running"));
            Assert.IsTrue(Progress.finished);
            Assert.IsTrue(Row(Stop).isOn);
            Assert.IsTrue(((Dictionary<string, ItemState>)Get("states"))[Stop].done);
            Assert.IsNotNull(pbFile.Best);
            Assert.AreEqual("", Label("pauseHintText"));
        }

        Toggle Row(string id)
        {
            object row = ((IDictionary)Get("rows"))[id];
            return (Toggle)row.GetType().GetField("toggle").GetValue(row);
        }

        ProgressData Progress { get { return (ProgressData)Get("progress"); } }

        string Label(string field) { return ((Text)Get(field)).text; }

        object Get(string field) { return appType.GetField(field, Hidden).GetValue(app); }

        void Set(string field, object value) { appType.GetField(field, Hidden).SetValue(app, value); }

        void Call(string method, params object[] args) { appType.GetMethod(method, Hidden).Invoke(app, args); }
    }
}
