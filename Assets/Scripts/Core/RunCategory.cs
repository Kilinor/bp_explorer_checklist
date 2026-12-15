using System;
using System.Collections.Generic;

namespace BPChecklist
{
    /// <summary>
    /// The run category (Explorer% or Jr Explorer) and the Explorer% sub-category (the "Ruleset" choice on the
    /// speedrun.com board): Glitchless or NMG. They pick the leaderboard that is looked up, the file the best run is
    /// kept in (so one never touches another), the sections and rows the checklist shows and whether the run stops by
    /// itself.
    /// </summary>
    public static class RunCategory
    {
        public const string ExplorerPercent = "Explorer%";
        public const string JrExplorer = "Jr Explorer";
        public const string DefaultCategory = ExplorerPercent;

        /// <summary>The categories, in the order the Settings selector shows them.</summary>
        public static readonly string[] Categories = { ExplorerPercent, JrExplorer };

        /// <summary>Jr Explorer is listed on its own game on speedrun.com, not on Blue Prince's board.</summary>
        public const string ExtensionsGame = "Blue Prince Category Extensions";

        /// <summary>Sections Jr Explorer leaves out (titles; "Unlocks" holds the Floorplans and the Studio additions).</summary>
        static readonly string[] JrHiddenSections = { "Unlocks", "Studio additions", "Floorplans" };

        /// <summary>
        /// Rows Jr Explorer leaves out of the other sections (ids): Blackbridge, the Red Box, both microchips, the
        /// Black rooms and the Explorer's Trophy.
        /// </summary>
        static readonly string[] JrHiddenItems =
        {
            "req_perm_grotto", "req_redbox", "req_chip_bridge", "req_chip_vase", "rooms_black", "fin_trophy"
        };

        /// <summary>The id of the Finish row "Stop timer" (the row the stop watcher ticks).</summary>
        public const string StopItemId = "fin_stop";

        /// <summary>The note on the Stop timer row in Jr Explorer, where nothing stops the run by itself.</summary>
        public const string JrStopNote = "Jr Explorer is finished by hand: tick this yourself when the run is done";

        public const string Glitchless = "Glitchless";
        public const string Nmg = "NMG";
        public const string DefaultSub = Glitchless;

        /// <summary>The choices, in the order the Settings selector shows them.</summary>
        public static readonly string[] SubCategories = { Glitchless, Nmg };

        /// <summary>The name of the subcategory variable on speedrun.com's Explorer% board.</summary>
        public const string RulesetVariable = "Ruleset";

        /// <summary>A saved category that is missing, empty or not one of the choices means Explorer%.</summary>
        public static string NormalizeCategory(string category)
        {
            string wanted = SpeedrunCom.Normalize(category ?? "");
            foreach (string known in Categories)
                if (SpeedrunCom.Normalize(known) == wanted) return known;
            return DefaultCategory;
        }

        public static bool IsJrExplorer(string category) { return NormalizeCategory(category) == JrExplorer; }

        /// <summary>The game looked up on speedrun.com: Jr Explorer's own, or the one in the settings file.</summary>
        public static string LookupGame(string category, string configured)
        {
            return IsJrExplorer(category) ? ExtensionsGame : configured;
        }

        /// <summary>The category looked up on speedrun.com: Jr Explorer, or the one in the settings file.</summary>
        public static string LookupCategory(string category, string configured)
        {
            return IsJrExplorer(category) ? JrExplorer : configured;
        }

        /// <summary>Whether the sub-category (Glitchless / NMG) applies: Jr Explorer has none.</summary>
        public static bool HasSubCategory(string category) { return !IsJrExplorer(category); }

        /// <summary>The stop watcher may run only in Explorer%: Jr Explorer is finished by hand.</summary>
        public static bool AutoStopAllowed(string category) { return !IsJrExplorer(category); }

