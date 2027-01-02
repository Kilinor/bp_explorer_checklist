using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace BPChecklist.Tests
{
    public class ShortcutScriptTests
    {
        // #175: a bare "powershell.exe" is looked up in the script's own folder first
        [Test]
        public void Create_Shortcut_Calls_PowerShell_By_Its_Full_Path()
        {
            var lines = File.ReadAllLines(Path.Combine(Application.dataPath, "../packaging/windows/Create shortcut.cmd"));
            var calls = System.Array.FindAll(lines, l => l.ToLowerInvariant().Contains("-noprofile"));

            Assert.AreEqual(1, calls.Length);
            StringAssert.StartsWith("\"%SystemRoot%\\System32\\WindowsPowerShell\\v1.0\\powershell.exe\" ", calls[0]);
        }
    }
}
