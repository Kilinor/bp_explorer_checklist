namespace BPChecklist
{
    /// <summary>
    /// Frame rate for the checklist window: full while it can be seen, a trickle while it is minimised. Only minimised
    /// counts; an unfocused window (the game in front of it) is still on screen and keeps the full rate. The trickle
    /// is not used while the stop watcher is watching (a run in progress with Auto stop on): it samples once per frame
    /// and needs the frames to time the finish.
    /// </summary>
    public class FrameRatePolicy
    {
        public const int Normal = 60;
        public const int Minimised = 5;

        int current = Normal;   // InitWindow sets the normal rate at start

        /// <summary>The rate to use for this window state.</summary>
        public static int For(bool minimised, bool needsFrames)
        {
            return minimised && !needsFrames ? Minimised : Normal;
        }

        /// <summary>True, with the rate to set, only when the rate has to change.</summary>
        public bool Update(bool minimised, bool needsFrames, out int rate)
        {
            rate = For(minimised, needsFrames);
            if (rate == current) return false;
            current = rate;
            return true;
        }
    }
}
