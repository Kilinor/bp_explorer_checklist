using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace BPChecklist.Tests
{
    /// <summary>A checklist.json copied by an earlier version still gets the "All drafted" rules.</summary>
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
        [Test]
        public void An_Older_Checklist_Gets_Every_Colour_Rule_When_Loaded()
        {
            var old = BuiltIn();
            var colours = old.sections.SelectMany(section => section.items).Where(item => item.id.StartsWith("rooms_")).ToList();
            foreach (var item in colours) item.trigger = "";
            var appType = Type.GetType("BPChecklist.ChecklistApp, Assembly-CSharp", true);
            var host = new GameObject("RoomTriggerFillTests");
            try
            {
                var app = host.AddComponent(appType);
                appType.GetField("def", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(app, old);

                appType.GetMethod("FillRoomTriggers", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(app, null);
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }

            var builtIn = BuiltIn();
            Assert.AreEqual(7, colours.Count);
            foreach (var item in colours) Assert.AreEqual(Item(builtIn, item.id).trigger, item.trigger, item.id);
        }

        [Test]
        public void A_Trigger_Written_In_The_File_Is_Kept()
        {
            var definition = Definition(new ChecklistItem { id = "rooms_blue", trigger = "room:Den" });

            definition.FillRoomTriggers(BuiltIn());

            Assert.AreEqual("room:Den", definition.sections[0].items[0].trigger);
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
