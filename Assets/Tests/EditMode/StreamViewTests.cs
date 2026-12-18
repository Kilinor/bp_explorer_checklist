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
                ((Dictionary<string, string>)Get("triggers"))[item.id] = "field:" + item.id; // the save ticks it with the field of its own id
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

            ReadSave(1);

            Assert.IsTrue(Shown("high"));
        }

        // point 2 of the owner's answer: a hand untick holds, however many days later the save shows the flame lit
        [Test]
        public void A_Row_Unticked_By_Hand_Is_Not_Ticked_By_A_Save_Days_Later()
        {
            Toggle("high").isOn = true;
            Toggle("high").isOn = false;

            ReadSave(2);
            ReadSave(5, "high");

            Assert.IsFalse(Toggle("high").isOn);
            Assert.IsTrue(Shown("high"));
        }

        // a snapshot that shows the given fields as set; each read is newer than the last
        void ReadSave(int day, params string[] fields)
        {
            var snapshot = new BPSnapshot { slotFound = true, day = day, fileWriteUtc = DateTime.UtcNow.AddMinutes(day) };
            foreach (var f in fields) snapshot.fields[f] = "true";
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
