namespace BPChecklist
{
    /// <summary>
    /// The Start / Pause / Resume button. A finished run stays finished until Reset: resuming it would drop the finish.
    /// </summary>
    public static class StartButton
    {
        public static bool Enabled(ProgressData progress) { return !progress.finished; }

        public static string Label(ProgressData progress, bool running)
        {
            if (progress.finished) return "Finished";
            if (running) return "Pause";
            return progress.elapsed > 0.01f ? "Resume" : "Start";
        }
    }
}
