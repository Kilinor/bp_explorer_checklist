using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

namespace BPChecklist.Tests
{
    /// <summary>
    /// A real save from the Steam game (version 1.1.10.29, copied 2026-12-08), read the way the app reads it.
    /// Slot 3 ("BluePrint3") is a new game started as an early-game reference; the other slots are long-running ones.
    /// The expected values were cross-checked against a separate parse of the decrypted file.
    /// It lives under Assets/Tests, outside Resources and StreamingAssets, so no build includes it.
    /// </summary>
    public class RealSaveTests
    {
        const string FixturePath = "Tests/EditMode/Fixtures/MtHollyBlueprint-2026-12-08.es3";

        static string plain;
        static readonly Dictionary<string, BPSnapshot> snapshots = new Dictionary<string, BPSnapshot>();

        static BPSnapshot Slot(string slotKey)
        {
            BPSnapshot snap;
            if (snapshots.TryGetValue(slotKey, out snap)) return snap;

            if (plain == null)
            {
                byte[] raw = BPSaveReader.ReadAllShared(Path.Combine(Application.dataPath, FixturePath));
                plain = BPSaveReader.Decrypt(raw, BPSaveReader.DefaultPassword);
            }
            snap = BPSaveReader.Parse(plain, slotKey, DateTime.UtcNow);
            snapshots[slotKey] = snap;
            return snap;
        }

        static List<ChecklistItem> DefaultTriggerItems()
        {
            string json = File.ReadAllText(Path.Combine(Application.dataPath, "Resources/default_checklist.json"));
            return JsonUtility.FromJson<ChecklistDefinition>(json).sections
                .SelectMany(section => section.items)
                .Where(item => !string.IsNullOrEmpty(item.trigger))
                .ToList();
        }

        [TestCase("BluePrint", 187, 110, 4595, 134)]
        [TestCase("BluePrint2", 14, 69, 280, 10)]
        [TestCase("BluePrint3", 1, 3, 3, 0)]
        [TestCase("BluePrint4", 10, 44, 128, 7)]
        public void Slot_Has_Its_Day_And_Room_Records(string slotKey, int day, int roomsDrafted, int drafts, int parlorDrafts)
        {
            var snap = Slot(slotKey);

            Assert.IsTrue(snap.slotFound);
            CollectionAssert.AreEquivalent(new[] { "BluePrint", "BluePrint2", "BluePrint3", "BluePrint4" }, snap.slotsInFile);
            Assert.AreEqual(day, snap.day);
            Assert.AreEqual(589, snap.fields.Count);
            Assert.AreEqual(16, snap.arrays.Count);
            Assert.AreEqual(110, snap.rooms.Count);
            Assert.AreEqual(roomsDrafted, snap.rooms.Values.Count(count => count > 0));
            Assert.AreEqual(drafts, snap.rooms.Values.Sum());
            Assert.AreEqual(parlorDrafts, snap.rooms["PARLOR"]);
        }

        [Test]
        public void A_Slot_Not_In_The_File_Is_Empty()
        {
            var snap = Slot("BluePrint5");

            Assert.IsFalse(snap.slotFound);
            Assert.AreEqual(0, snap.day);
            Assert.AreEqual(0, snap.fields.Count);
            Assert.AreEqual(0, snap.rooms.Count);
        }

        // a new game has no room drafted by the player: only the three fixed rooms are on record
        [Test]
        public void Slot_3_Records_Only_The_Fixed_Rooms()
        {
            var snap = Slot("BluePrint3");

            var recorded = snap.rooms.Where(room => room.Value > 0).Select(room => room.Key);

            CollectionAssert.AreEquivalent(new[] { "ENTRANCE HALL", "ANTECHAMBER", "ROOM 46" }, recorded);
        }

        [TestCase("BluePrint", "true", "6", "6", 5)]
        [TestCase("BluePrint2", "false", "13", "0", 0)]
        [TestCase("BluePrint3", "false", "14", "0", 0)]
        [TestCase("BluePrint4", "false", "13", "0", 0)]
        public void Slot_Has_Its_Milestones(string slotKey, string reached, string reservoir, string chess, int room8Drafts)
        {
            var snap = Slot(slotKey);

            Assert.AreEqual(reached, snap.fields["Room 46 Reached"]);
            Assert.AreEqual(reached, snap.fields["Trophy Explorers"]);
            Assert.AreEqual(reservoir, snap.fields["Reservoir Level"]);
            Assert.AreEqual(chess, snap.fields["Chess Power"]);
            Assert.AreEqual(room8Drafts, snap.rooms["ROOM 8"]);
        }

