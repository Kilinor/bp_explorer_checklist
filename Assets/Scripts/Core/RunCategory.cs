using System;
using System.Collections.Generic;

namespace BPChecklist
{
    /// <summary>
    /// The Explorer% sub-category (the "Ruleset" choice on the speedrun.com board): Glitchless or NMG. It picks the
    /// leaderboard that is looked up and the file the best run is kept in, so one never touches the other.
    /// </summary>
    public static class RunCategory
    {
        public const string Glitchless = "Glitchless";
        public const string Nmg = "NMG";
        public const string DefaultSub = Glitchless;

        /// <summary>The choices, in the order the Settings selector shows them.</summary>
        public static readonly string[] SubCategories = { Glitchless, Nmg };

        /// <summary>The name of the subcategory variable on speedrun.com's Explorer% board.</summary>
        public const string RulesetVariable = "Ruleset";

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
