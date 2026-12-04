using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace BPChecklist.Tests
{
    // IgtReader is in Assembly-CSharp, which this assembly can't reference, so it is driven by reflection.
    // Awake never runs in edit mode: no reader thread and no files.
    public class IgtReaderRestartTests
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

        Type type;
        GameObject host;
        Component reader;

        [SetUp]
        public void SetUp()
        {
            type = Type.GetType("BPChecklist.IgtReader, Assembly-CSharp", true);
            host = new GameObject("IgtReaderRestartTests");
            reader = host.AddComponent(type);
            object settings = Activator.CreateInstance(type.GetNestedType("Settings", BindingFlags.NonPublic), true);
            type.GetField("settings", Hidden).SetValue(reader, settings);
        }

        [TearDown]
        public void TearDown() { UnityEngine.Object.DestroyImmediate(host); }

        [Test]
        public void A_Day_Finished_Before_A_Game_Restart_Is_Banked()
        {
            RunUpTo(900f);
            RestartGame();
            Sample(2f, 200);
            Assert.AreEqual(902f, Total, 0.001f);
        }

        [Test]
        public void The_Same_Day_Restored_After_A_Restart_Is_Not_Counted_Twice()
        {
            RunUpTo(900f);
            RestartGame();
            Sample(900f, 200);
            Assert.AreEqual(900f, Total, 0.001f);
        }

        [Test]
        public void A_New_Run_Does_Not_Bank_The_Previous_One()
        {
            RunUpTo(900f);
            type.GetMethod("ResetRun").Invoke(reader, null);
            RestartGame();
            Sample(2f, 200);
            Assert.AreEqual(2f, Total, 0.001f);
        }

        float Total { get { return (float)type.GetProperty("TotalSeconds").GetValue(reader); } }

        // a start near zero, then the day's timer reaching `seconds`
        void RunUpTo(float seconds)
        {
            Sample(0.5f, 100);
            Sample(1f, 100);
            Sample(seconds, 100);
        }

        void RestartGame() { type.GetMethod("ForgetProcess", Hidden).Invoke(reader, null); }

        void Sample(float seconds, long source)
        {
            type.GetMethod("Process", Hidden).Invoke(reader, new object[] { true, true, seconds, source });
        }
    }
}
