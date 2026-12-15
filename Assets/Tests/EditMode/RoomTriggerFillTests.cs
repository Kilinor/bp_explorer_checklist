using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace BPChecklist.Tests
{
    /// <summary>A checklist.json copied by an earlier version still gets the "All drafted", microchip and cart rules.</summary>
    public class RoomTriggerFillTests
    {
        static ChecklistDefinition BuiltIn()
        {
            return JsonUtility.FromJson<ChecklistDefinition>(Resources.Load<TextAsset>("default_checklist").text);
        }

        static ChecklistItem Item(ChecklistDefinition definition, string id)
        {
            return definition.sections.SelectMany(section => section.items).Single(item => item.id == id);
        }

        static ChecklistDefinition Definition(params ChecklistItem[] items)
        {
            var section = new ChecklistSection { title = "Rooms" };
            section.items.AddRange(items);
            var definition = new ChecklistDefinition();
            definition.sections.Add(section);
            return definition;
        }

        // ChecklistApp is in Assembly-CSharp, which this assembly can't reference, so it is driven by reflection
        static void FillOnLoad(ChecklistDefinition definition)
        {
            var appType = Type.GetType("BPChecklist.ChecklistApp, Assembly-CSharp", true);
            var host = new GameObject("RoomTriggerFillTests");
            try
            {
                var app = host.AddComponent(appType);
                appType.GetField("def", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(app, definition);

                appType.GetMethod("FillRoomTriggers", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(app, null);
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }

        [Test]
        public void An_Older_Checklist_Gets_Every_Colour_Rule_When_Loaded()
        {
            var old = BuiltIn();
            foreach (var section in old.sections) section.items.RemoveAll(item => item.id == "rooms_black");
            foreach (var item in Colours(old)) item.trigger = "";

            FillOnLoad(old);

            var builtIn = BuiltIn();
            CollectionAssert.AreEqual(Colours(builtIn).Select(item => item.id), Colours(old).Select(item => item.id));
            Assert.AreEqual(8, Colours(old).Count);
            foreach (var item in Colours(old)) Assert.AreEqual(Item(builtIn, item.id).trigger, item.trigger, item.id);
        }

        [TestCase("event:Classroom_Added")]
        [TestCase(null)]
        public void An_Older_Checklist_Gets_The_Classroom_Draft_Rule_When_Loaded(string earlier)
        {
            var old = BuiltIn();
            Item(old, "add_classroom").trigger = earlier;

            FillOnLoad(old);

            Assert.AreEqual("event:Classroom_Added || room:Classroom", Item(old, "add_classroom").trigger);
        }

        [Test]
        public void A_Classroom_Trigger_Written_In_The_File_Is_Kept()
        {
            var definition = Definition(new ChecklistItem { id = "add_classroom", trigger = "room:Classroom>=2" });

            definition.FillRoomTriggers(BuiltIn());

            Assert.AreEqual("room:Classroom>=2", definition.sections[0].items[0].trigger);
        }

        static System.Collections.Generic.List<ChecklistItem> Colours(ChecklistDefinition definition)
        {
            return definition.sections.SelectMany(section => section.items).Where(item => item.id.StartsWith("rooms_")).ToList();
        }

        [Test]
        public void The_Black_Box_Joins_The_Line_Of_Red_Only_Once()
        {
            var definition = Definition(new ChecklistItem { id = "rooms_red", group = "Done" });

            definition.FillRoomTriggers(BuiltIn());
            definition.FillRoomTriggers(BuiltIn());

            var items = definition.sections[0].items;
            CollectionAssert.AreEqual(new[] { "rooms_red", "rooms_black" }, items.Select(item => item.id));
            Assert.AreEqual("Done", items[1].group);
        }

        // progress.json knows an item without an id by its position, which the added box must not change
        [Test]
        public void Adding_The_Black_Box_Keeps_The_Ids_Made_From_Positions()
        {
            var definition = Definition(new ChecklistItem { id = "rooms_red" }, new ChecklistItem(),
                new ChecklistItem { id = "rooms_red" });

            definition.MakeIdsUnique();
            definition.FillRoomTriggers(BuiltIn());

            CollectionAssert.AreEqual(new[] { "rooms_red", "rooms_black", "s0_i1", "s0_i2" },
                definition.sections[0].items.Select(item => item.id));
        }

        [Test]
        public void A_Trigger_Written_In_The_File_Is_Kept()
        {
            var definition = Definition(new ChecklistItem { id = "rooms_blue", trigger = "room:Den" });

            definition.FillRoomTriggers(BuiltIn());

            Assert.AreEqual("room:Den", definition.sections[0].items[0].trigger);
        }

        [Test]
        public void An_Older_Checklist_Gets_The_Microchip_And_Cart_Rules_When_Loaded()
        {
            var old = BuiltIn();
            Item(old, "req_chip_bridge").trigger = null;
            Item(old, "req_chip_vase").trigger = null;
            Item(old, "req_tomb_cart").trigger = null;

            FillOnLoad(old);

            Assert.AreEqual("field:Microchip 1 Location", Item(old, "req_chip_bridge").trigger);
            Assert.AreEqual("field:Vase2Break", Item(old, "req_chip_vase").trigger);
            Assert.AreEqual("field:MineCart>=0.45", Item(old, "req_tomb_cart").trigger);
        }

        [TestCase("req_chip_bridge", "field:Microchip 2 Location")]
        [TestCase("req_chip_vase", "field:Vase1Break")]
        [TestCase("req_tomb_cart", "field:MineCart>=1")]
        public void A_Microchip_Or_Cart_Trigger_Written_In_The_File_Is_Kept(string id, string written)
        {
            var definition = Definition(new ChecklistItem { id = id, trigger = written });

            definition.FillRoomTriggers(BuiltIn());

            Assert.AreEqual(written, definition.sections[0].items[0].trigger);
        }

        [TestCase("field:MineCart>0")]
        [TestCase("field:MineCart>0.34")]
        public void An_Older_Checklist_With_An_Earlier_Cart_Rule_Gets_The_New_One_When_Loaded(string earlier)
        {
            var old = BuiltIn();
            Item(old, "req_tomb_cart").trigger = earlier;

            FillOnLoad(old);

            Assert.AreEqual("field:MineCart>=0.45", Item(old, "req_tomb_cart").trigger);
        }

        [TestCase("field:MineCart>=0.34")]
        [TestCase("field:MineCart>0.5")]
        [TestCase("field:MineCart>1")]
        public void A_Cart_Limit_Written_In_The_File_Is_Kept(string written)
        {
            var definition = Definition(new ChecklistItem { id = "req_tomb_cart", trigger = written });

            definition.FillRoomTriggers(BuiltIn());

            Assert.AreEqual(written, definition.sections[0].items[0].trigger);
        }

        const string MonkNote = "Blessing of the Monk (77, *61, 45, 29, 13)";

        [Test]
        public void The_Studio_Group_Is_Named_With_The_Monk_Note_Under_It()
        {
            var builtIn = BuiltIn();
            var studio = builtIn.sections.SelectMany(section => section.items).Where(item => item.id.StartsWith("add_")).ToList();
            Assert.AreEqual(8, studio.Count);
            Assert.IsTrue(studio.All(item => item.group == "Studio Additions"));
            Assert.AreEqual(MonkNote, studio[0].groupNote);
        }

        [Test]
        public void An_Older_Studio_Group_Gets_The_New_Name_And_The_Note()
        {
            var definition = Definition(
                new ChecklistItem { id = "add_dovecote", group = "Studio additions" },
                new ChecklistItem { id = "add_kennel", group = "Studio additions" });

            definition.FillRoomTriggers(BuiltIn());

            Assert.IsTrue(definition.sections[0].items.All(item => item.group == "Studio Additions"));
            Assert.AreEqual(MonkNote, definition.sections[0].items[0].groupNote);
            Assert.IsNull(definition.sections[0].items[1].groupNote);
        }

        [Test]
        public void A_Renamed_Studio_Group_Or_Its_Own_Note_Is_Kept()
        {
            var renamed = Definition(new ChecklistItem { id = "add_dovecote", group = "Additions" });
            renamed.FillRoomTriggers(BuiltIn());
            Assert.AreEqual("Additions", renamed.sections[0].items[0].group);
            Assert.IsNull(renamed.sections[0].items[0].groupNote);

            var ownNote = Definition(
                new ChecklistItem { id = "add_dovecote", group = "Studio additions" },
                new ChecklistItem { id = "add_kennel", group = "Studio additions", groupNote = "my note" });
            ownNote.FillRoomTriggers(BuiltIn());
            Assert.IsNull(ownNote.sections[0].items[0].groupNote);
            Assert.AreEqual("my note", ownNote.sections[0].items[1].groupNote);
        }

        [Test]
        public void Other_Items_Without_A_Trigger_Are_Left_Alone()
        {
            var definition = Definition(new ChecklistItem { id = "room46" }, new ChecklistItem { id = "rooms_mine" },
                new ChecklistItem(), null);

            definition.FillRoomTriggers(BuiltIn());

            Assert.IsTrue(definition.sections[0].items.Where(item => item != null).All(item => string.IsNullOrEmpty(item.trigger)));
        }
    }
}
