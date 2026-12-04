using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace BPChecklist.Tests
{
    public class ProjectSettingsTests
    {
        // Reads the file, not PlayerSettings: BPChecklistProjectSettings can change the value in memory.
        [Test]
        public void The_Built_Window_Can_Be_Resized()
        {
            string path = Path.Combine(Application.dataPath, "../ProjectSettings/ProjectSettings.asset");
            StringAssert.Contains("resizableWindow: 1", File.ReadAllText(path));
        }
    }
}
