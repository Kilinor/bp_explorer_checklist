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
    // ChecklistApp is driven by reflection, as in CounterTests: no files, no readers, no web requests.
    public class StreamViewTests
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

        Type appType;
        GameObject host;
        Component app;

        [SetUp]
        public void SetUp()
        {
            appType = Type.GetType("BPChecklist.ChecklistApp, Assembly-CSharp", true);
            host = new GameObject("StreamViewTests", typeof(RectTransform));
            app = host.AddComponent(appType);

            var section = new ChecklistSection { title = "Section" };
            section.items.Add(new ChecklistItem { id = "box", text = "Knight", group = "Chess" });
            section.items.Add(new ChecklistItem { id = "high", text = "High" });
            section.items.Add(new ChecklistItem { id = "low", text = "Low" });
            section.items.Add(new ChecklistItem { id = "classroom", text = "Classroom", trigger = "event:Classroom_Added || room:Classroom" });
            string[] flames = { "Orchard", "Gemstone", "Hovel", "Schoolhouse" };
            foreach (var flame in flames)
                section.items.Add(new ChecklistItem { id = "flame_" + flame, text = flame, group = "Four Flames", trigger = "event:Gas_" + flame });
            var definition = new ChecklistDefinition();
            definition.sections.Add(section);

            Set("font", Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
            Set("def", definition);
            Set("progress", new ProgressData { collapsed = new List<string>() });
            Set("badChecklist", true);
            Set("compact", true);
            Set("pbFile", new PbFile(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")), json => null, best => ""));
            foreach (var item in section.items)
            {
                ((List<string>)Get("order")).Add(item.id);
                ((Dictionary<string, ItemState>)Get("states"))[item.id] = new ItemState { id = item.id };
                ((Dictionary<string, string>)Get("triggers"))[item.id] = string.IsNullOrEmpty(item.trigger) ? "field:" + item.id : item.trigger; // else the save ticks it with the field of its own id
            }

            Type srcType = Type.GetType("BPChecklist.SpeedrunComClient, Assembly-CSharp", true);
            Component src = host.AddComponent(srcType);
            srcType.GetProperty("Settings").SetValue(src, new SrcSettings(), null);
            srcType.GetProperty("Result").SetValue(src, new SrcResult(), null);
            Set("src", src);

            Call("BuildUI");
        }

        [TearDown]
        public void TearDown() { UnityEngine.Object.DestroyImmediate(host); }

        [Test]
        public void The_Row_Ticked_Last_Stays_Even_With_A_Later_Row_Done()
        {
            Toggle("low").isOn = true;
            Toggle("high").isOn = true;

            Assert.IsTrue(Shown("high"));
            Assert.IsFalse(Shown("low"));
        }

        [Test]
        public void A_Grouped_Box_Ticked_Last_Keeps_Its_Line()
        {
            Toggle("low").isOn = true;
            Toggle("box").isOn = true;

            Assert.IsTrue(Shown("box"));
            Assert.IsFalse(Shown("low"));
        }

        [Test]
        public void Unticking_It_Keeps_No_Finished_Row()
        {
            Toggle("low").isOn = true;
            Toggle("high").isOn = true;

            Toggle("high").isOn = false;

            Assert.IsTrue(Shown("high")); // not finished again
            Assert.IsFalse(Shown("low"));
        }

        // #169: a row the save ticks hides at once; a row ticked by hand (or the app) stays until the next save read

        [Test]
        public void A_Row_The_Save_Ticks_Hides_At_Once()
        {
            ReadSave(1, "high");

            Assert.IsTrue(Toggle("high").isOn);
            Assert.IsFalse(Shown("high"));
            Assert.IsTrue(Shown("low"));
        }

        [Test]
        public void A_Grouped_Box_The_Save_Ticks_Takes_Its_Line_Away_At_Once()
        {
            ReadSave(1, "box");

            Assert.IsFalse(Shown("box"));
        }

        [Test]
        public void A_Row_Ticked_By_Hand_Stays_Until_The_Next_Save_Read_Then_Hides()
        {
            Toggle("high").isOn = true;
            Assert.IsTrue(Shown("high"));

            ReadSave(1);

            Assert.IsTrue(Toggle("high").isOn); // still done: only the view lets go of it
            Assert.IsFalse(Shown("high"));
        }

        [Test]
        public void A_Grouped_Box_Ticked_By_Hand_Keeps_Its_Line_Until_The_Next_Save_Read()
        {
            Toggle("box").isOn = true;
            Assert.IsTrue(Shown("box"));

            ReadSave(1);

            Assert.IsFalse(Shown("box"));
        }

        [Test]
        public void The_Stop_Timer_Step_Stays_Until_The_Next_Save_Read()
        {
            Call("CheckItem", "low");
            Assert.IsTrue(Shown("low"));

            ReadSave(1);

            Assert.IsFalse(Shown("low"));
        }

        [Test]
        public void A_Row_The_Save_Ticks_Does_Not_Take_The_Place_Of_The_One_Ticked_By_Hand()
        {
            Toggle("high").isOn = true;

            // the save ticks "low" in the same read that lets go of "high": both hide
            ReadSave(1, "low");

            Assert.IsFalse(Shown("high"));
            Assert.IsFalse(Shown("low"));
        }

        [Test]
        public void A_Save_Read_Before_The_Reset_Does_Not_Let_Go_Of_The_Row()
        {
            Toggle("high").isOn = true;
            ((ProgressData)Get("progress")).resetUtcTicks = DateTime.UtcNow.AddHours(1).Ticks;

            object before = Get("lastRead");

            ReadSave(1);
            Call("RefreshAll"); // anything that redraws the list

            Assert.IsTrue(Shown("high"));
            Assert.AreSame(before, Get("lastRead")); // an old save is not a read: nothing to compare the next one with
            Assert.AreEqual("high", (string)Get("lastTicked"));
        }

        // the save overrides a hand tick (#169): an untick holds against what the save showed then, not against a new fact

        [Test]
        public void A_Row_Unticked_After_The_Save_Ticked_It_Stays_Unticked_Across_Later_Saves()
        {
            ReadRooms(1, new string[0], "Classroom"); // drafted: ticked, and hidden
            Assert.IsTrue(Toggle("classroom").isOn);
            Toggle("classroom").isOn = false;

            ReadRooms(2, new string[0], "Classroom");
            ReadRooms(5, new string[0], "Classroom");

            Assert.IsFalse(Toggle("classroom").isOn);
            Assert.IsTrue(Shown("classroom"));
        }

        [Test]
        public void A_New_Save_Event_Ticks_The_Row_Unticked_By_Hand_And_Hides_It()
        {
            ReadRooms(1, new string[0], "Classroom"); // drafted
            Toggle("classroom").isOn = false;
            ReadRooms(2, new string[0], "Classroom");
            Assert.IsFalse(Toggle("classroom").isOn);

            ReadRooms(3, new[] { "Classroom Added" }, "Classroom"); // added from the Studio

            Assert.IsTrue(Toggle("classroom").isOn);
            Assert.IsFalse(Shown("classroom"));
            Assert.IsFalse(((ProgressData)Get("progress")).unticked.Contains("classroom"));
        }

        [Test]
        public void The_Last_Flame_Lit_Ticks_The_Box_Unticked_By_Hand_And_Hides_The_Line()
        {
            ReadSave(1, "Gas Flame - Orchard", "Gas Flame - Gemstone", "Gas Flame - Hovel");
            Toggle("flame_Schoolhouse").isOn = true;
            Toggle("flame_Schoolhouse").isOn = false;
            ReadSave(2, "Gas Flame - Orchard", "Gas Flame - Gemstone", "Gas Flame - Hovel");
            Assert.IsFalse(Toggle("flame_Schoolhouse").isOn);
            Assert.IsTrue(Shown("flame_Schoolhouse"));

            ReadSave(5, "Gas Flame - Orchard", "Gas Flame - Gemstone", "Gas Flame - Hovel", "Gas Flame - Schoolhouse");

            Assert.IsTrue(Toggle("flame_Schoolhouse").isOn);
            Assert.IsFalse(Shown("flame_Schoolhouse")); // the whole Four Flames line is gone
        }

        // a save tick hides a row only when every box of the row is complete (the owner's clarification on #169)

        [Test]
        public void One_Flame_The_Save_Ticks_Leaves_The_Four_Flames_Line_On_Screen()
        {
            ReadSave(1, "Gas Flame - Orchard");

            Assert.IsTrue(Toggle("flame_Orchard").isOn);
            Assert.IsTrue(Shown("flame_Orchard"));
            Assert.IsTrue(Shown("flame_Gemstone"));
        }

        [Test]
        public void A_New_Fact_For_A_Flame_Unticked_By_Hand_Ticks_It_But_Keeps_The_Line_While_Others_Are_Open()
        {
            ReadSave(1);
            Toggle("flame_Orchard").isOn = true;
            Toggle("flame_Orchard").isOn = false;

            ReadSave(2, "Gas Flame - Orchard"); // the flame is lit: a new fact

            Assert.IsTrue(Toggle("flame_Orchard").isOn);
            Assert.IsFalse(((ProgressData)Get("progress")).unticked.Contains("flame_Orchard"));
            Assert.IsTrue(Shown("flame_Orchard")); // Hovel and Schoolhouse are still open
        }

        [Test]
        public void A_Flame_Ticked_By_Hand_That_The_Save_Marks_Keeps_The_Line_While_Others_Are_Open()
        {
            Toggle("flame_Hovel").isOn = true;

            ReadSave(1, "Gas Flame - Hovel");

            Assert.IsTrue(Toggle("flame_Hovel").isOn);
            Assert.IsTrue(Shown("flame_Hovel"));
        }

        [Test]
        public void A_Row_Ticked_By_Hand_That_The_Save_Then_Marks_Hides_Straight_Away()
        {
            Toggle("high").isOn = true;
            Assert.IsTrue(Shown("high"));

            ReadSave(1, "high");

            Assert.IsTrue(Toggle("high").isOn);
            Assert.IsFalse(Shown("high"));
        }

        [Test]
        public void A_Hand_Untick_Holds_For_A_First_Read_After_A_Relaunch()
        {
            Toggle("high").isOn = true;
            Toggle("high").isOn = false;
            Set("lastRead", null); // a new launch has no earlier read to compare with

            ReadSave(1, "high");

            Assert.IsFalse(Toggle("high").isOn);
        }

        // a snapshot that shows the given fields as set; each read is newer than the last
        void ReadSave(int day, params string[] fields) { ReadRooms(day, fields); }

        void ReadRooms(int day, string[] fields, params string[] rooms)
        {
            var snapshot = new BPSnapshot { slotFound = true, day = day, fileWriteUtc = DateTime.UtcNow.AddMinutes(day) };
            foreach (var f in fields) snapshot.fields[f] = "true";
            if (rooms != null) foreach (var r in rooms) snapshot.rooms[r] = 1;
            Call("OnSnapshot", snapshot);
        }

        [Test]
        public void A_Step_Ticked_By_The_App_Counts_As_Ticked_Last()
        {
            Toggle("high").isOn = true;

            Call("CheckItem", "low"); // as the trophy watcher ticks "Stop timer"

            Assert.IsTrue(Shown("low"));
            Assert.IsFalse(Shown("high"));
        }

        // the row, or for a grouped box the line holding it
        bool Shown(string id) { return Toggle(id).gameObject.activeInHierarchy; }

        Toggle Toggle(string id)
        {
            object row = ((IDictionary)Get("rows"))[id];
            return (Toggle)row.GetType().GetField("toggle").GetValue(row);
        }

        object Get(string field) { return appType.GetField(field, Hidden).GetValue(app); }

        void Set(string field, object value) { appType.GetField(field, Hidden).SetValue(app, value); }

        void Call(string method, params object[] args) { appType.GetMethod(method, Hidden).Invoke(app, args); }
    }
}
