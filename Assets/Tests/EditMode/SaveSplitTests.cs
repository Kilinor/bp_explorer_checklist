using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace BPChecklist.Tests
{
    // ChecklistApp is in Assembly-CSharp, which this assembly can't reference, so it is driven by reflection.
    // Awake never runs in edit mode, and badChecklist stops Save: no files, no readers, no web requests.
    public class SaveSplitTests
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

        Type appType;
        GameObject host;
        Component app;
        ProgressData progress;
        ItemState state;

        [SetUp]
        public void SetUp()
        {
            appType = Type.GetType("BPChecklist.ChecklistApp, Assembly-CSharp", true);
            host = new GameObject("SaveSplitTests", typeof(RectTransform));
            app = host.AddComponent(appType);
            progress = new ProgressData { collapsed = new List<string>() };
            state = new ItemState { id = "a" };

            var section = new ChecklistSection { title = "Section" };
            section.items.Add(new ChecklistItem { id = "a", text = "Step", trigger = "field:Done" });
            var definition = new ChecklistDefinition();
            definition.sections.Add(section);

            Set("font", Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
            Set("def", definition);
            Set("progress", progress);
            Set("badChecklist", true);
            Set("pbFile", new PbFile(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")), json => null, best => ""));
            ((List<string>)Get("order")).Add("a");
            ((Dictionary<string, ItemState>)Get("states"))["a"] = state;
            ((Dictionary<string, string>)Get("triggers"))["a"] = "field:Done";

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
        public void A_Save_Read_Before_The_Run_Ticks_The_Step_Without_A_Split()
        {
            ReadSave();

            Assert.IsTrue(state.done);
            Assert.AreEqual(0f, state.time);
            CollectionAssert.DoesNotContain(ShownTexts(), "0:00");
        }

        [Test]
        public void A_Save_Read_With_The_Clock_Stopped_Does_Not_Stamp_The_Saved_Time()
        {
            progress.rta = 600; // relaunched mid-run, not resumed yet

            ReadSave();

            Assert.IsTrue(state.done);
            Assert.AreEqual(0f, state.time);
        }

        [Test]
        public void A_Save_Read_During_The_Run_Stamps_The_Split()
        {
            progress.rta = 90;
            Set("running", true);

            ReadSave();

            Assert.AreEqual(90f, state.time);
            CollectionAssert.Contains(ShownTexts(), "1:30");
        }

        void ReadSave()
        {
            var snapshot = new BPSnapshot { slotFound = true, fileWriteUtc = DateTime.UtcNow };
            snapshot.fields["Done"] = "true";
            Call("OnSnapshot", snapshot);
        }

        List<string> ShownTexts()
        {
            var texts = new List<string>();
            foreach (Text text in host.GetComponentsInChildren<Text>(true)) texts.Add(text.text);
            return texts;
        }

        object Get(string field) { return appType.GetField(field, Hidden).GetValue(app); }

        void Set(string field, object value) { appType.GetField(field, Hidden).SetValue(app, value); }

        void Call(string method, params object[] args) { appType.GetMethod(method, Hidden).Invoke(app, args); }
    }
}
