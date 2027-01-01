using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace BPChecklist.Tests
{
    // The native code compiled in the editor must be the host's, whatever the build target is. These only catch a
    // mix-up when the target differs from the host (e.g. -buildTarget Win64 on Linux).
    // Both types are in Assembly-CSharp, which this assembly can't reference, so they are inspected by reflection.
    public class PlatformCodeTests
    {
        static bool OnWindows { get { return Application.platform == RuntimePlatform.WindowsEditor; } }
        static bool OnLinux { get { return Application.platform == RuntimePlatform.LinuxEditor; } }

        [Test]
        public void Screen_Capture_Imports_Match_The_Editor_Host()
        {
            Type watcher = Type.GetType("BPChecklist.RegionWatcher, Assembly-CSharp", true);
            const BindingFlags hidden = BindingFlags.Static | BindingFlags.NonPublic;
            Assert.AreEqual(OnWindows, watcher.GetMethod("FindWindow", hidden) != null, "user32.dll capture");
            Assert.AreEqual(OnLinux, watcher.GetMethod("XOpenDisplay", hidden) != null, "X11 capture");
        }

        [Test]
        public void Process_Memory_Readers_Match_The_Editor_Host()
        {
            Type factory = Type.GetType("BPChecklist.ProcessMemoryFactory, Assembly-CSharp", true);
            Assert.AreEqual(OnWindows, factory.GetNestedType("WinProcessMemory", BindingFlags.NonPublic) != null, "kernel32.dll reader");
            Assert.AreEqual(OnLinux, factory.GetNestedType("LinuxProcessMemory", BindingFlags.NonPublic) != null, "/proc reader");
        }

        // #178: Windows takes the largest game process it can open, not just the largest.
        // Candidates are pid 1 (10), 2 (500) and 3 (50); 'openable' says which ones can be opened.
        [TestCase(new[] { 1, 2, 3 }, 900, 2, TestName = "The_Largest_Process_Is_Taken")]
        [TestCase(new[] { 1, 3 }, 900, 3, TestName = "A_Larger_Process_That_Cannot_Be_Opened_Is_Passed_Over")]
        [TestCase(new int[0], -5, 2, TestName = "When_No_Process_Opens_The_Largest_Ones_Error_Is_Reported")]
        public void Windows_Opens_The_Largest_Process_It_Can(int[] openable, int expected, int expectedPid)
        {
            Type factory = Type.GetType("BPChecklist.ProcessMemoryFactory, Assembly-CSharp", true);
            var candidates = new List<KeyValuePair<long, int>>
            {
                new KeyValuePair<long, int>(10, 1), new KeyValuePair<long, int>(500, 2), new KeyValuePair<long, int>(50, 3)
            };
            Func<int, long> open = pid => Array.IndexOf(openable, pid) >= 0 ? 900 : pid == 2 ? -5 : -87;
            var args = new object[] { candidates, open, 0 };

            var result = factory.GetMethod("OpenLargest", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, args);

            Assert.AreEqual((long)expected, result);
            Assert.AreEqual(expectedPid, args[2]);
        }
    }
}
