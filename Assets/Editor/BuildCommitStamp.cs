#if UNITY_EDITOR
using System;
using System.Diagnostics;
using System.IO;
using UnityEditor.Build;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace BPChecklist.EditorTools
{
    /// <summary>
    /// Puts the commit being built into the player's StreamingAssets, for the version label in Settings.
    /// Written on every build (empty without git), so a build never keeps an earlier build's commit.
    /// </summary>
    public class BuildCommitStamp : BuildPlayerProcessor
    {
        public override void PrepareForBuild(BuildPlayerContext context)
        {
            string project = Path.GetDirectoryName(Application.dataPath);
            string file = Path.Combine(project, "Library", VersionLabel.CommitFile);
            File.WriteAllText(file, ReadCommit(project));
            context.AddAdditionalPathToStreamingAssets(file, VersionLabel.CommitFile);
        }

        /// <summary>The short commit checked out in the folder, or "" if git can't tell.</summary>
        public static string ReadCommit(string folder)
        {
            try
            {
                var start = new ProcessStartInfo("git", "rev-parse --short=7 HEAD")
                {
                    WorkingDirectory = folder,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using (var git = Process.Start(start))
                {
                    string commit = git.StandardOutput.ReadToEnd();
                    string error = git.StandardError.ReadToEnd();
                    git.WaitForExit();
                    if (git.ExitCode == 0) return commit.Trim();
                    Debug.LogWarning("[BPChecklist] No commit for the version label: " + error.Trim());
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[BPChecklist] No commit for the version label: " + e.Message);
            }
            return "";
        }
    }
}
#endif
