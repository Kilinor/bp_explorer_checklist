using System;

namespace BPChecklist
{
    /// <summary>
    /// Rows the checklist hides once another row is ticked. A hidden row is left out of the counts and is never the
    /// step to do next; its tick, if any, stays in progress.json, so unticking the other row brings it back.
    /// </summary>
    public static class RowVisibility
    {
        public const string RedBoxId = "req_redbox";
        public const string TreasureTroveId = "fp_treasure";

        /// <summary>
        /// Whether the row with this id is hidden. <paramref name="isDone"/> says whether a row is ticked. The Red Box
        /// is not needed once the Treasure Trove floorplan has been added.
        /// </summary>
        public static bool IsHidden(string id, Func<string, bool> isDone)
        {
            return id == RedBoxId && isDone(TreasureTroveId);
        }
    }
}
