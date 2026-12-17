using System;
using System.Collections.Generic;
using System.Globalization;

namespace BPChecklist
{
    /// <summary>
    /// The "Monk Drafting Studio" entry under Tasks (#154): it is not a step but a note that works out, from the Studio
    /// additions still to add, how many days the Blessing of the Monk needs and what it costs. It has no tick, is not
    /// counted and is never the step to do next. The Studio additions are the rows of the "Studio Additions" group, so
    /// it follows their ticks: the save's, and any made by hand.
    /// </summary>
    public static class MonkStudio
    {
        /// <summary>The id of the row, in default_checklist.json.</summary>
        public const string RowId = "info_monk_studio";

        /// <summary>The group of the rows that are the Studio additions.</summary>
        public const string StudioGroup = "Studio Additions";

        public const string NoLongerRequired = "No longer required";

        // the cost for 1, 2, ... 7 days required; more days than that (a checklist.json with extra Studio rows) cost as 7
        static readonly int[] Costs = { 13, 13, 13, 29, 45, 61, 77 };

        public static bool IsStudioGroup(string group)
        {
            return string.Equals((group ?? "").Trim(), StudioGroup, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>The ids of the Studio additions, in list order.</summary>
        public static List<string> StudioIds(ChecklistDefinition def)
        {
            var ids = new List<string>();
            if (def == null || def.sections == null) return ids;
            foreach (var sec in def.sections)
            {
                if (sec == null || sec.items == null) continue;
                foreach (var item in sec.items)
                    if (item != null && !string.IsNullOrEmpty(item.id) && IsStudioGroup(item.group)) ids.Add(item.id);
            }
            return ids;
        }

        /// <summary>How many of the Studio additions are not done.</summary>
        public static int Remaining(IEnumerable<string> studioIds, Func<string, bool> isDone)
        {
            int remaining = 0;
            if (studioIds != null)
                foreach (string id in studioIds)
                    if (!isDone(id)) remaining++;
            return remaining;
        }

        /// <summary>The row is hidden once every Studio addition is added (also when the checklist has none).</summary>
        public static bool IsShown(int remaining) { return remaining > 0; }

        /// <summary>The days required: the Studio additions left, less the one the Monk adds on the last day.</summary>
        public static int DaysRequired(int remaining) { return remaining - 1; }

        /// <summary>The cost for this many days required (1 or more).</summary>
        public static int Cost(int daysRequired)
        {
            if (daysRequired < 1) return 0;
            return Costs[Math.Min(daysRequired, Costs.Length) - 1];
        }

        /// <summary>
        /// What the row says after its name: "Days Required: 7  Cost: 77", or "No longer required" when no days are
        /// required. Null when the row is hidden.
        /// </summary>
        public static string Detail(int remaining)
        {
            if (!IsShown(remaining)) return null;
            int days = DaysRequired(remaining);
            if (days <= 0) return NoLongerRequired;
            return "Days Required: " + days.ToString(CultureInfo.InvariantCulture)
                + "  Cost: " + Cost(days).ToString(CultureInfo.InvariantCulture);
        }
    }
}