        /// <summary>Whether the checklist leaves out the section with this title in this category.</summary>
        public static bool HidesSection(string category, string title)
        {
            if (!IsJrExplorer(category)) return false;
            string t = (title ?? "").Trim();
            foreach (string hidden in JrHiddenSections)
                if (string.Equals(hidden, t, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>Whether the checklist leaves out the row with this id in this category.</summary>
        public static bool HidesItem(string category, string id)
        {
            return IsJrExplorer(category) && Array.IndexOf(JrHiddenItems, id) >= 0;
        }

        /// <summary>
        /// The checklist as this category shows it: the same sections and items, less the hidden sections and rows, and
        /// the Stop timer row with its Jr Explorer note. The definition itself is not changed, so choosing Explorer%
        /// again brings them back.
        /// </summary>
        public static ChecklistDefinition VisibleSections(ChecklistDefinition def, string category)
        {
            var view = new ChecklistDefinition { title = def.title };
            view.sections = new List<ChecklistSection>();
            foreach (var sec in def.sections)
            {
                if (sec != null && HidesSection(category, sec.title)) continue;
                view.sections.Add(sec == null ? null : AsShown(sec, category));
            }
            return view;
        }

        /// <summary>The section as is, or in Jr Explorer a copy without the hidden rows.</summary>
        static ChecklistSection AsShown(ChecklistSection sec, string category)
        {
            if (!IsJrExplorer(category) || sec.items == null) return sec;
            var items = new List<ChecklistItem>();
            foreach (var item in sec.items)
            {
                if (item != null && HidesItem(category, item.id)) continue;
                items.Add(item != null && item.id == StopItemId ? WithStopNote(item) : item);
            }
            return new ChecklistSection { title = sec.title, collapseOnStart = sec.collapseOnStart, items = items };
        }

        /// <summary>A copy of the Stop timer row that says it is finished by hand.</summary>
        static ChecklistItem WithStopNote(ChecklistItem item)
        {
            return new ChecklistItem
            {
                id = item.id,
                text = item.text,
                note = JrStopNote,
                group = item.group,
                groupNote = item.groupNote,
                count = item.count,
                trigger = item.trigger
            };
        }

        /// <summary>A saved value that is missing, empty or not one of the choices means the default.</summary>
        public static string NormalizeSub(string sub)
        {
            foreach (string known in SubCategories)
                if (string.Equals(known, (sub ?? "").Trim(), StringComparison.OrdinalIgnoreCase)) return known;
            return DefaultSub;
        }

        /// <summary>
        /// The file the best run is kept in. pb.json, from before there were sub-categories, stays the default one's.
        /// </summary>
        public static string PbFileName(string sub)
        {
            return NormalizeSub(sub) == DefaultSub ? "pb.json" : "pb_nmg.json";
        }

        /// <summary>The file the best run is kept in for a category: Jr Explorer has its own, whatever the sub-category.</summary>
        public static string PbFileName(string category, string sub)
        {
            return IsJrExplorer(category) ? "pb_jr_explorer.json" : PbFileName(sub);
        }

        /// <summary>"Explorer% (Glitchless)" or "Jr Explorer", for display.</summary>
        public static string Describe(string category, string sub)
        {
            return IsJrExplorer(category) ? JrExplorer : ExplorerPercent + " (" + NormalizeSub(sub) + ")";
        }

        /// <summary>
        /// The subcategory choices for a lookup: "Ruleset=..." first, then the others from the settings file. A Ruleset
        /// written in that file is dropped: the selector decides it.
        /// </summary>
        public static List<string> WithRuleset(IList<string> configured, string sub)
        {
            var list = new List<string> { RulesetVariable + "=" + NormalizeSub(sub) };
            if (configured != null)
                foreach (string choice in configured)
                {
                    if (string.IsNullOrEmpty(choice)) continue;
                    int eq = choice.IndexOf('=');
                    if (eq > 0 && SpeedrunCom.Normalize(choice.Substring(0, eq)) == SpeedrunCom.Normalize(RulesetVariable)) continue;
                    list.Add(choice);
                }
            return list;
        }

        /// <summary>
        /// The category can be changed only before a run has started (or after a Reset): a run in progress, a paused
        /// one and a finished one belong to the category they were started in.
        /// </summary>
        public static bool CanChange(bool running, bool finished, float elapsed)
        {
            return !running && !finished && elapsed <= 0.01f;
        }
    }
}
