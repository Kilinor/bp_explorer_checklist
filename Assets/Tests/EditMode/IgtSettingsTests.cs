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

        string dir;
        GameObject host;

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
            Type type = Type.GetType("BPChecklist.IgtReader, Assembly-CSharp", true);
            Component reader = host.AddComponent(type);
            type.GetField("dataDir", Hidden).SetValue(reader, dir);

            object settings = type.GetMethod("LoadSettings", Hidden).Invoke(reader, null);

            Assert.AreEqual(false, Value(settings, "enabled"));
            Assert.AreEqual("Other", Value(settings, "className"));
            Assert.AreEqual(33, Value(settings, "pollMs"));
        }

        static object Value(object settings, string field) { return settings.GetType().GetField(field).GetValue(settings); }
    }
}
