using System;
using System.Collections.Generic;

namespace BPChecklist
{
    // ---- Checklist definition (loaded from checklist.json) ----

    [Serializable]
    public class ChecklistItem
    {
        public string id;      // unique, stable key used for saving progress
        public string text;    // what to do (short label when used inside a group)
        public string note;    // optional small grey subtitle (plain rows only)
        public string group;   // consecutive items with the same group share one line: "Chess: [ ] Knight [ ] King"
        public string groupNote; // optional grey line under the group's name (the first one set in the group is shown)
        public int count;      // > 0 makes a counter inside a group: click to add one, e.g. "Outer 3/8"
        public string trigger; // optional auto-check rule, e.g. "event:Dovecote_Added" (see BPTrigger)
    }

    [Serializable]
    public class ChecklistSection
    {
        public string title;
        public bool collapseOnStart; // collapse this section automatically when the run starts
        public List<ChecklistItem> items = new List<ChecklistItem>();
    }

    [Serializable]
    public class ChecklistDefinition
    {
        public string title;
        public List<ChecklistSection> sections = new List<ChecklistSection>();

        /// <summary>
        /// False for a definition with no items, i.e. one that failed to load: progress.json must not be saved
        /// against it, or every tick would be dropped.
        /// </summary>
        public static bool IsUsable(ChecklistDefinition def)
        {
            if (def == null || def.sections == null) return false;
            foreach (var sec in def.sections)
                if (sec != null && sec.items != null && sec.items.Count > 0) return true;
            return false;
        }

        /// <summary>
        /// Gives an item with no id, or one already used, an id made from its position in the file: progress.json is
        /// keyed on it, so this runs before any box is added.
        /// </summary>
        public void MakeIdsUnique()
        {
            var seen = new HashSet<string>();
            for (int si = 0; si < sections.Count; si++)
            {
                var sec = sections[si];
                if (sec == null || sec.items == null) continue;
                for (int ii = 0; ii < sec.items.Count; ii++)
                {
                    var item = sec.items[ii];
                    if (item == null) continue;
                    if (string.IsNullOrEmpty(item.id) || !seen.Add(item.id))
                    {
                        item.id = "s" + si + "_i" + ii;
                        seen.Add(item.id);
                    }
                }
            }
        }

        /// <summary>
        /// Gives the "All drafted" boxes (ids "rooms_...") that have no trigger the built-in one: a checklist.json
        /// copied by an earlier version has none on the colours, and no Black box, which goes in after Red. The microchip
        /// boxes (ids "req_chip_...") and the Tomb's cart box get their built-in triggers the same way. A trigger written
        /// in the file is kept.
        /// </summary>
        public void FillRoomTriggers(ChecklistDefinition builtIn)
        {
            if (sections == null || builtIn == null || builtIn.sections == null) return;
            var rules = new Dictionary<string, string>();
            ChecklistItem black = null;
            foreach (var sec in builtIn.sections)
                foreach (var item in sec.items)
                {
                    if (item.id.StartsWith("rooms_", StringComparison.Ordinal)
                        || item.id.StartsWith("req_chip_", StringComparison.Ordinal)
                        || item.id == "req_tomb_cart")
                        rules[item.id] = item.trigger;
                    if (item.id == "rooms_black") black = item;
                }

            foreach (var sec in sections)
            {
                if (sec == null || sec.items == null) continue;
                foreach (var item in sec.items)
                {
                    string rule;
                    if (item != null && !string.IsNullOrEmpty(item.id) && string.IsNullOrWhiteSpace(item.trigger)
                        && rules.TryGetValue(item.id, out rule)) item.trigger = rule;
                }
            }

            if (black != null) AddAfter("rooms_red", black);
            UpdateStudioGroup(builtIn);
            UpdateClassroomTrigger(builtIn);
            UpdateCartTrigger(builtIn);
            AddMonkRow(builtIn);
        }