        // slot 1 has everything except the Knight selection: "Chess Power" holds only the piece chosen now (the King)
        [TestCase("BluePrint",
            "req_flame_orch req_flame_gem req_flame_hovel req_flame_school req_chess_king req_perm_gem req_perm_orchard " +
            "req_perm_grotto req_perm_westgate req_tomb_cart req_foundation_drafted req_foundation req_bsmt_hammer req_bsmt_pump " +
            "req_chip_bridge req_chip_vase pool_pump pool_locker pool_sauna fp_conservatory fp_planetarium fp_lostfound fp_treasure fp_throne " +
            "fp_mechanarium fp_tunnel fp_exhibit add_dovecote add_kennel add_casino add_clocktower add_classroom " +
            "add_solarium add_vestibule add_dormitory room46 room8 rooms_blue rooms_green rooms_violet rooms_orange " +
            "rooms_gold rooms_red rooms_black rooms_outer fin_trophy")]
        [TestCase("BluePrint2",
            "req_flame_orch req_flame_gem req_flame_hovel req_flame_school req_perm_gem req_perm_orchard " +
            "req_perm_westgate req_foundation_drafted req_bsmt_pump req_chip_bridge req_chip_vase pool_pump pool_sauna fp_conservatory " +
            "fp_planetarium fp_tunnel fp_exhibit")]
        [TestCase("BluePrint3", "")]
        [TestCase("BluePrint4",
            "req_flame_orch req_flame_gem req_flame_hovel req_flame_school req_perm_gem req_perm_westgate " +
            "req_bsmt_pump req_chip_bridge req_chip_vase pool_pump fp_planetarium")]
        public void Slot_Ticks_These_Default_Checklist_Items(string slotKey, string expectedIds)
        {
            var snap = Slot(slotKey);

            var ticked = DefaultTriggerItems().Where(item => BPTrigger.Evaluate(item.trigger, snap)).Select(item => item.id);

            CollectionAssert.AreEquivalent(expectedIds.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries), ticked);
        }

        // "Slot Zero" is listed in the save's RoomRecords but is not a room: it must not block a total
        [Test]
        public void Slot_1_Has_All_110_Rooms_Drafted()
        {
            var snap = Slot("BluePrint");

            Assert.AreEqual(110, snap.rooms.Count);
            Assert.AreEqual(110, snap.rooms.Values.Count(count => count > 0));
            CollectionAssert.DoesNotContain(snap.rooms.Keys, "Slot Zero");
        }

        [TestCase("rooms_blue", 56)]
        [TestCase("rooms_green", 11)]
        [TestCase("rooms_violet", 10)]
        [TestCase("rooms_orange", 10)]
        [TestCase("rooms_gold", 10)]
        [TestCase("rooms_red", 10)]
        [TestCase("rooms_black", 2)]
        [TestCase("rooms_outer", 8)]
        public void A_Colour_Needs_Every_One_Of_Its_Rooms(string id, int roomCount)
        {
            string trigger = DefaultTriggerItems().Single(item => item.id == id).trigger;
            var parts = trigger.Split(new[] { "&&" }, StringSplitOptions.RemoveEmptyEntries);
            var drafted = new BPSnapshot();
            foreach (string room in Slot("BluePrint").rooms.Keys) drafted.rooms[room] = 1;

            Assert.AreEqual(roomCount, parts.Length);
            Assert.IsTrue(BPTrigger.Evaluate(trigger, drafted));
            foreach (string part in parts)
            {
                string room = drafted.rooms.Keys.Single(name => BPTrigger.Evaluate(part, Only(name)));
                drafted.rooms[room] = 0;
                Assert.IsFalse(BPTrigger.Evaluate(trigger, drafted), "ticked without " + room);
                drafted.rooms[room] = 1;
            }
        }

        static BPSnapshot Only(string room)
        {
            var snap = new BPSnapshot();
            snap.rooms[room] = 1;
            return snap;
        }

        [TestCase("BluePrint", true)]
        [TestCase("BluePrint2", false)]
        [TestCase("BluePrint3", false)]
        [TestCase("BluePrint4", false)]
        public void Black_Ticks_Only_Once_Both_Its_Rooms_Are_Drafted(string slotKey, bool ticks)
        {
            string trigger = DefaultTriggerItems().Single(item => item.id == "rooms_black").trigger;

            Assert.AreEqual(ticks, BPTrigger.Evaluate(trigger, Slot(slotKey)));
        }

        [TestCase("BluePrint", true)]
        [TestCase("BluePrint2", false)]
        [TestCase("BluePrint3", false)]
        [TestCase("BluePrint4", false)]
        public void The_Classroom_Ticks_On_The_Slot_That_Has_It(string slotKey, bool ticks)
        {
            string trigger = DefaultTriggerItems().Single(item => item.id == "add_classroom").trigger;

            Assert.AreEqual(ticks, BPTrigger.Evaluate(trigger, Slot(slotKey)));
        }

