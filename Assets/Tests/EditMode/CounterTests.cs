using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace BPChecklist.Tests
{
    // ChecklistApp is in Assembly-CSharp, which this assembly can't reference, so it is driven by reflection.
    // Awake never runs in edit mode, and badChecklist stops Save: no files, no readers, no web requests.
    public class CounterTests
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

        Type appType;
        GameObject host;
        Component app;
        ItemState state;

        [SetUp]
        public void SetUp()
        {
            appType = Type.GetType("BPChecklist.ChecklistApp, Assembly-CSharp", true);
            host = new GameObject("CounterTests", typeof(RectTransform));
            app = host.AddComponent(appType);
            state = new ItemState { id = "outer" };

            var section = new ChecklistSection { title = "Section" };
            section.items.Add(new ChecklistItem { id = "outer", text = "Outer", group = "Rooms", count = 8 });
            var definition = new ChecklistDefinition();
            definition.sections.Add(section);

            Set("font", Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
            Set("def", definition);
            Set("progress", new ProgressData { collapsed = new List<string>() });
            Set("badChecklist", true);
            Set("pbFile", new PbFile(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")), json => null, best => ""));
            ((List<string>)Get("order")).Add("outer");
            ((Dictionary<string, ItemState>)Get("states"))["outer"] = state;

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
        public void A_Counter_The_Save_File_Ticks_Reads_As_Full()
        {
            ((Dictionary<string, string>)Get("triggers"))["outer"] = "room:Parlor";
            var save = new BPSnapshot { fileWriteUtc = DateTime.UtcNow };
            save.rooms["Parlor"] = 1;

            Call("OnSnapshot", save);

            Assert.IsTrue(state.done);
            StringAssert.Contains("8/8", Cell().GetComponentInChildren<Text>(true).text);
        }

        [Test]
        public void Right_Click_Lowers_A_Partly_Filled_Counter()
        {
            Click(PointerEventData.InputButton.Left);
            Click(PointerEventData.InputButton.Left);
            Click(PointerEventData.InputButton.Left);

            Click(PointerEventData.InputButton.Right);

            Assert.AreEqual(2, state.count);
            Assert.IsFalse(Cell().isOn);
        }

        [Test]
        public void Right_Click_Stops_At_Zero()
        {
            Click(PointerEventData.InputButton.Right);

            Assert.AreEqual(0, state.count);
            Assert.IsFalse(state.done);
        }

        [Test]
        public void Right_Click_Steps_A_Finished_Counter_Back_By_One()
        {
            state.done = true; // as the save file ticks it: done, with no clicks counted

            Click(PointerEventData.InputButton.Right);

            Assert.AreEqual(7, state.count);
            Assert.IsFalse(state.done);
        }

        [Test]
        public void A_Counter_Stepped_Back_Is_Not_Filled_Again_By_The_Save_File()
        {
            SaveFileShowsTheCounterDone();

            Click(PointerEventData.InputButton.Right);
            Click(PointerEventData.InputButton.Right);
            SaveFileShowsTheCounterDone();

            Assert.AreEqual(6, state.count);
            Assert.IsFalse(state.done);
        }

        [Test]
        public void A_Counter_Filled_Again_By_Hand_Follows_The_Save_File_Again()
        {
            SaveFileShowsTheCounterDone();
            Click(PointerEventData.InputButton.Right);
            Click(PointerEventData.InputButton.Left);

            state.done = false; // unticked without SetCount, so only the suppression could keep the save out
            SaveFileShowsTheCounterDone();

            Assert.IsTrue(state.done);
        }

        void SaveFileShowsTheCounterDone()
        {
            ((Dictionary<string, string>)Get("triggers"))["outer"] = "room:Parlor";
            var save = new BPSnapshot { fileWriteUtc = DateTime.UtcNow };
            save.rooms["Parlor"] = 1;
            Call("OnSnapshot", save);
        }

        Toggle Cell() { return host.GetComponentInChildren<Toggle>(true); }

        void Click(PointerEventData.InputButton button)
        {
            var click = new PointerEventData(null) { button = button };
            ExecuteEvents.Execute(Cell().gameObject, click, ExecuteEvents.pointerClickHandler);
        }

        object Get(string field) { return appType.GetField(field, Hidden).GetValue(app); }

        void Set(string field, object value) { appType.GetField(field, Hidden).SetValue(app, value); }

        void Call(string method, params object[] args) { appType.GetMethod(method, Hidden).Invoke(app, args); }
    }
}
