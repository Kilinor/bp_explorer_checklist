using System;

namespace BPChecklist
{
    /// <summary>
    /// Rules for ending a run when the trophy is seen. Pausing invalidates a run on speedrun.com, so a run the player
    /// paused at any point is unofficial.
    /// </summary>
    public static class RunStop
    {
        /// <summary>A start or a reset: the new run has not been paused.</summary>
        public static void NewRun(ProgressData progress) { progress.wasPaused = false; }

        /// <summary>The player used Pause or Resume. It stays set until the next run.</summary>
        public static void PlayerPaused(ProgressData progress) { progress.wasPaused = true; }

        /// <summary>
        /// Marks the run finished. False if it is unofficial: the finish stands, but the PB must be left alone.
        /// `paused`: the clock was stopped when the trophy was seen, with or without a Pause click (a run reloaded
        /// after a restart).
        /// </summary>
        public static bool Finish(ProgressData progress, bool paused)
        {
            if (paused) progress.wasPaused = true;
            progress.finished = true;
            return !progress.wasPaused;
        }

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