        [TestCase("false", 1, true)]
        [TestCase("true", 0, true)]
        [TestCase("false", 0, false)]
        public void The_Classroom_Ticks_Once_Added_Or_Drafted(string added, int drafts, bool ticks)
        {
            string trigger = DefaultTriggerItems().Single(item => item.id == "add_classroom").trigger;
            var snap = new BPSnapshot();
            snap.fields["Classroom Added"] = added;
            snap.rooms["CLASSROOM"] = drafts;

            Assert.AreEqual(ticks, BPTrigger.Evaluate(trigger, snap));
        }

        [TestCase("BluePrint", true)]
        [TestCase("BluePrint2", true)]
        [TestCase("BluePrint3", false)]
        [TestCase("BluePrint4", true)]
        public void The_Vase_Microchip_Ticks_Once_Vase_2_Is_Broken(string slotKey, bool ticks)
        {
            string trigger = DefaultTriggerItems().Single(item => item.id == "req_chip_vase").trigger;

            Assert.AreEqual(ticks, BPTrigger.Evaluate(trigger, Slot(slotKey)));
        }

        // slot 3 is a day 1 slot: "Microchip 3 Location" is already 2 there, so the rule must not read that one
        [TestCase("BluePrint", true)]
        [TestCase("BluePrint2", true)]
        [TestCase("BluePrint3", false)]
        [TestCase("BluePrint4", true)]
        public void The_Bridge_Microchip_Ticks_Once_Microchip_1_Has_A_Location(string slotKey, bool ticks)
        {
            string trigger = DefaultTriggerItems().Single(item => item.id == "req_chip_bridge").trigger;

            Assert.AreEqual(ticks, BPTrigger.Evaluate(trigger, Slot(slotKey)));
        }

        [TestCase("BluePrint", true)]
        [TestCase("BluePrint2", false)]
        [TestCase("BluePrint3", false)]
        [TestCase("BluePrint4", false)]
        public void Cart_Pulled_Ticks_Once_The_Mine_Cart_Has_Moved(string slotKey, bool ticks)
        {
            string trigger = DefaultTriggerItems().Single(item => item.id == "req_tomb_cart").trigger;

            Assert.AreEqual(ticks, BPTrigger.Evaluate(trigger, Slot(slotKey)));
        }

        // a room left out of every rule would let its colour tick early
        [Test]
        public void Every_Room_Is_In_A_Colour_Rule()
        {
            var rules = DefaultTriggerItems().Where(item => item.id.StartsWith("rooms_")).Select(item => item.trigger).ToList();

            var uncovered = Slot("BluePrint").rooms.Keys.Where(room => !rules.Any(rule =>
                rule.Split(new[] { "&&" }, StringSplitOptions.RemoveEmptyEntries)
                    .Any(part => BPTrigger.Evaluate(part, Only(room)))));

            CollectionAssert.IsEmpty(uncovered);
        }

        [Test]
        public void Every_Default_Trigger_And_Built_In_Alias_Names_Something_In_The_Save()
        {
            var snap = Slot("BluePrint");
            var triggers = DefaultTriggerItems().Select(item => item.trigger).Concat(BPTrigger.Aliases.Values).ToList();
            var unknown = new List<string>();

            foreach (string trigger in triggers) AddUnknownParts(trigger, snap, unknown);

            Assert.IsNotEmpty(triggers);
            CollectionAssert.IsEmpty(unknown);
        }

        // a misspelt field or room never ticks and gives no error, so look each name up
        static void AddUnknownParts(string trigger, BPSnapshot snap, List<string> unknown)
        {
            foreach (string part in trigger.Split(new[] { "&&", "||" }, StringSplitOptions.RemoveEmptyEntries))
            {
                var m = Regex.Match(part, @"^\s*(event|field|room)\s*:\s*(.+?)\s*(?:(?:>=|<=|>)\s*\d+(?:\.\d+)?)?\s*$");
                string kind = m.Groups[1].Value, name = m.Groups[2].Value;

                if (kind == "event" && BPTrigger.ResolveEvent(name, snap) != null)
                    AddUnknownParts(BPTrigger.ResolveEvent(name, snap), snap, unknown);
                else if (kind == "field" && snap.fields.ContainsKey(name)) continue;
                else if (kind == "room" && BPTrigger.Evaluate("room:" + name + ">=0", snap)) continue; // true for any known room
                else unknown.Add(part.Trim());
            }
        }
    }
}
