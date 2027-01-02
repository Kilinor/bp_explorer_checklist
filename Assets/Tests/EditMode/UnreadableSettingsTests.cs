using System;
using System.Collections;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace BPChecklist.Tests
{
    // #181: a settings file that does not load is not written over without keeping a copy, and Settings says so.
    // The readers and ChecklistApp are in Assembly-CSharp, which this assembly can't reference, so they are driven by reflection.
    public class UnreadableSettingsTests
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        const string Bad = "{\"slot\": 3,, \"enabled\": false";

        string dir, path;
        GameObject host;
        Type type;
        Component reader;

        [SetUp]
        public void SetUp()
        {
            dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            host = new GameObject("UnreadableSettingsTests");
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(host);
            Directory.Delete(dir, true);
        }

        [TestCase("BPSaveMonitor", "autotrack.json")]
        [TestCase("IgtReader", "igt.json")]
        [TestCase("SpeedrunComClient", "speedrun_com.json")]
        [TestCase("RegionWatcher", "watch_stop.json")]
        public void Bad_Contents_Survive_A_Later_Save_And_Are_Reported(string name, string file)
        {
            path = Path.Combine(dir, file);
            File.WriteAllText(path, Bad);

            Load(name);
            Assert.AreEqual(Bad, File.ReadAllText(path), "loading leaves it");
            ChangeASetting(name);

            Assert.AreEqual(Bad, File.ReadAllText(path + ".corrupt"));
            StringAssert.Contains(file, Problem);
        }

        [TestCase("BPSaveMonitor", "autotrack.json")]
        [TestCase("IgtReader", "igt.json")]
        [TestCase("SpeedrunComClient", "speedrun_com.json")]
        [TestCase("RegionWatcher", "watch_stop.json")]
        public void A_Missing_File_Is_Written_And_A_Valid_One_Is_Not_Reported(string name, string file)
        {
            path = Path.Combine(dir, file);

            Load(name);
            Assert.IsTrue(File.Exists(path));
            Assert.IsNull(Problem);
            ChangeASetting(name);
            Load(name);

            Assert.IsNull(Problem);
            Assert.IsFalse(File.Exists(path + ".corrupt"));
        }

        [TestCase("BPSaveMonitor", "autotrack.json")]
        [TestCase("IgtReader", "igt.json")]
        [TestCase("SpeedrunComClient", "speedrun_com.json")]
        [TestCase("RegionWatcher", "watch_stop.json")]
        public void Settings_Shows_The_Error_And_Then_That_The_File_Was_Replaced(string name, string file)
        {
            path = Path.Combine(dir, file);
            File.WriteAllText(path, Bad);

            Load(name);
            StringAssert.Contains(file + " has an error: the defaults are used. A .corrupt copy is kept before it is replaced.", SettingsText(name));
            ChangeASetting(name);

            StringAssert.Contains(file + " had an error: it was replaced and the old one kept as .corrupt.", SettingsText(name));
        }

        [TestCase("BPSaveMonitor", "autotrack.json")]
        [TestCase("IgtReader", "igt.json")]
        [TestCase("SpeedrunComClient", "speedrun_com.json")]
        [TestCase("RegionWatcher", "watch_stop.json")]
        public void Settings_Says_Changes_To_An_Unreadable_File_Are_Not_Saved(string name, string file)
        {
            path = Path.Combine(dir, file);
            File.WriteAllText(path, Bad);

            using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) Load(name);
            ChangeASetting(name);

            Assert.AreEqual(Bad, File.ReadAllText(path));
            StringAssert.Contains(file + " could not be read: the defaults are used and changes are not saved.", SettingsText(name));
        }

        [Test]
        public void Settings_Says_The_Backup_Is_Used_When_There_Is_One()
        {
            path = Path.Combine(dir, "autotrack.json");
            File.WriteAllText(path, Bad);
            File.WriteAllText(path + ".bak", "{}");

            Load("BPSaveMonitor");

            StringAssert.Contains("autotrack.json has an error: its backup is used.", SettingsText("BPSaveMonitor"));
        }

        // what the open Settings panel shows for this reader, after one refresh of a new ChecklistApp
        string SettingsText(string name)
        {
            var appType = Type.GetType("BPChecklist.ChecklistApp, Assembly-CSharp", true);
            var panel = new GameObject("Panel", typeof(RectTransform));
            panel.transform.SetParent(host.transform);
            var app = panel.AddComponent(appType);
            var label = new GameObject("Info", typeof(RectTransform)).AddComponent<Text>();
            label.transform.SetParent(panel.transform);
            appType.GetField("settingsGo", Hidden).SetValue(app, panel);

            if (name == "RegionWatcher")
            {
                var uiType = appType.GetNestedType("WatcherUi", BindingFlags.NonPublic);
                object ui = Activator.CreateInstance(uiType, true);
                uiType.GetField("w").SetValue(ui, reader);
                uiType.GetField("info").SetValue(ui, label);
                ((IList)appType.GetField("watcherUis", Hidden).GetValue(app)).Add(ui);
            }
            else
            {
                string source = name == "BPSaveMonitor" ? "monitor" : name == "IgtReader" ? "igt" : "src";
                appType.GetField(source, Hidden).SetValue(app, reader);
                appType.GetField(name == "BPSaveMonitor" ? "settingsInfo" : source + "Info", Hidden).SetValue(app, label);
                // the speedrun.com text also shows this app's best run: none
                appType.GetField("pbFile", Hidden).SetValue(app, new PbFile(Path.Combine(dir, "pb.json"),
                    JsonUtility.FromJson<PersonalBest>, p => JsonUtility.ToJson(p)));
            }

            appType.GetMethod("RefreshSettingsLive", Hidden).Invoke(app, null);
            return label.text;
        }

        void Load(string name)
        {
            type = Type.GetType("BPChecklist." + name + ", Assembly-CSharp", true);
            if (reader == null) reader = host.AddComponent(type);
            if (name == "SpeedrunComClient")
            {
                Call("LoadSettings", path);
                var result = type.GetProperty("Result");   // Awake, which EditMode does not run, sets it
                result.GetSetMethod(true).Invoke(reader, new[] { Activator.CreateInstance(result.PropertyType, true) });
                return;
            }
            type.GetField("dataDir", Hidden).SetValue(reader, dir);
            object settings;
            if (name == "RegionWatcher")
            {
                type.GetProperty("WatchName").GetSetMethod(true).Invoke(reader, new object[] { "stop" });
                settings = Call("LoadSettings", Activator.CreateInstance(type.GetNestedType("Settings", BindingFlags.NonPublic), true));
            }
            else settings = Call("LoadSettings");
            if (settings != null) type.GetField("settings", Hidden).SetValue(reader, settings); // IgtReader returns them
        }

        void ChangeASetting(string name)
        {
            if (name == "BPSaveMonitor") type.GetMethod("SetSlot").Invoke(reader, new object[] { 2 });
            else type.GetMethod("SetEnabled").Invoke(reader, new object[] { false });
        }

        object Call(string method, params object[] args) { return type.GetMethod(method, Hidden).Invoke(reader, args); }

        string Problem { get { return (string)type.GetProperty("SettingsProblem").GetValue(reader, null); } }
    }
}
