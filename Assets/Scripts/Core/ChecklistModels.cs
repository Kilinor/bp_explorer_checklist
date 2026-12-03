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
    }

    // ---- Run progress (saved to progress.json) ----

    [Serializable]
    public class ItemState
    {
        public string id;
        public bool done;
        public float time;  // run time (seconds) when the item was completed = its split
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

    [Serializable]
    public class ProgressData
    {
        public float elapsed;   // run time shown on the main timer (IGT when the game's timer drives it)
        public double rta;      // real time (wall clock) since the run started; stops with the trophy
        public bool finished;   // this run ended on the Explorer Trophy
        public bool wasPaused;  // the player paused this run, so it is unofficial and can't become the PB
        public double pbBefore; // the personal best when it finished (0 = there was none), for the result in the header
        public List<ItemState> items = new List<ItemState>();
        public List<string> collapsed = new List<string>(); // titles of collapsed sections
    }
}
