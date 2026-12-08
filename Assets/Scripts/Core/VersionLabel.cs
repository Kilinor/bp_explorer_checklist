namespace BPChecklist
{
    /// <summary>The version label in Settings, e.g. "v1.1.0 (b5b2704)".</summary>
    public static class VersionLabel
    {
        /// <summary>The file in a built app's StreamingAssets that holds the commit it was built from.</summary>
        public const string CommitFile = "build_commit.txt";

        public static string Format(string version, string commit)
        {
            commit = (commit ?? "").Trim();
            return commit.Length == 0 ? "v" + version : "v" + version + " (" + commit + ")";
        }
    }
}
