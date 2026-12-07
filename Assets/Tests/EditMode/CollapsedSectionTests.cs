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
    public class CollapsedSectionTests
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

        Type appType;
        GameObject host;
        Component app;
        Dictionary<string, ItemState> states;

        [SetUp]
        public void SetUp()
        {
            appType = Type.GetType("BPChecklist.ChecklistApp, Assembly-CSharp", true);
            host = new GameObject("CollapsedSectionTests", typeof(RectTransform));
            app = host.AddComponent(appType);
            states = (Dictionary<string, ItemState>)Get("states");

            var definition = new ChecklistDefinition();
            definition.sections.Add(Section("Before the run", "before"));
            definition.sections.Add(Section("Day 1", "first"));
            foreach (string id in new[] { "before", "first" })
            {
                ((List<string>)Get("order")).Add(id);
                states[id] = new ItemState { id = id };
            }

            Set("font", Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
            Set("def", definition);
            Set("progress", new ProgressData { collapsed = new List<string> { "Before the run" } });
            Set("badChecklist", true);
            Set("pbFile", new PbFile(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")), json => null, best => ""));

            Type srcType = Type.GetType("BPChecklist.SpeedrunComClient, Assembly-CSharp", true);
            Component src = host.AddComponent(srcType);
            srcType.GetProperty("Settings").SetValue(src, new SrcSettings(), null);
            srcType.GetProperty("Result").SetValue(src, new SrcResult(), null);
            Set("src", src);

            Call("BuildUI");
            Call("RefreshAll");
        }

        [TearDown]
        public void TearDown() { UnityEngine.Object.DestroyImmediate(host); }

        [Test]
        public void The_Current_Step_Is_Not_In_A_Collapsed_Section()
        {
            Assert.AreEqual("first", Get("currentId"));
        }

        [Test]
        public void Next_Ticks_The_First_Step_That_Can_Be_Seen()
        {
            Call("OnNextClicked");

            Assert.IsTrue(states["first"].done);
            Assert.IsFalse(states["before"].done);
        }

        [Test]
        public void Next_Does_Nothing_When_Only_Collapsed_Steps_Are_Left()
        {
            Call("OnNextClicked");
            Call("OnNextClicked");

            Assert.IsFalse(states["before"].done);
            Assert.IsNull(Get("currentId"));
        }

        static ChecklistSection Section(string title, string id)
        {
            var section = new ChecklistSection { title = title };
            section.items.Add(new ChecklistItem { id = id, text = id });
            return section;
        }

        object Get(string field) { return appType.GetField(field, Hidden).GetValue(app); }

        void Set(string field, object value) { appType.GetField(field, Hidden).SetValue(app, value); }

        void Call(string method, params object[] args) { appType.GetMethod(method, Hidden).Invoke(app, args); }
    }
}
