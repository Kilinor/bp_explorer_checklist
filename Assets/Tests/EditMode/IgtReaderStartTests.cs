using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace BPChecklist.Tests
{
    // IgtReader is in Assembly-CSharp, which this assembly can't reference, so it is driven by reflection.
    // Awake never runs in edit mode: no reader thread and no files.
    public class IgtReaderStartTests
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        const long Abandoned = 100, Fresh = 200;     // timer object addresses

        Type type;
        GameObject host;
        Component reader;

        [SetUp]
        public void SetUp()
        {
            type = Type.GetType("BPChecklist.IgtReader, Assembly-CSharp", true);
            host = new GameObject("IgtReaderStartTests");
            reader = host.AddComponent(type);
            object settings = Activator.CreateInstance(type.GetNestedType("Settings", BindingFlags.NonPublic), true);
            type.GetField("settings", Hidden).SetValue(reader, settings);
        }

        [TearDown]
        public void TearDown() { UnityEngine.Object.DestroyImmediate(host); }

        [Test]
        public void Reset_Does_Not_Restart_From_The_Abandoned_Timer()
        {
            StartRunFrom(Abandoned);
            ResetRun();
            Sample(45f, Abandoned);
            Sample(45.1f, Abandoned);
            Assert.IsFalse(StartPending);
        }

        [Test]
        public void After_Reset_A_Different_Timer_Starts_Even_If_Seen_Late()
        {
            StartRunFrom(Abandoned);
            ResetRun();
            Sample(45f, Abandoned);
            Sample(5f, Fresh);
            Sample(5.1f, Fresh);
            Assert.IsTrue(StartPending);
        }

        [Test]
        public void After_Reset_The_Same_Address_Starts_From_Near_Zero()
        {
            StartRunFrom(Abandoned);
            ResetRun();
            Sample(0.5f, Abandoned);
            Sample(0.6f, Abandoned);
            Assert.IsTrue(StartPending);
        }

        [Test]
        public void After_Reset_The_Same_Address_Starts_After_No_Active_Day()
        {
            StartRunFrom(Abandoned);
            ResetRun();
            NoActiveObject();
            Sample(5f, Abandoned);
            Sample(5.1f, Abandoned);
            Assert.IsTrue(StartPending);
        }

        [Test]
        public void Reset_Drops_A_Start_Not_Yet_Delivered()
        {
            StartRunFrom(Abandoned);
            Assert.IsTrue(StartPending);
            ResetRun();
            Assert.IsFalse(StartPending);
        }

        [Test]
        public void A_Fresh_Timer_Counting_Up_Starts_The_Run()
        {
            Sample(0.5f, Fresh);
            Assert.IsFalse(StartPending);   // one sample can't show that it is counting
            Sample(0.6f, Fresh);
            Assert.IsTrue(StartPending);
        }

        [Test]
        public void A_Timer_Standing_Still_Does_Not_Start()
        {
            Sample(0.5f, Fresh);
            Sample(0.5f, Fresh);
            Assert.IsFalse(StartPending);
        }

        [Test]
        public void A_Timer_Already_Well_Into_A_Day_Never_Starts()
        {
            Sample(600f, Fresh);
            Sample(600.1f, Fresh);
            Assert.IsFalse(StartPending);
        }

        [Test]
        public void A_New_Day_Adds_To_The_Days_Before_It()
        {
            StartRunFrom(Abandoned);
            Sample(600f, Abandoned);
            Sample(0.5f, Fresh);
            Assert.AreEqual(600.5f, (float)type.GetProperty("TotalSeconds").GetValue(reader), 0.001f);
        }

        bool StartPending { get { return (bool)type.GetField("startedPending", Hidden).GetValue(reader); } }

        // a start seen by the reader; startedPending stays set until Update would deliver it
        void StartRunFrom(long source)
        {
            Sample(0.5f, source);
            Sample(1f, source);
        }

        void ResetRun() { type.GetMethod("ResetRun").Invoke(reader, null); }

        void Sample(float seconds, long source) { Process(true, true, seconds, source); }

        void NoActiveObject() { Process(false, false, 0f, 0L); }

        void Process(bool have, bool objectPresent, float seconds, long source)
        {
            type.GetMethod("Process", Hidden).Invoke(reader, new object[] { have, objectPresent, seconds, source });
        }
    }
}
