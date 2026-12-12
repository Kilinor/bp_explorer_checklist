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
    // Hide the Red Box once the Treasure Trove is added (#135). The rule itself, then the app: ChecklistApp is in
    // Assembly-CSharp, which this assembly can't reference, so it is driven by reflection (see JrExplorerTests).
    public class RedBoxHiddenTests
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        const string RedBox = "req_redbox";
        const string Trove = "fp_treasure";

        // ---- the rule

        [Test]
        public void The_Red_Box_Is_Hidden_Once_The_Treasure_Trove_Is_Added()
        {
            Assert.IsTrue(RowVisibility.IsHidden(RedBox, id => id == Trove));
        }

        [Test]
        public void The_Red_Box_Is_Shown_Until_Then()
        {
            Assert.IsFalse(RowVisibility.IsHidden(RedBox, id => false));
            Assert.IsFalse(RowVisibility.IsHidden(RedBox, id => id == RedBox));   // its own tick does not hide it
        }

        [TestCase("req_perm_grotto")]
        [TestCase("req_chip_bridge")]
        [TestCase("fp_treasure")]
        [TestCase("rooms_black")]
        public void No_Other_Row_Is_Hidden(string id)
        {
            Assert.IsFalse(RowVisibility.IsHidden(id, other => true));
        }

        // ---- the app

        Type appType;
        GameObject host;
        Component app;

        [SetUp]
        public void SetUp()
        {
            appType = Type.GetType("BPChecklist.ChecklistApp, Assembly-CSharp", true);
            host = new GameObject("RedBoxHiddenTests", typeof(RectTransform));
            app = host.AddComponent(appType);
            var settings = new SrcSettings();

            Set("font", Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
            Set("progress", new ProgressData { collapsed = new List<string>() });
            Set("badChecklist", true);   // stops Save: no files
            Set("pbFile", new PbFile(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")), json => null, best => ""));

            Type srcType = Type.GetType("BPChecklist.SpeedrunComClient, Assembly-CSharp", true);
            Component src = host.AddComponent(srcType);
            srcType.GetProperty("Settings").SetValue(src, settings, null);
            srcType.GetProperty("Result").SetValue(src, new SrcResult(), null);
            Set("src", src);

            Set("stopWatcher", host.AddComponent(Type.GetType("BPChecklist.RegionWatcher, Assembly-CSharp", true)));
            Set("igt", host.AddComponent(Type.GetType("BPChecklist.IgtReader, Assembly-CSharp", true)));
            Call("BuildHeader", host.transform);

            var def = JsonUtility.FromJson<ChecklistDefinition>(File.ReadAllText(Path.Combine(Application.dataPath, "Resources/default_checklist.json")));
            var states = (Dictionary<string, ItemState>)Get("states");
            var order = (List<string>)Get("order");
            foreach (var sec in def.sections)
                foreach (var item in sec.items) { states[item.id] = new ItemState { id = item.id }; order.Add(item.id); }
            Set("def", def);
            Call("BuildUI");
            Call("RefreshAll");
        }

        [TearDown]
        public void TearDown() { UnityEngine.Object.DestroyImmediate(host); }

        Dictionary<string, ItemState> States { get { return (Dictionary<string, ItemState>)Get("states"); } }

        void Tick(string id, bool done)
        {
            States[id].done = done;
            Call("RefreshAll");
        }

        bool RowShown(string id)
        {
            object row = ((IDictionary)Get("rows"))[id];
            var rect = (RectTransform)row.GetType().GetField("rect").GetValue(row);
            return rect.gameObject.activeInHierarchy;
        }

        // the "done/total" shown on the header of the section that holds the row
        string SectionCount(string id)
        {
            foreach (object sv in (IEnumerable)Get("sections"))
            {
                var ids = (List<string>)sv.GetType().GetField("ids").GetValue(sv);
                if (!ids.Contains(id)) continue;
                return ((Text)sv.GetType().GetField("headerRight").GetValue(sv)).text;
            }
            return null;
        }

        string Progress { get { return ((Text)Get("progressText")).text; } }

        [Test]
        public void The_Red_Box_Row_Is_Shown_Before_The_Treasure_Trove_Is_Added()
        {
            Assert.IsTrue(RowShown(RedBox));
        }

        [Test]
        public void The_Red_Box_Row_Goes_When_The_Treasure_Trove_Is_Added()
        {
            Tick(Trove, true);

            Assert.IsFalse(RowShown(RedBox));
        }

        [Test]
        public void The_Red_Box_Row_Comes_Back_If_The_Treasure_Trove_Is_Unticked()
        {
            Tick(Trove, true);
            Tick(Trove, false);

            Assert.IsTrue(RowShown(RedBox));
        }

        [Test]
        public void The_Red_Box_Row_Goes_Also_When_It_Was_Ticked()
        {
            Tick(RedBox, true);
            Tick(Trove, true);

            Assert.IsFalse(RowShown(RedBox));
        }

        [Test]
        public void A_Hidden_Red_Box_Is_Not_Counted_In_Its_Section_Or_In_The_Progress()
        {
            string section = SectionCount(RedBox), progress = Progress;
            int sectionTotal = int.Parse(section.Split('/')[1]);
            int total = int.Parse(progress.Substring(progress.IndexOf('/') + 1, progress.IndexOf(' ') - progress.IndexOf('/') - 1));

            Tick(Trove, true);

            Assert.AreEqual("0/" + (sectionTotal - 1), SectionCount(RedBox));
            Assert.AreEqual("1/" + (total - 1), Progress.Substring(0, Progress.IndexOf(' ')));   // only the floorplan is ticked
        }

        [Test]
        public void A_Hidden_Red_Box_Is_Never_The_Step_To_Do_Next()
        {
            foreach (var id in (List<string>)Get("order")) States[id].done = id != RedBox && id != Trove;
            Call("RefreshAll");
            Assert.IsNotNull(Get("currentId"));          // the Red Box and the floorplan are left

            Tick(Trove, true);                           // only the Red Box is left, and it is hidden

            Assert.IsNull(Get("currentId"));
        }

        object Get(string field) { return appType.GetField(field, Hidden).GetValue(app); }

        void Set(string field, object value) { appType.GetField(field, Hidden).SetValue(app, value); }

        void Call(string method, params object[] args) { appType.GetMethod(method, Hidden).Invoke(app, args); }
    }
}
