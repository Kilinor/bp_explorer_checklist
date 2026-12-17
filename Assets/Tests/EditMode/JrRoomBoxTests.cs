using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace BPChecklist.Tests
{
    /// <summary>
    /// Jr Explorer's "All drafted" boxes (#150): the run does not draft found floorplans or Drafting Studio rooms, so the
    /// boxes must not wait for them.
    /// </summary>
    public class JrRoomBoxTests
    {
        static readonly string[] Excluded =
        {
            "Conservatory", "Planetarium", "Lost & Found", "Treasure Trove", "Throne Room", "Mechanarium", "Tunnel",
            "Closed Exhibit", "Dovecote", "The Kennel", "Casino", "Clock Tower", "Classroom", "Solarium", "Vestibule",
            "Dormitory"
        };

        static ChecklistDefinition Builtin()
        {
            return JsonUtility.FromJson<ChecklistDefinition>(
                File.ReadAllText(Path.Combine(Application.dataPath, "Resources/default_checklist.json")));
        }

        static List<ChecklistItem> RoomBoxes(ChecklistDefinition def)
        {
            var boxes = new List<ChecklistItem>();
            foreach (var sec in def.sections)
                foreach (var item in sec.items)
                    if (item.id.StartsWith("rooms_")) boxes.Add(item);
            return boxes;
        }

        // a save in which every room named by the boxes is drafted once, except the ones in `undrafted`
        static BPSnapshot SaveWithout(ChecklistDefinition def, ICollection<string> undrafted)
        {
            var snap = new BPSnapshot { slotFound = true };
            foreach (var box in RoomBoxes(def))
                foreach (string part in box.trigger.Split(new[] { "&&" }, System.StringSplitOptions.RemoveEmptyEntries))
                {
                    string room = part.Trim().Substring("room:".Length);
                    if (!undrafted.Contains(room)) snap.rooms[room] = 1;
                }
            return snap;
        }

        [Test]
        public void Explorer_Percent_Still_Needs_Every_Room()
        {
            var def = Builtin();
            var snap = SaveWithout(def, Excluded);
            var shown = RunCategory.VisibleSections(def, RunCategory.ExplorerPercent);
            foreach (var box in RoomBoxes(shown))
            {
                bool needsExcluded = box.trigger.Contains("room:Dovecote") || box.trigger.Contains("room:Conservatory")
                    || box.trigger.Contains("room:Dormitory") || box.trigger.Contains("room:Vestibule")
                    || box.trigger.Contains("room:Casino") || box.trigger.Contains("room:Lost & Found")
                    || box.trigger.Contains("room:Treasure Trove");
                Assert.AreEqual(!needsExcluded, BPTrigger.Evaluate(box.trigger, snap), box.id);
            }
        }

        [Test]
        public void Jr_Explorer_Boxes_Tick_When_Only_The_Excluded_Rooms_Are_Undrafted()
        {
            var def = Builtin();
            var snap = SaveWithout(def, Excluded);
            var boxes = RoomBoxes(RunCategory.VisibleSections(def, RunCategory.JrExplorer));
            Assert.AreEqual(7, boxes.Count);             // Black is hidden in Jr Explorer
            foreach (var box in boxes)
            {
                Assert.AreNotEqual("rooms_black", box.id);
                Assert.IsTrue(BPTrigger.Evaluate(box.trigger, snap), box.id);
            }
        }

        [Test]
        public void Jr_Explorer_Boxes_Still_Need_The_Other_Rooms()
        {
            var def = Builtin();
            foreach (var box in RoomBoxes(RunCategory.VisibleSections(def, RunCategory.JrExplorer)))
            {
                foreach (string part in box.trigger.Split(new[] { "&&" }, System.StringSplitOptions.RemoveEmptyEntries))
                {
                    string room = part.Trim().Substring("room:".Length);
                    var undrafted = new List<string>(Excluded) { room };
                    Assert.IsFalse(BPTrigger.Evaluate(box.trigger, SaveWithout(def, undrafted)), box.id + " without " + room);
                }
            }
        }

        [Test]
        public void Jr_Explorer_Box_Triggers_Name_None_Of_The_Excluded_Rooms()
        {
            foreach (var box in RoomBoxes(RunCategory.VisibleSections(Builtin(), RunCategory.JrExplorer)))
                foreach (string room in Excluded)
                    StringAssert.DoesNotContain("room:" + room + " ", box.trigger + " ", box.id);
        }

        [Test]
        public void The_Checklist_Itself_Is_Not_Changed()
        {
            var def = Builtin();
            string before = JsonUtility.ToJson(def);
            RunCategory.VisibleSections(def, RunCategory.JrExplorer);
            Assert.AreEqual(before, JsonUtility.ToJson(def));
        }

        [TestCase("room:A && room:Dovecote && room:B", "room:A && room:B")]
        [TestCase("room:Dovecote", "")]
        [TestCase("event:X || room:Dovecote", "event:X || room:Dovecote")]
        [TestCase("field:Foo", "field:Foo")]
        [TestCase("", "")]
        public void Only_Excluded_Room_Terms_Are_Dropped(string trigger, string expected)
        {
            Assert.AreEqual(expected, RunCategory.JrRoomTrigger(trigger));
        }
    }
}
