using System;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace BPChecklist.Tests
{
    // IgtReader is in Assembly-CSharp, which this assembly can't reference, so it is driven by reflection.
    // The worker thread is not started: its calls are made by hand with the generation it would hold (#145).
    public class IgtReaderSwitchOffTests
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

        Type type;
        GameObject host;
        Component reader;
        string dir;

        [SetUp]
        public void SetUp()
        {
            type = Type.GetType("BPChecklist.IgtReader, Assembly-CSharp", true);
            host = new GameObject("IgtReaderSwitchOffTests");
            reader = host.AddComponent(type);
            dir = Path.Combine(Path.GetTempPath(), "bp_igt_off_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            type.GetField("dataDir", Hidden).SetValue(reader, dir);
            object settings = Activator.CreateInstance(type.GetNestedType("Settings", BindingFlags.NonPublic), true);
            type.GetField("settings", Hidden).SetValue(reader, settings);
            type.GetField("generation", Hidden).SetValue(reader, 1);   // the worker started by Awake would hold 1
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(host);
            Directory.Delete(dir, true);
        }

        [Test]
        public void A_Running_Worker_Sets_The_Status_And_The_Timer()
        {
            SetStatusFor(1, IgtState.Searching, "IGT: searching");
            ProcessFor(1, true, true, 5f, 100);
            Assert.AreEqual("IGT: searching", Status);
            Assert.AreEqual(IgtState.Searching, State);
            Assert.IsTrue(Active);
        }

        [Test]
        public void A_Scan_Finishing_After_Switch_Off_Does_Not_Overwrite_The_Status()
        {
            type.GetMethod("SetEnabled").Invoke(reader, new object[] { false });
            SetStatusFor(1, IgtState.Searching, "IGT: StatsLogger not found yet");
            Assert.AreEqual("IGT: off", Status);
            Assert.AreEqual(IgtState.Off, State);
        }

        [Test]
        public void A_Sample_Arriving_After_Switch_Off_Does_Not_Make_The_Timer_Live()
        {
            ProcessFor(1, true, true, 5f, 100);
            Assert.IsTrue(Active);
            type.GetMethod("SetEnabled").Invoke(reader, new object[] { false });
            Assert.IsFalse(Active);
            ProcessFor(1, true, true, 6f, 100);
            Assert.IsFalse(Active);
        }

        [Test]
        public void A_Worker_Of_An_Older_Generation_Is_Ignored()
        {
            type.GetField("generation", Hidden).SetValue(reader, 3);
            SetStatusFor(1, IgtState.Searching, "stale");
            ProcessFor(1, true, true, 5f, 100);
            Assert.AreNotEqual("stale", Status);
            Assert.IsFalse(Active);
        }

        string Status { get { return (string)type.GetProperty("Status").GetValue(reader); } }
        IgtState State { get { return (IgtState)type.GetProperty("State").GetValue(reader); } }
        bool Active { get { return (bool)type.GetProperty("Active").GetValue(reader); } }

        void SetStatusFor(int gen, IgtState state, string text)
        {
            type.GetMethod("SetStatusFor", Hidden).Invoke(reader, new object[] { gen, state, text });
        }

        void ProcessFor(int gen, bool have, bool present, float seconds, long source)
        {
            type.GetMethod("ProcessFor", Hidden).Invoke(reader, new object[] { gen, have, present, seconds, source });
        }
    }
}
