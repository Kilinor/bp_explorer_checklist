using System;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace BPChecklist.Tests
{
    // IgtReader is in Assembly-CSharp, which this assembly can't reference, so it is driven by reflection.
    public class IgtSettingsTests
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;

        string dir;
        GameObject host;
        Type type;
        Component reader;

        [SetUp]
        public void SetUp()
        {
            dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            host = new GameObject("IgtSettingsTests");
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(host);
            Directory.Delete(dir, true);
        }

        [Test]
        public void An_Older_File_With_The_Removed_Settings_Keeps_The_Users_Values()
        {
            File.WriteAllText(Path.Combine(dir, "igt.json"),
                "{\"enabled\":false,\"className\":\"Other\",\"nameOffsets\":[64,72],\"rescanSeconds\":10,\"pollMs\":33}");
            AddReader();

            object settings = Load();

            Assert.AreEqual(false, Value(settings, "enabled"));
            Assert.AreEqual("Other", Value(settings, "className"));
            Assert.AreEqual(33, Value(settings, "pollMs"));
        }

        [Test]
        public void A_First_Launch_Does_Not_Pin_The_Built_In_Values()
        {
            AddReader();

            object settings = Load();

            Assert.AreEqual(Value(NewSettings(), "className"), Value(settings, "className"));
            string file = File.ReadAllText(Path.Combine(dir, "igt.json"));
            StringAssert.Contains("\"processName\": \"\"", file);
            StringAssert.Contains("\"className\": \"\"", file);
            StringAssert.Contains("\"timerOffset\": 0", file);
        }

        [Test]
        public void Defaults_Saved_By_An_Older_Version_Follow_New_Built_In_Values()
        {
            AddReader();
            object saved = NewSettings();
            Put(saved, "processName", "BLUE PRINCE");   // what older versions wrote, whatever the built-in values are now
            Put(saved, "className", "StatsLogger");
            Put(saved, "timerOffset", 176);
            object builtIn = NewSettings();
            Put(builtIn, "processName", "NEW GAME");
            Put(builtIn, "className", "NewLogger");
            Put(builtIn, "timerOffset", 200);

            type.GetMethod("WithBuiltIns", Static).Invoke(null, new[] { saved, builtIn });

            Assert.AreEqual("NEW GAME", Value(saved, "processName"));
            Assert.AreEqual("NewLogger", Value(saved, "className"));
            Assert.AreEqual(200, Value(saved, "timerOffset"));
        }

        [Test]
        public void Saving_Keeps_A_Users_Value_And_Leaves_The_Others_Unpinned()
        {
            string path = Path.Combine(dir, "igt.json");
            File.WriteAllText(path, "{\"className\":\"Other\",\"processName\":\"BLUE PRINCE\",\"timerOffset\":176}");
            AddReader();
            type.GetField("settings", Hidden).SetValue(reader, Load());

            type.GetMethod("SaveSettings", Hidden).Invoke(reader, null);

            string file = File.ReadAllText(path);
            StringAssert.Contains("\"className\": \"Other\"", file);
            StringAssert.Contains("\"processName\": \"\"", file);
            StringAssert.Contains("\"timerOffset\": 0", file);
        }

        void AddReader()
        {
            type = Type.GetType("BPChecklist.IgtReader, Assembly-CSharp", true);
            reader = host.AddComponent(type);
            type.GetField("dataDir", Hidden).SetValue(reader, dir);
        }

        object Load() { return type.GetMethod("LoadSettings", Hidden).Invoke(reader, null); }

        object NewSettings() { return Activator.CreateInstance(type.GetNestedType("Settings", BindingFlags.NonPublic), true); }

        static object Value(object settings, string field) { return settings.GetType().GetField(field).GetValue(settings); }

        static void Put(object settings, string field, object value) { settings.GetType().GetField(field).SetValue(settings, value); }
    }
}
