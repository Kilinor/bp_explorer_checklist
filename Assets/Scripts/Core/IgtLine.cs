namespace BPChecklist
{
    /// <summary>
    /// The IGT line under the big timer. It shows the game's own time, so it must not show the app's frame-time
    /// clock: a run started by hand (or by the step-counter watcher) counts frame time, not IGT.
    /// </summary>
    public static class IgtLine
    {
        public const string None = "IGT  --";

        /// <summary>`igtDriven`: this run was started by IGT, so `elapsed` follows the game's timer.</summary>
        public static string Text(bool igtDriven, string elapsed) { return igtDriven ? "IGT " + elapsed : None; }
    }
}
