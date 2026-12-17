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
    // The Monk Drafting Studio entry under Tasks (#154). The rules first, then the app: ChecklistApp is in
    // Assembly-CSharp, which this assembly can't reference, so it is driven by reflection (see RedBoxHiddenTests).
    public class MonkStudioTests
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        const string Row = MonkStudio.RowId;

        static ChecklistDefinition DefaultChecklist()
        {
            string path = Path.Combine(Application.dataPath, "Resources/default_checklist.json");
            return JsonUtility.FromJson<ChecklistDefinition>(File.ReadAllText(path));
        }

        static ChecklistItem Find(ChecklistDefinition def, string id)
        {
            foreach (var sec in def.sections)
                foreach (var item in sec.items)
                    if (item.id == id) return item;
            return null;
        }

        // ---- the table

        [TestCase(7, 77)]
        [TestCase(6, 61)]
        [TestCase(5, 45)]
        [TestCase(4, 29)]
        [TestCase(3, 13)]
        [TestCase(2, 13)]
        [TestCase(1, 13)]
        public void The_Cost_Follows_The_Table(int days, int cost)
        {
            Assert.AreEqual(cost, MonkStudio.Cost(days));
        }

        [Test]
        public void More_Days_Than_The_Table_Has_Cost_As_The_Last_Row_And_No_Days_Cost_Nothing()
        {
            Assert.AreEqual(77, MonkStudio.Cost(8));
            Assert.AreEqual(0, MonkStudio.Cost(0));
            Assert.AreEqual(0, MonkStudio.Cost(-1));
        }

        [TestCase(8, "Days Required: 7  Cost: 77")]
        [TestCase(7, "Days Required: 6  Cost: 61")]
        [TestCase(6, "Days Required: 5  Cost: 45")]
        [TestCase(5, "Days Required: 4  Cost: 29")]
        [TestCase(4, "Days Required: 3  Cost: 13")]
        [TestCase(3, "Days Required: 2  Cost: 13")]
        [TestCase(2, "Days Required: 1  Cost: 13")]
        public void The_Days_Are_The_Studio_Additions_Left_Less_One(int remaining, string text)
        {
            Assert.AreEqual(remaining - 1, MonkStudio.DaysRequired(remaining));
            Assert.AreEqual(text, MonkStudio.Detail(remaining));
        }

        [Test]
        public void With_No_Days_Required_It_Says_No_Longer_Required()
        {
            Assert.AreEqual("No longer required", MonkStudio.Detail(1));
        }

        [Test]
        public void With_Every_Studio_Addition_Added_It_Is_Hidden()
        {
            Assert.IsFalse(MonkStudio.IsShown(0));
            Assert.IsNull(MonkStudio.Detail(0));
            Assert.IsTrue(MonkStudio.IsShown(1));
        }

        [Test]
        public void The_Text_Does_Not_Depend_On_The_Culture()
        {
            var old = System.Threading.Thread.CurrentThread.CurrentCulture;
            try
            {
                System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("ar-SA");
                Assert.AreEqual("Days Required: 7  Cost: 77", MonkStudio.Detail(8));
            }
            finally { System.Threading.Thread.CurrentThread.CurrentCulture = old; }
        }

        // ---- what counts as remaining

        [Test]
        public void The_Studio_Additions_Are_The_Eight_Rows_Of_The_Studio_Additions_Group()
        {
            var ids = MonkStudio.StudioIds(DefaultChecklist());

            CollectionAssert.AreEqual(new[]
            {
                "add_dovecote", "add_kennel", "add_casino", "add_clocktower", "add_classroom", "add_solarium", "add_vestibule", "add_dormitory"
            }, ids);
        }

        [Test]
        public void The_Group_Is_Matched_Ignoring_Case_And_Spaces_Around_It()
        {
            Assert.IsTrue(MonkStudio.IsStudioGroup("Studio Additions"));
            Assert.IsTrue(MonkStudio.IsStudioGroup(" studio additions "));
            Assert.IsFalse(MonkStudio.IsStudioGroup("Floorplans"));
            Assert.IsFalse(MonkStudio.IsStudioGroup(null));
        }

        [Test]
        public void Remaining_Counts_The_Rows_That_Are_Not_Done()
        {
            var ids = new List<string> { "a", "b", "c" };

            Assert.AreEqual(3, MonkStudio.Remaining(ids, id => false));
            Assert.AreEqual(1, MonkStudio.Remaining(ids, id => id != "b"));
            Assert.AreEqual(0, MonkStudio.Remaining(ids, id => true));
            Assert.AreEqual(0, MonkStudio.Remaining(null, id => false));
            Assert.AreEqual(0, MonkStudio.Remaining(MonkStudio.StudioIds(null), id => false));
        }

        // ---- the row in the checklist

        [Test]
        public void The_Default_Checklist_Has_The_Row_At_The_End_Of_Tasks_With_No_Tick_Rule()
        {
            var def = DefaultChecklist();
            ChecklistSection tasks = def.sections.Find(s => s.title == "Tasks");
            ChecklistItem row = tasks.items[tasks.items.Count - 1];

            Assert.AreEqual(Row, row.id);
            Assert.AreEqual("Monk Drafting Studio", row.text);
            Assert.IsTrue(string.IsNullOrEmpty(row.trigger));
            Assert.IsTrue(string.IsNullOrEmpty(row.group));
            Assert.AreEqual(1, def.sections.FindAll(s => s.items.Exists(i => i.id == Row)).Count);
        }

        [Test]
        public void An_Older_Checklist_Gets_The_Row_At_The_End_Of_Its_Tasks_Without_Being_Reordered()
        {
            var old = DefaultChecklist();
            ChecklistSection tasks = old.sections.Find(s => s.title == "Tasks");
            tasks.items.RemoveAll(i => i.id == Row);
            var before = new List<string>();
            foreach (var item in tasks.items) before.Add(item.id);

            old.FillRoomTriggers(DefaultChecklist());

            var after = new List<string>();
            foreach (var item in tasks.items) after.Add(item.id);
            before.Add(Row);
            CollectionAssert.AreEqual(before, after);
        }

        [Test]
        public void A_Checklist_That_Has_The_Row_Does_Not_Get_A_Second_One()
        {
            var def = DefaultChecklist();
            int count = def.sections.Find(s => s.title == "Tasks").items.Count;

            def.FillRoomTriggers(DefaultChecklist());

            Assert.AreEqual(count, def.sections.Find(s => s.title == "Tasks").items.Count);
        }

        [Test]
        public void A_Checklist_With_No_Tasks_Section_Gets_Nothing()
        {
            var old = DefaultChecklist();
            old.sections.RemoveAll(s => s.title == "Tasks");

            old.FillRoomTriggers(DefaultChecklist());

            Assert.IsNull(Find(old, Row));
        }

        [Test]
        public void Jr_Explorer_Leaves_The_Row_Out_And_Explorer_Percent_Keeps_It()
        {
            var def = DefaultChecklist();

            Assert.IsTrue(RunCategory.HidesItem("Jr Explorer", Row));
            Assert.IsFalse(RunCategory.HidesItem("Explorer%", Row));
            Assert.IsNull(Find(RunCategory.VisibleSections(def, "Jr Explorer"), Row));
            Assert.IsNotNull(Find(RunCategory.VisibleSections(def, "Explorer%"), Row));
        }

        // ---- the app

        Type appType;
        GameObject host;
        Component app;

        [SetUp]
        public void SetUp()
        {
            appType = Type.GetType("BPChecklist.ChecklistApp, Assembly-CSharp", true);
            host = new GameObject("MonkStudioTests", typeof(RectTransform));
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

            var def = DefaultChecklist();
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

        static readonly string[] Additions =
        {
            "add_dovecote", "add_kennel", "add_casino", "add_clocktower", "add_classroom", "add_solarium", "add_vestibule", "add_dormitory"
        };

        Dictionary<string, ItemState> States { get { return (Dictionary<string, ItemState>)Get("states"); } }

        void Tick(string id, bool done)
        {
            States[id].done = done;
            Call("RefreshAll");
        }

        void TickAdditions(int count)
        {
            for (int i = 0; i < Additions.Length; i++) States[Additions[i]].done = i < count;
            Call("RefreshAll");
        }

        object RowView { get { return ((IDictionary)Get("rows"))[Row]; } }

        string RowText { get { return ((Text)RowView.GetType().GetField("label").GetValue(RowView)).text; } }

        Toggle RowToggle { get { return (Toggle)RowView.GetType().GetField("toggle").GetValue(RowView); } }

        bool RowShown
        {
            get
            {
                var rect = (RectTransform)RowView.GetType().GetField("rect").GetValue(RowView);
                return rect.gameObject.activeInHierarchy;
            }
        }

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

        // #166: the name is a title (bold, 12 pt, in a colour) like the group titles; the detail follows on the same line, smaller, in another
        void AssertRowText(string detail)
        {
            string t = RowText;
            StringAssert.StartsWith("<b><size=12><color=#", t);
            StringAssert.Contains(">Monk Drafting Studio</color></size></b>  <size=11><color=#", t);
            StringAssert.EndsWith(">" + detail + "</color></size>", t);
            StringAssert.DoesNotContain("\n", t);
        }

        string Progress { get { return ((Text)Get("progressText")).text; } }

        [Test]
        public void With_Nothing_Added_The_Row_Says_Seven_Days_And_77()
        {
            Assert.IsTrue(RowShown);
            AssertRowText("Days Required: 7  Cost: 77");
        }

        [TestCase(1, "Days Required: 6  Cost: 61")]
        [TestCase(2, "Days Required: 5  Cost: 45")]
        [TestCase(3, "Days Required: 4  Cost: 29")]
        [TestCase(4, "Days Required: 3  Cost: 13")]
        [TestCase(5, "Days Required: 2  Cost: 13")]
        [TestCase(6, "Days Required: 1  Cost: 13")]
        public void Each_Studio_Addition_Added_Moves_The_Row_Down_The_Table(int added, string text)
        {
            TickAdditions(added);

            Assert.IsTrue(RowShown);
            AssertRowText(text);
        }

        [Test]
        public void With_One_Studio_Addition_Left_The_Row_Says_No_Longer_Required()
        {
            TickAdditions(7);

            Assert.IsTrue(RowShown);
            AssertRowText("No longer required");
        }

        [Test]
        public void With_Every_Studio_Addition_Added_The_Row_Is_Hidden()
        {
            TickAdditions(8);

            Assert.IsFalse(RowShown);
        }

        [Test]
        public void Unticking_A_Studio_Addition_Brings_The_Row_Back()
        {
            TickAdditions(8);
            Tick("add_kennel", false);

            Assert.IsTrue(RowShown);
            AssertRowText("No longer required");
        }

        [Test]
        public void Rows_Outside_The_Studio_Additions_Do_Not_Move_It()
        {
            Tick("fp_conservatory", true);
            Tick("req_tomb_cart", true);
            Tick("room46", true);

            AssertRowText("Days Required: 7  Cost: 77");
        }

        [Test]
        public void The_Row_Has_No_Tick_And_Cannot_Be_Clicked()
        {
            Assert.IsFalse(RowToggle.interactable);
            Assert.IsFalse(RowToggle.graphic.transform.parent.gameObject.activeSelf);   // the box
        }

        [Test]
        public void The_Row_Is_Not_Counted_In_Its_Section_Or_In_The_Progress()
        {
            var def = DefaultChecklist();
            int tasks = def.sections.Find(s => s.title == "Tasks").items.Count - 1;
            int all = 0;
            foreach (var sec in def.sections) all += sec.items.Count;

            Assert.AreEqual("0/" + tasks, SectionCount(Row));
            Assert.AreEqual("0/" + (all - 1), Progress.Substring(0, Progress.IndexOf(' ')));
        }

        [Test]
        public void The_Row_Is_Never_The_Step_To_Do_Next()
        {
            foreach (var id in (List<string>)Get("order")) States[id].done = id != Row;
            Call("RefreshAll");

            Assert.IsNull(Get("currentId"));   // only the note is left
        }

        [Test]
        public void A_Tasks_Section_That_Is_Finished_Is_Shown_As_Finished_With_The_Row_Still_There()
        {
            var def = DefaultChecklist();
            foreach (var item in def.sections.Find(s => s.title == "Tasks").items)
                if (item.id != Row) States[item.id].done = true;
            Call("RefreshAll");

            string count = SectionCount(Row);
            Assert.AreEqual(count.Split('/')[0], count.Split('/')[1]);
            Assert.IsTrue(RowShown);
        }

        [Test]
        public void A_Checklist_With_No_Studio_Rows_Hides_The_Row()
        {
            var def = DefaultChecklist();
            foreach (var sec in def.sections) sec.items.RemoveAll(i => i.id.StartsWith("add_"));
            Set("def", def);
            Call("RefreshAll");

            Assert.IsFalse(RowShown);
        }

        object Get(string field) { return appType.GetField(field, Hidden).GetValue(app); }

        void Set(string field, object value) { appType.GetField(field, Hidden).SetValue(app, value); }

        void Call(string method, params object[] args) { appType.GetMethod(method, Hidden).Invoke(app, args); }
    }
}
