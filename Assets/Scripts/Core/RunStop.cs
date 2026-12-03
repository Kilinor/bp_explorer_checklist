using System;

namespace BPChecklist
{
    /// <summary>Rules for ending a run when the trophy is seen.</summary>
    public static class RunStop
    {
        /// <summary>
        /// A running run ends, and so does a paused one: the stop watcher fires only once, so the finish would be lost.
        /// </summary>
        public static bool Accepts(bool running, bool finished, float elapsed)
        {
            return running || (!finished && elapsed > 0.01f);
        }

        /// <summary>
        /// How much of the back-date the clock was running for, when it was paused `pausedSeconds` before the sighting.
        /// </summary>
        public static double ClockBackdate(double backdateSeconds, double pausedSeconds)
        {
            return Math.Max(0.0, backdateSeconds - pausedSeconds);
        }
    }
}
