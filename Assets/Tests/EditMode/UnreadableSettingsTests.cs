using System;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace BPChecklist.Tests
{
    // #181: a settings file that does not load is not written over without keeping a copy, and Settings says so.
    // The three readers are in Assembly-CSharp, which this assembly can't reference, so they are driven by reflection.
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

        void Load(string name)
        {
            type = Type.GetType("BPChecklist." + name + ", Assembly-CSharp", true);
            if (reader == null) reader = host.AddComponent(type);
            if (name == "SpeedrunComClient")
            {
                Call("LoadSettings", path);
                return;
            }
            type.GetField("dataDir", Hidden).SetValue(reader, dir);
            object settings = Call("LoadSettings");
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
