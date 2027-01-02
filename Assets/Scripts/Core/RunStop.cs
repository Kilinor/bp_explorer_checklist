using System;

namespace BPChecklist
{
    /// <summary>
    /// Rules for pausing and ending a run. speedrun.com allows segmented runs: a pause after a section of at least 2 hours
    /// is a break and the run stays official; an earlier one makes it unofficial.
    /// </summary>
    public static class RunStop
    {
        /// <summary>The shortest section (RTA) that a break may end. The last section can be any length.</summary>
        public const double SectionSeconds = 2 * 60 * 60;

        /// <summary>A start or a reset: the new run is official and has had no break.</summary>
        public static void NewRun(ProgressData progress)
        {
            progress.wasPaused = false;
            progress.onBreak = false;
            progress.breaks = 0;
            progress.sectionStart = 0;
        }

        /// <summary>A pause with `rta` on the clock counts as a break.</summary>
        public static bool CanBreak(ProgressData progress, double rta) { return rta - progress.sectionStart >= SectionSeconds; }

        /// <summary>A pause now would turn an official run unofficial, so it takes a second tap.</summary>
        public static bool NeedsConfirm(ProgressData progress, double rta) { return !progress.wasPaused && !CanBreak(progress, rta); }

        /// <summary>The clock stopped at progress.rta: a break, or the run is unofficial.</summary>
        public static void Pause(ProgressData progress)
        {
            if (!CanBreak(progress, progress.rta)) { progress.wasPaused = true; return; }
            progress.breaks++;
            progress.sectionStart = progress.rta;
            progress.onBreak = true;
        }

        /// <summary>
        /// Resume. A clock that stopped without a Pause (the app closed or crashed) gets the same test now, on the last
        /// saved time.
        /// </summary>
        public static void Resume(ProgressData progress)
        {
            if (!progress.onBreak && !progress.wasPaused) Pause(progress);
            progress.onBreak = false;
        }

        /// <summary>The header's note on a finished official run that took breaks, else "".</summary>
        public static string SegmentedLabel(ProgressData progress)
        {
            if (!progress.finished || progress.wasPaused || progress.breaks <= 0) return "";
            return "Segmented (" + progress.breaks + (progress.breaks == 1 ? " break)" : " breaks)");
        }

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
