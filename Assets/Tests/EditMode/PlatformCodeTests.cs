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

        // #176: candidates come largest first; one that can't be opened (another user's) must not end the search
        [TestCase(2, 7, TestName = "A_Process_That_Cannot_Be_Opened_Is_Passed_Over")]
        [TestCase(0, -13, TestName = "When_No_Process_Opens_The_First_Ones_Error_Is_Reported")]
        public void Linux_Opens_The_First_Process_It_Can(int openable, int expected)
        {
            if (!OnLinux) Assert.Ignore("/proc reader");
            Type reader = Type.GetType("BPChecklist.ProcessMemoryFactory, Assembly-CSharp", true)
                .GetNestedType("LinuxProcessMemory", BindingFlags.NonPublic);
            Func<int, int> openMem = pid => pid == openable ? 7 : pid == 1 ? -13 : -1;
            var args = new object[] { new List<int> { 1, 2, 3 }, openMem, 0 };

            Assert.AreEqual(expected, reader.GetMethod("OpenFirst", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, args));
            Assert.AreEqual(openable == 0 ? 1 : openable, args[2]);
        }

        // #176: the game is the process using the most memory, so it is tried first
        [Test]
        public void Linux_Candidates_Are_Ordered_Largest_First()
        {
            if (!OnLinux) Assert.Ignore("/proc reader");
            Type reader = Type.GetType("BPChecklist.ProcessMemoryFactory, Assembly-CSharp", true)
                .GetNestedType("LinuxProcessMemory", BindingFlags.NonPublic);
            var matches = new List<KeyValuePair<long, int>>    // resident pages, pid
            {
                new KeyValuePair<long, int>(10, 1), new KeyValuePair<long, int>(500, 2), new KeyValuePair<long, int>(50, 3)
            };

            var pids = reader.GetMethod("LargestFirst", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { matches });

            CollectionAssert.AreEqual(new[] { 2, 3, 1 }, (List<int>)pids);
        }
    }
}
