using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace BPChecklist.Tests
{
    public class ProjectSettingsTests
    {
        // Reads the files, not PlayerSettings: BPChecklistProjectSettings can change the values in memory.
        static string Settings(string file)
        {
            return File.ReadAllText(Path.Combine(Application.dataPath, "../ProjectSettings", file));
        }

        [Test]
        public void The_Built_Window_Can_Be_Resized()
        {
            StringAssert.Contains("resizableWindow: 1", Settings("ProjectSettings.asset"));
        }

        [TestCase("defaultScreenWidth: 340")]
        [TestCase("defaultScreenHeight: 580")]
        [TestCase("fullscreenMode: 3")]
        [TestCase("runInBackground: 1")]
        public void A_Clean_Checkout_Builds_The_Small_Window(string setting)
        {
            StringAssert.Contains("  " + setting, Settings("ProjectSettings.asset"));
        }

        [Test]
        public void A_Clean_Checkout_Builds_The_Checklist_Scene()
        {
            StringAssert.Contains("path: Assets/Scenes/Checklist.unity", Settings("EditorBuildSettings.asset"));
        }
    }
}
