using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace BPChecklist.Tests
{
    // ChecklistApp is in Assembly-CSharp, which this assembly can't reference, so it is driven by reflection.
    // Awake never runs in edit mode, and badChecklist stops Save: no files, no readers, no web requests.
    public class UntickPersistsTests
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

        Type appType;
        GameObject host;
        Component app;
        ItemState state;
        string trigger = "field:Done"; // the rule of the one row

        [SetUp]
        public void SetUp()
        {
            trigger = "field:Done"; // NUnit keeps one fixture instance for all the tests
            appType = Type.GetType("BPChecklist.ChecklistApp, Assembly-CSharp", true);
            host = new GameObject("UntickPersistsTests", typeof(RectTransform));
            Launch(new ProgressData { collapsed = new List<string>() });
        }

        [TearDown]
        public void TearDown() { UnityEngine.Object.DestroyImmediate(host); }

        [Test]
        public void A_Step_Unticked_By_Hand_Stays_Unticked_After_A_Relaunch()
        {
            ReadSave();
            Call("OnToggled", "a", false);
            Relaunch();

            ReadSave();

            Assert.IsFalse(state.done);
        }

        [Test]
        public void Ticking_The_Step_Again_Lets_The_Save_Tick_It_Again()
        {
            ReadSave();
            Call("OnToggled", "a", false);
            Call("OnToggled", "a", true);
            Relaunch(); // the ticks are not carried over, so the save has to do it

            ReadSave();

            Assert.IsTrue(state.done);
        }

        [Test]
        public void Reset_Forgets_The_Unticked_Steps()
        {
            ReadSave();
            Call("OnToggled", "a", false);
            Call("OnResetClicked"); // arms
            Call("OnResetClicked");
            Relaunch();

            ReadSave();

            Assert.IsTrue(state.done);
        }

        [Test]
        public void Progress_Saved_Without_Unticked_Steps_Reads_The_Save()
        {
            Relaunch(@"{""elapsed"":0,""collapsed"":[]}");

            ReadSave();

            Assert.IsTrue(state.done);
        }

        // the save keeps what the save showed of the row when it was unticked (#169), so a fact that came while the checklist was
        // closed still counts as new on the first read after the launch: the owner's rule that the save overrides a hand tick

        [Test]
        public void A_Fact_That_Came_While_The_Checklist_Was_Closed_Ticks_The_Row_On_The_First_Read()
        {
            UseClassroomRule();
            ReadClassroom(1, drafted: true, added: false);
            Assert.IsTrue(state.done);
            Call("OnToggled", "a", false);
            Relaunch(); // Classroom Added from the Drafting Studio while the checklist is closed

            ReadClassroom(2, drafted: true, added: true);

            Assert.IsTrue(state.done);
            Assert.IsFalse(((ProgressData)Get("progress")).unticked.Contains("a"));
            Assert.IsNull(((ProgressData)Get("progress")).FactsFor("a"));
        }

        [Test]
        public void The_Same_Facts_After_A_Relaunch_Leave_The_Row_Unticked()
        {
            UseClassroomRule();
            ReadClassroom(1, drafted: true, added: false);
            Call("OnToggled", "a", false);
            Relaunch();

            ReadClassroom(2, drafted: true, added: false);
            Relaunch();
            ReadClassroom(3, drafted: true, added: false);

            Assert.IsFalse(state.done);
        }

        [Test]
        public void Facts_Seen_On_A_Later_Read_Are_Kept_For_The_Next_Launch()
        {
            UseClassroomRule();
            Call("OnToggled", "a", true);
            Call("OnToggled", "a", false); // unticked before any read: nothing is recorded yet
            ReadClassroom(2, drafted: true, added: false); // the first read notes what the save shows and ticks nothing
            Assert.IsFalse(state.done);
            Relaunch();

            ReadClassroom(3, drafted: true, added: true);

            Assert.IsTrue(state.done);
        }

        [Test]
        public void A_Progress_File_Without_Facts_Loads_And_Holds_The_Untick_On_The_First_Read()
        {
            UseClassroomRule();
            Relaunch(@"{""elapsed"":0,""collapsed"":[],""unticked"":[""a""]}"); // as an earlier version wrote it
            Assert.IsNotNull(((ProgressData)Get("progress")).untickedFacts);
            Assert.IsNull(((ProgressData)Get("progress")).FactsFor("a"));

            ReadClassroom(1, drafted: true, added: true);

            Assert.IsFalse(state.done);
            Assert.IsNotNull(((ProgressData)Get("progress")).FactsFor("a")); // noted now, for the reads after
        }

        [Test]
        public void Facts_Are_Kept_Only_For_Rows_Still_Unticked()
        {
            var data = new ProgressData();
            data.unticked.Add("a");
            data.SetFacts("a", new List<string> { "room:Classroom" });
            data.SetFacts("b", new List<string> { "room:Classroom" });

            data.PruneFacts();

            Assert.IsNotNull(data.FactsFor("a"));
            Assert.IsNull(data.FactsFor("b"));
        }

        void UseClassroomRule()
        {
            trigger = "event:Classroom_Added || room:Classroom";
            Relaunch(JsonUtility.ToJson(Get("progress")));
        }

        void ReadClassroom(int minute, bool drafted, bool added)
        {
            var snapshot = new BPSnapshot { slotFound = true, fileWriteUtc = DateTime.UtcNow.AddMinutes(minute) };
            if (drafted) snapshot.rooms["Classroom"] = 1;
            if (added) snapshot.fields["Classroom Added"] = "true";
            Call("OnSnapshot", snapshot);
        }

        // what progress.json holds is all that the next launch gets
        void Relaunch() { Relaunch(JsonUtility.ToJson(Get("progress"))); }

        void Relaunch(string json)
        {
            UnityEngine.Object.DestroyImmediate(host);
            host = new GameObject("UntickPersistsTests", typeof(RectTransform));
            Launch(JsonUtility.FromJson<ProgressData>(json));
        }

        void Launch(ProgressData progress)
        {
            app = host.AddComponent(appType);
            state = new ItemState { id = "a" };

            var section = new ChecklistSection { title = "Section" };
            section.items.Add(new ChecklistItem { id = "a", text = "Step", trigger = trigger });
            var definition = new ChecklistDefinition();
            definition.sections.Add(section);

            Set("font", Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
            Set("def", definition);
            Set("progress", progress);
            Set("badChecklist", true);
            Set("pbFile", new PbFile(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")), json => null, best => ""));
            ((List<string>)Get("order")).Add("a");
            ((Dictionary<string, ItemState>)Get("states"))["a"] = state;
            ((Dictionary<string, string>)Get("triggers"))["a"] = trigger;

            Component src = AddReader("SpeedrunComClient", "src");
            src.GetType().GetProperty("Settings").SetValue(src, new SrcSettings(), null);
            src.GetType().GetProperty("Result").SetValue(src, new SrcResult(), null);
            AddReader("RegionWatcher", "stopWatcher");
            AddReader("IgtReader", "igt");

            Call("BuildUI");
        }

        Component AddReader(string typeName, string field)
        {
            Component reader = host.AddComponent(Type.GetType("BPChecklist." + typeName + ", Assembly-CSharp", true));
            Set(field, reader);
            return reader;
        }

        void ReadSave()
        {
            var snapshot = new BPSnapshot { slotFound = true, fileWriteUtc = DateTime.UtcNow.AddMinutes(1) };
            snapshot.fields["Done"] = "true";
            Call("OnSnapshot", snapshot);
        }

        object Get(string field) { return appType.GetField(field, Hidden).GetValue(app); }

        void Set(string field, object value) { appType.GetField(field, Hidden).SetValue(app, value); }

        void Call(string method, params object[] args) { appType.GetMethod(method, Hidden).Invoke(app, args); }
    }
}
