using System;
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
    }
}
