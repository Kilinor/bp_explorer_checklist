using System;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BPChecklist.Tests
{
    // RegionWatcher is in Assembly-CSharp, so it is driven by reflection. Initialize is not called: it reads from
    // persistentDataPath, so the same steps are run here against a temporary folder.
    public class WatchSettingsTests
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        const string Typo = "{ \"x\": -150, \"relW\": 0.288,, }";

        Type type;
        GameObject host;
        Component watcher;
        string dir, json, reference;

        [SetUp]
        public void SetUp()
        {
            type = Type.GetType("BPChecklist.RegionWatcher, Assembly-CSharp", true);
            host = new GameObject("WatchSettingsTests");
            dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            json = Path.Combine(dir, "watch_stop.json");
            reference = Path.Combine(dir, "stop_ref.bin");
            File.WriteAllBytes(reference, new byte[] { 1, 0, 0, 0, 1, 0, 0, 0, 200 });   // 1 x 1 picture
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(host);
            Directory.Delete(dir, true);
        }

        [Test]
        public void A_Settings_File_With_A_Typo_Is_Left_Alone_With_Its_Calibration()
        {
            File.WriteAllText(json, Typo);
            LogAssert.Expect(LogType.Warning, new Regex("could not parse watch_stop.json"));

            Start();

            Assert.AreEqual(Typo, File.ReadAllText(json));
            Assert.IsTrue(File.Exists(reference));
            Assert.IsTrue((bool)type.GetProperty("HasReference").GetValue(watcher), "calibration not in use");
            Assert.AreEqual(0.288f, Value("relW"), "built-in box not used");
        }

        [Test]
        public void Switching_The_Watcher_Off_Keeps_A_Copy_Of_The_Bad_File()
        {
            File.WriteAllText(json, Typo);
            LogAssert.Expect(LogType.Warning, new Regex("could not parse"));
            LogAssert.Expect(LogType.Warning, new Regex("kept the unreadable contents"));

            Start();
            type.GetMethod("SetEnabled").Invoke(watcher, new object[] { false });

            Assert.AreEqual(Typo, File.ReadAllText(json + ".corrupt"));
            StringAssert.Contains("\"enabled\": false", File.ReadAllText(json));
            Assert.IsTrue(File.Exists(reference));
        }

        [Test]
        public void The_Old_Pixel_Defaults_Are_Still_Upgraded_And_Their_Reference_Dropped()
        {
            File.WriteAllText(json, "{ \"x\": -150, \"y\": -150, \"width\": 300, \"height\": 300 }");

            Start();

            StringAssert.Contains("\"version\": 3", File.ReadAllText(json));
            Assert.IsFalse(File.Exists(reference));
        }

        [Test]
        public void A_Deleted_Settings_File_Gets_The_Built_In_Settings_Not_The_Backup()
        {
            File.WriteAllText(json + ".bak", "{ \"version\": 3, \"relW\": 0.5, \"threshold\": 0.6 }");

            Start();

            Assert.IsTrue(File.Exists(json), "settings file not recreated");
            Assert.AreEqual(0.288f, Value("relW"));
            Assert.AreEqual(0.85f, Value("threshold"));
        }

        // what ChecklistApp does with the stop watcher at start-up
        void Start()
        {
            watcher = host.AddComponent(type);
            type.GetProperty("WatchName").SetValue(watcher, "stop");
            type.GetField("dataDir", Hidden).SetValue(watcher, dir);

            Type settingsType = type.GetNestedType("Settings", BindingFlags.NonPublic);
            object defaults = Activator.CreateInstance(settingsType, true);
            Set(defaults, "x", -150);
            Set(defaults, "y", -150);
            Set(defaults, "width", 300);
            Set(defaults, "height", 300);
            object settings = type.GetMethod("LoadSettings", Hidden).Invoke(watcher, new[] { defaults });
            type.GetField("settings", Hidden).SetValue(watcher, settings);
            type.GetMethod("LoadReference", Hidden).Invoke(watcher, null);

            type.GetMethod("UseRelativeRegionIfUnchanged").Invoke(watcher,
                new object[] { -150, -150, 300, 300, 0.477f, 0.329f, 0.288f, 0.232f, 0.85f, 225 });
            type.GetMethod("UpgradeDefaults").Invoke(watcher, new object[] { 3, 0.85f, 3, 50, 2.42f });
        }

        static void Set(object target, string field, object value) { target.GetType().GetField(field).SetValue(target, value); }

        float Value(string field)
        {
            object settings = type.GetField("settings", Hidden).GetValue(watcher);
            return (float)settings.GetType().GetField(field).GetValue(settings);
        }
    }
}
