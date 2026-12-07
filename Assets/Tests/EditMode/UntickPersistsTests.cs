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

        [SetUp]
        public void SetUp()
        {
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