        // a checklist.json copied before the Monk Drafting Studio entry (#154) gets it at the end of its Tasks section;
        // does nothing if the file already has the row or has no Tasks section
        void AddMonkRow(ChecklistDefinition builtIn)
        {
            ChecklistItem row = builtIn.Find(MonkStudio.RowId);
            if (row == null || Find(MonkStudio.RowId) != null) return;
            foreach (var sec in sections)
            {
                if (sec == null || sec.items == null || !string.Equals((sec.title ?? "").Trim(), "Tasks", StringComparison.OrdinalIgnoreCase)) continue;
                sec.items.Add(new ChecklistItem { id = row.id, text = row.text });
                return;
            }
        }

        // the cart rule was "field:MineCart>0" first, then "field:MineCart>0.34": both set the line too low (#118, #130)
        void UpdateCartTrigger(ChecklistDefinition builtIn)
        {
            ChecklistItem box = Find("req_tomb_cart"), current = builtIn.Find("req_tomb_cart");
            if (box == null || current == null) return;
            if (box.trigger == "field:MineCart>0" || box.trigger == "field:MineCart>0.34") box.trigger = current.trigger;
        }

        // the Studio additions line became "Studio Additions" with the Blessing of the Monk under it (#140): a checklist.json
        // copied earlier gets both, unless the group was renamed in the file or already has a note
        void UpdateStudioGroup(ChecklistDefinition builtIn)
        {
            ChecklistItem first = builtIn.Find("add_dovecote");
            if (first == null || string.IsNullOrEmpty(first.group)) return;
            bool noteSet = false;
            ChecklistItem firstOld = null;
            foreach (var sec in sections)
            {
                if (sec == null || sec.items == null) continue;
                foreach (var item in sec.items)
                {
                    if (item == null || item.group != "Studio additions") continue;
                    item.group = first.group;
                    if (firstOld == null) firstOld = item;
                    if (!string.IsNullOrEmpty(item.groupNote)) noteSet = true;
                }
            }
            if (firstOld != null && !noteSet) firstOld.groupNote = first.groupNote;
        }

        // the Classroom box now ticks on a draft too: a checklist.json copied earlier has the old built-in rule
        void UpdateClassroomTrigger(ChecklistDefinition builtIn)
        {
            ChecklistItem box = Find("add_classroom"), current = builtIn.Find("add_classroom");
            if (box == null || current == null) return;
            if (string.IsNullOrWhiteSpace(box.trigger) || box.trigger == "event:Classroom_Added") box.trigger = current.trigger;
        }

        ChecklistItem Find(string id)
        {
            foreach (var sec in sections)
            {
                if (sec == null || sec.items == null) continue;
                foreach (var item in sec.items)
                    if (item != null && item.id == id) return item;
            }
            return null;
        }

        // does nothing if the file already has the box, or has no box to put it after
        void AddAfter(string id, ChecklistItem box)
        {
            ChecklistSection section = null;
            int index = -1;
            foreach (var sec in sections)
            {
                if (sec == null || sec.items == null) continue;
                for (int i = 0; i < sec.items.Count; i++)
                {
                    if (sec.items[i] == null) continue;
                    if (sec.items[i].id == box.id) return;
                    if (sec.items[i].id == id) { section = sec; index = i; }
                }
            }
            if (section == null) return;
            box.group = section.items[index].group; // same line, also if the player renamed the group
            section.items.Insert(index + 1, box);
        }
    }

    // ---- Run progress (saved to progress.json) ----

    [Serializable]
    public class ItemState
    {
        public string id;
        public bool done;
        public float time;  // run time (seconds) when the item was completed = its split; <= 0 = no split
        public int count;   // counter items only
    }

    /// <summary>Best finished run (RTA at the Explorer Trophy). Kept in pb.json, separate from the run, so resets keep it.</summary>
    [Serializable]
    public class PersonalBest
    {
        public double rta;
        public double igt;
        public string date;
    }

