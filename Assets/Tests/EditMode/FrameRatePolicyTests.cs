using System;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace BPChecklist.Tests
{
    public class FrameRatePolicyTests
    {
        [Test]
        public void Minimised_Drops_To_A_Trickle_And_Restore_Goes_Back_To_60()
        {
            var p = new FrameRatePolicy();
            int rate;
            Assert.IsTrue(p.Update(true, false, out rate));
            Assert.AreEqual(5, rate);
            Assert.IsTrue(p.Update(false, false, out rate));
            Assert.AreEqual(60, rate);
        }

        [Test]
        public void Nothing_Changes_While_The_State_Stays_The_Same()
        {
            var p = new FrameRatePolicy();
            int rate;
            Assert.IsFalse(p.Update(false, false, out rate), "starts at the normal rate");
            Assert.IsTrue(p.Update(true, false, out rate));
            for (int i = 0; i < 10; i++) Assert.IsFalse(p.Update(true, false, out rate));
        }

        [Test]
        public void For_Gives_The_Rate_For_The_State()
        {
            Assert.AreEqual(5, FrameRatePolicy.For(true, false));
            Assert.AreEqual(60, FrameRatePolicy.For(false, false));
        }

        [Test]
        public void While_The_Stop_Watcher_Needs_Frames_Minimised_Keeps_60()
        {
            Assert.AreEqual(60, FrameRatePolicy.For(true, true));
            Assert.AreEqual(60, FrameRatePolicy.For(false, true));
        }

        [Test]
        public void The_Rate_Drops_Once_The_Watcher_Stops_And_Comes_Back_When_It_Starts_Again()
        {
            var p = new FrameRatePolicy();
            int rate;
            Assert.IsFalse(p.Update(true, true, out rate), "minimised but watching: stays at 60");
            Assert.AreEqual(60, rate);
            Assert.IsTrue(p.Update(true, false, out rate), "run stopped: trickle");
            Assert.AreEqual(5, rate);
            Assert.IsTrue(p.Update(true, true, out rate), "next run started: back to 60");
            Assert.AreEqual(60, rate);
        }
    }

    // the app side: Awake never runs in edit mode, so ChecklistApp is driven by reflection (see IgtStartWiringTests)
    public class FrameRateWiringTests
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

        Type appType;
        GameObject host;
        Component app;
        int savedRate;

        [SetUp]
        public void SetUp()
        {
            savedRate = Application.targetFrameRate;
            appType = Type.GetType("BPChecklist.ChecklistApp, Assembly-CSharp", true);
            host = new GameObject("FrameRateWiringTests", typeof(RectTransform));
            app = host.AddComponent(appType);
            Set("progress", new ProgressData());
            Set("badChecklist", true);   // Save does nothing
            Application.targetFrameRate = 60;
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(host);
            Application.targetFrameRate = savedRate;
        }

        [Test]
        public void Minimised_Lowers_The_Frame_Rate_And_Restore_Brings_Back_60()
        {
            Call("UpdateFrameRate", true);
            Assert.AreEqual(5, Application.targetFrameRate);
            Call("UpdateFrameRate", false);
            Assert.AreEqual(60, Application.targetFrameRate);
        }

        [Test]
        public void Losing_Focus_Does_Not_Lower_The_Frame_Rate()
        {
            Call("OnApplicationFocus", false);
            Call("OnApplicationPause", true);
            Assert.AreEqual(60, Application.targetFrameRate);
            Call("UpdateFrameRate", false);
            Assert.AreEqual(60, Application.targetFrameRate);
        }

        // a stop watcher that is switched on and armed, without Initialize (it would read and write the player's watch_stop.json)
        void WatchWith(bool enabled, bool armed)
        {
            Type wt = Type.GetType("BPChecklist.RegionWatcher, Assembly-CSharp", true);
            Component watcher = host.AddComponent(wt);
            Type settingsType = wt.GetNestedType("Settings", BindingFlags.NonPublic);
            object settings = Activator.CreateInstance(settingsType);
            settingsType.GetField("enabled").SetValue(settings, enabled);
            wt.GetField("settings", Hidden).SetValue(watcher, settings);
            wt.GetField("armed", Hidden).SetValue(watcher, armed);
            Set("stopWatcher", watcher);
        }

        [Test]
        public void Minimised_Keeps_60_While_The_Stop_Watcher_Is_Watching()
        {
            WatchWith(true, true);

            Call("UpdateFrameRate", true);

            Assert.AreEqual(60, Application.targetFrameRate);
        }

        [Test]
        public void Minimised_Drops_Again_When_The_Watcher_Is_Disarmed_Or_Switched_Off()
        {
            WatchWith(true, true);
            Call("UpdateFrameRate", true);
            Assert.AreEqual(60, Application.targetFrameRate);

            WatchWith(true, false);   // the run stopped or was reset
            Call("UpdateFrameRate", true);
            Assert.AreEqual(5, Application.targetFrameRate);

            Call("UpdateFrameRate", false);
            WatchWith(false, true);   // Auto stop switched off in the settings
            Call("UpdateFrameRate", true);
            Assert.AreEqual(5, Application.targetFrameRate);
        }

        void Set(string name, object value) { appType.GetField(name, Hidden).SetValue(app, value); }
        void Call(string name, object arg) { appType.GetMethod(name, Hidden).Invoke(app, new[] { arg }); }
    }
}
