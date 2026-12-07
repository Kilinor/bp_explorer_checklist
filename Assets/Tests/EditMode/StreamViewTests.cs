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
        public void Unticking_It_Falls_Back_To_The_Last_Finished_Row()
        {
            Toggle("low").isOn = true;
            Toggle("high").isOn = true;

            Toggle("high").isOn = false;

            Assert.IsTrue(Shown("high"));
            Assert.IsTrue(Shown("low"));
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