    /// <summary>What the save showed of a row that was unticked by hand, when it was last read (#169).</summary>
    [Serializable]
    public class UntickedFacts
    {
        public string id;
        public List<string> parts = new List<string>(); // the parts of its trigger that held then
    }

    [Serializable]
    public class ProgressData
    {
        public float elapsed;   // run time shown on the main timer (IGT when the game's timer drives it)
        public double rta;      // real time (wall clock) since the run started; stops with the trophy
        public bool finished;   // this run ended on the Explorer Trophy
        public bool wasPaused;  // unofficial, can't become the PB: paused too early, or finished with the clock stopped
        public int breaks;      // breaks taken (pauses that ended a section of 2 hours or more)
        public double sectionStart; // rta at which the current section started
        public bool onBreak;    // the clock was stopped by such a Pause; false with the clock stopped = the app closed mid-run
        public double pbBefore; // the personal best when it finished (0 = there was none), for the result in the header
        public long resetUtcTicks; // last Reset (DateTime.UtcNow.Ticks): a game save written before it is the old run's
        public List<ItemState> items = new List<ItemState>();
        public List<string> collapsed = new List<string>(); // titles of collapsed sections
        public List<string> unticked = new List<string>();  // ids unticked by hand: the game save must not tick them again
        public List<UntickedFacts> untickedFacts = new List<UntickedFacts>(); // per unticked id: a fact the save shows later that is not here ticks it again
        public string mineCart;                             // the last MineCart value the save held: "Cart pulled" follows its rule only when this changes

        /// <summary>The parts the save showed for this unticked row when last read; null when nothing was recorded (an older file).</summary>
        public List<string> FactsFor(string id)
        {
            if (untickedFacts == null) return null;
            foreach (var f in untickedFacts) if (f != null && f.id == id) return f.parts ?? new List<string>();
            return null;
        }

        /// <summary>Records them; true when that changed what is kept.</summary>
        public bool SetFacts(string id, List<string> parts)
        {
            if (untickedFacts == null) untickedFacts = new List<UntickedFacts>();
            foreach (var f in untickedFacts)
            {
                if (f == null || f.id != id) continue;
                if (f.parts != null && f.parts.Count == parts.Count && parts.TrueForAll(f.parts.Contains)) return false;
                f.parts = new List<string>(parts);
                return true;
            }
            untickedFacts.Add(new UntickedFacts { id = id, parts = new List<string>(parts) });
            return true;
        }

        public void DropFacts(string id)
        {
            if (untickedFacts != null) untickedFacts.RemoveAll(f => f == null || f.id == id);
        }

        /// <summary>Keeps facts only for the ids that are still unticked.</summary>
        public void PruneFacts()
        {
            if (untickedFacts == null) return;
            untickedFacts.RemoveAll(f => f == null || unticked == null || !unticked.Contains(f.id));
        }

        /// <summary>
        /// Notes the number the save holds now. True only when it differs from the one seen last: the first number ever
        /// seen is not a change, so a box ticked before this was kept is left as it stands.
        /// </summary>
        public bool MineCartMoved(string raw)
        {
            bool moved = !string.IsNullOrEmpty(mineCart) && mineCart != raw; // JsonUtility saves a missing text as ""
            mineCart = raw;
            return moved;
        }

        /// <summary>
        /// Sets `items` to the checklist's states in its order, followed by the saved ones it has no id for: a misspelt
        /// key in checklist.json must not erase their ticks at the next save.
        /// </summary>
        public void ListItems(IList<string> order, IDictionary<string, ItemState> states)
        {
            var list = new List<ItemState>();
            foreach (var id in order) list.Add(states[id]);
            if (items != null)
                foreach (var s in items)
                    if (s != null && !string.IsNullOrEmpty(s.id) && !states.ContainsKey(s.id)) list.Add(s);
            items = list;
        }

        /// <summary>A reset ends the run, also for the saved items the checklist has no id for.</summary>
        public void DropUnlisted(IDictionary<string, ItemState> states)
        {
            items.RemoveAll(s => !states.ContainsKey(s.id));
        }
    }
}
