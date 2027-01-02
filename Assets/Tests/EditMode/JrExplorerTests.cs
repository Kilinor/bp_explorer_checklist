using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace BPChecklist.Tests
{
    // Jr Explorer (#122) in the app: its sections are left out and the stop watcher never arms. ChecklistApp is in
    // Assembly-CSharp, which this assembly can't reference, so it is driven by reflection. Awake never runs in edit
    // mode, and badChecklist stops Save: no files, no readers, no web requests.
    public class JrExplorerTests
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

        Type appType;
        GameObject host;
        Component app;
        SrcSettings settings;

        [SetUp]
        public void SetUp()
        {
            appType = Type.GetType("BPChecklist.ChecklistApp, Assembly-CSharp", true);
            host = new GameObject("JrExplorerTests", typeof(RectTransform));
            app = host.AddComponent(appType);
            settings = new SrcSettings();

            Set("font", Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
            Set("progress", new ProgressData { collapsed = new List<string>() });
            Set("badChecklist", true);
            Set("pbFile", new PbFile(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")), json => null, best => ""));

            Type srcType = Type.GetType("BPChecklist.SpeedrunComClient, Assembly-CSharp", true);
            Component src = host.AddComponent(srcType);
            srcType.GetProperty("Settings").SetValue(src, settings, null);
            srcType.GetProperty("Result").SetValue(src, new SrcResult(), null);
            Set("src", src);

            Set("stopWatcher", host.AddComponent(Type.GetType("BPChecklist.RegionWatcher, Assembly-CSharp", true)));
            Set("igt", host.AddComponent(Type.GetType("BPChecklist.IgtReader, Assembly-CSharp", true)));
            Call("BuildHeader", host.transform);
        }

        [TearDown]
        public void TearDown() { UnityEngine.Object.DestroyImmediate(host); }

        // ---- the sections

        // loads the checklist as LoadData would for the chosen category, and builds its list
        void ShowChecklist()
        {
            var def = RunCategory.VisibleSections(
                JsonUtility.FromJson<ChecklistDefinition>(File.ReadAllText(Path.Combine(Application.dataPath, "Resources/default_checklist.json"))),
                settings.runCategory);
            var states = (Dictionary<string, ItemState>)Get("states");
            var order = (List<string>)Get("order");
            foreach (var sec in def.sections)
                foreach (var item in sec.items) { states[item.id] = new ItemState { id = item.id }; order.Add(item.id); }
            Set("def", def);
            Call("BuildUI");
            Call("RefreshAll");
        }

        bool HasRow(string id) { return ((IDictionary)Get("rows")).Contains(id); }

        [Test]
        public void Explorer_Percent_Shows_The_Unlocks()
        {
            ShowChecklist();

            Assert.IsTrue(HasRow("fp_conservatory"));   // Floorplans
            Assert.IsTrue(HasRow("add_dormitory"));     // Studio additions
            Assert.IsTrue(HasRow("req_flame_orch"));
        }

        [Test]
        public void Jr_Explorer_Leaves_Out_The_Floorplans_And_The_Studio_Additions()
        {
            settings.runCategory = "Jr Explorer";
            ShowChecklist();

            Assert.IsFalse(HasRow("fp_conservatory"));
            Assert.IsFalse(HasRow("add_dormitory"));
            Assert.IsTrue(HasRow("req_flame_orch"));    // the other sections are all there
            Assert.IsTrue(HasRow("rooms_outer"));
            Assert.IsTrue(HasRow("fin_stop"));
        }

        [TestCase("req_perm_grotto")]   // Blackbridge
        [TestCase("req_redbox")]
        [TestCase("req_chip_bridge")]
        [TestCase("req_chip_vase")]
        [TestCase("rooms_black")]
        [TestCase("fin_trophy")]
        public void Only_Explorer_Percent_Has_A_Row_For(string id)
        {
            ShowChecklist();
            Assert.IsTrue(HasRow(id));

            UnityEngine.Object.DestroyImmediate(host);
            SetUp();
            settings.runCategory = "Jr Explorer";
            ShowChecklist();
            Assert.IsFalse(HasRow(id));
        }

        [Test]
        public void Explorer_Percent_Stop_Timer_Note_Says_It_Stops_Itself()
        {
            ShowChecklist();

            StringAssert.Contains("Stops itself", StopNote());
        }

        [Test]
        public void Jr_Explorer_Stop_Timer_Note_Does_Not_Say_It_Stops_Itself()
        {
            settings.runCategory = "Jr Explorer";
            ShowChecklist();

            StringAssert.DoesNotContain("Stops itself", StopNote());
            StringAssert.Contains("by hand", StopNote());
        }

        string StopNote()
        {
            foreach (var sec in ((ChecklistDefinition)Get("def")).sections)
                foreach (var item in sec.items)
                    if (item.id == "fin_stop") return item.note;
            return null;
        }

        // ---- the stop watcher

        bool ReadArmed()
        {
            object watcher = Get("stopWatcher");
            return (bool)watcher.GetType().GetField("armed", Hidden).GetValue(watcher);
        }

        bool Running { get { return (bool)Get("running"); } }

        ProgressData Progress { get { return (ProgressData)Get("progress"); } }

        [Test]
        public void Starting_An_Explorer_Percent_Run_Arms_The_Stop_Watcher()
        {
            Call("OnStartPauseClicked");

            Assert.IsTrue(Running);
            Assert.IsTrue(ReadArmed());
        }

        [Test]
        public void Starting_A_Jr_Explorer_Run_Leaves_The_Stop_Watcher_Disarmed()
        {
            settings.runCategory = "Jr Explorer";
            Call("OnStartPauseClicked");

            Assert.IsTrue(Running);
            Assert.IsFalse(ReadArmed());
        }

        [Test]
        public void Resuming_A_Jr_Explorer_Run_After_A_Relaunch_Leaves_The_Stop_Watcher_Disarmed()
        {
            settings.runCategory = "Jr Explorer";
            Progress.elapsed = 600f;                 // reloaded with time on the clock, not running
            Call("OnStartPauseClicked");

            Assert.IsTrue(Running);
            Assert.IsFalse(ReadArmed());
        }

        [Test]
        public void Resuming_An_Explorer_Percent_Run_After_A_Relaunch_Arms_The_Stop_Watcher()
        {
            Progress.elapsed = 600f;
            Call("OnStartPauseClicked");

            Assert.IsTrue(ReadArmed());
        }

        [Test]
        public void Switching_To_Jr_Explorer_Disarms_A_Watcher_That_Was_Armed()
        {
            Call("ArmStopWatcher");
            Assert.IsTrue(ReadArmed());

            settings.runCategory = "Jr Explorer";
            Call("ArmStopWatcher");
            Assert.IsFalse(ReadArmed());
        }

        [Test]
        public void The_Stop_Watcher_Setting_Is_Not_Changed_By_Jr_Explorer()
        {
            object watcher = Get("stopWatcher");
            Type type = watcher.GetType();
            type.GetField("settings", Hidden).SetValue(watcher, Activator.CreateInstance(type.GetNestedType("Settings", BindingFlags.NonPublic), true));
            bool before = (bool)type.GetProperty("Enabled").GetValue(watcher, null);

            settings.runCategory = "Jr Explorer";
            Call("OnStartPauseClicked");

            Assert.AreEqual(before, (bool)type.GetProperty("Enabled").GetValue(watcher, null));
        }

        // ---- finishing by hand

        [Test]
        public void In_Jr_Explorer_Ticking_Stop_Timer_Twice_Finishes_The_Run()
        {
            settings.runCategory = "Jr Explorer";
            ShowChecklist();
            Call("OnStartPauseClicked");

            Call("OnToggled", "fin_stop", true);
            Call("OnToggled", "fin_stop", true);

            Assert.IsFalse(Running);
            Assert.IsTrue(Progress.finished);
        }

        [Test]
        public void In_Explorer_Percent_One_Tick_Of_Stop_Timer_Does_Not_Finish_The_Run()
        {
            ShowChecklist();
            Call("OnStartPauseClicked");

            Call("OnToggled", "fin_stop", true);

            Assert.IsTrue(Running);
            Assert.IsFalse(Progress.finished);
        }

        object Get(string field) { return appType.GetField(field, Hidden).GetValue(app); }

        void Set(string field, object value) { appType.GetField(field, Hidden).SetValue(app, value); }

        void Call(string method, params object[] args) { appType.GetMethod(method, Hidden).Invoke(app, args); }
    }
}
