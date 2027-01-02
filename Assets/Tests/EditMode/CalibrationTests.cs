using System;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace BPChecklist.Tests
{
    // #179: a capture without title text must not replace the reference; "Use built-in" brings the shipped one back.
    // RegionWatcher is in Assembly-CSharp, so it is driven by reflection, in a temporary folder.
    public class CalibrationTests
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        const int W = 200, H = 100;

        Type type;
        GameObject host;
        Component watcher;
        string dir, bin;

        [SetUp]
        public void SetUp()
        {
            type = Type.GetType("BPChecklist.RegionWatcher, Assembly-CSharp", true);
            host = new GameObject("CalibrationTests", typeof(RectTransform));
            dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            bin = Path.Combine(dir, "stop_ref.bin");
            watcher = NewWatcher();
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(host);
            Directory.Delete(dir, true);
        }

        [TestCase(20, TestName = "A_Dark_Capture_Is_Refused")]
        [TestCase(255, TestName = "A_Blank_Bright_Capture_Is_Refused")]
        public void Refused_Capture(int shade)
        {
            Assert.IsTrue(Screenshot((x, y) => Title(x, y)));
            byte[] saved = File.ReadAllBytes(bin);
            object inMemory = Get("refGray");
            var mask = (int[])((int[])Get("mask")).Clone();

            Capture((x, y) => (byte)shade);

            CollectionAssert.AreEqual(saved, File.ReadAllBytes(bin));
            Assert.AreSame(inMemory, Get("refGray"));
            StringAssert.Contains("no bright title text", Status);
            CollectionAssert.AreEqual(mask, (int[])Get("mask"));

            Assert.IsFalse(Screenshot((x, y) => (byte)shade));
            CollectionAssert.AreEqual(saved, File.ReadAllBytes(bin));
            Assert.AreSame(inMemory, Get("refGray"));
        }

        [Test]
        public void The_Reason_Stays_Up_While_The_Preview_Samples()
        {
            Capture((x, y) => 0);

            type.GetProperty("Status").GetSetMethod(true).Invoke(watcher, new object[] { "waiting to see it" });

            StringAssert.Contains("no bright title text", Status);
        }

        [Test]
        public void A_Capture_With_A_Title_Still_Calibrates()
        {
            Capture((x, y) => Title(x, y));

            Assert.IsTrue(File.Exists(bin));
            Assert.IsFalse(BuiltIn(watcher));
            StringAssert.StartsWith("calibrated", Status);
        }

        [Test]
        public void The_Built_In_Picture_Itself_Is_Accepted()
        {
            File.WriteAllBytes(Path.Combine(dir, "shot.png"), Resources.Load<TextAsset>("stop_ref_default").bytes);

            Assert.IsTrue(CalibrateFromShot());
        }

        [Test]
        public void Use_Built_In_Removes_The_Calibration_Also_After_A_Restart()
        {
            Assert.IsTrue(Screenshot((x, y) => Title(x, y)));
            byte[] custom = File.ReadAllBytes(bin);

            type.GetMethod("UseBuiltIn").Invoke(watcher, null);

            Assert.IsTrue(BuiltIn(watcher));
            Assert.IsFalse(File.Exists(bin));
            CollectionAssert.AreEqual(custom, File.ReadAllBytes(bin + ".old"));

            Component restarted = NewWatcher();
            Assert.IsTrue(BuiltIn(restarted));
        }

        [Test]
        public void Bright_Letters_Without_Contrast_Are_Refused()
        {
            Assert.IsFalse(Screenshot((x, y) => Title(x, y) == 250 ? (byte)250 : (byte)220));
            Assert.IsTrue(BuiltIn(watcher));
        }

        [Test]
        public void A_Whole_Box_Reference_Needs_Something_Bright_But_Not_All_Over()
        {
            object settings = Get("settings");
            settings.GetType().GetField("maskBright").SetValue(settings, 0);

            Assert.IsFalse(Screenshot((x, y) => 20));
            Assert.IsFalse(Screenshot((x, y) => 255));
            Assert.IsTrue(Screenshot((x, y) => Title(x, y)));
        }

        [Test]
        public void Calibrate_Drops_The_Last_Message()
        {
            Capture((x, y) => 0);

            type.GetMethod("CalibrateIn").Invoke(watcher, new object[] { 5f });
            type.GetProperty("Status").GetSetMethod(true).Invoke(watcher, new object[] { "Calibrating in 5s" });

            Assert.AreEqual("Calibrating in 5s", Status);
        }

        [Test]
        public void A_Screenshot_Drops_The_Capture_Notice()
        {
            Capture((x, y) => Title(x, y));

            Screenshot((x, y) => Title(x, y));
            type.GetMethod("Update", Hidden).Invoke(watcher, null); // the next frame refreshes the live status

            Assert.AreNotEqual("calibrated - saved stop_ref.png", Status);
        }

        [Test]
        public void Use_Built_In_Stops_A_Countdown_And_Starts_The_Watch_Over()
        {
            AllowDestroy();
            type.GetMethod("CalibrateIn").Invoke(watcher, new object[] { 5f });
            type.GetField("stage", Hidden).SetValue(watcher, 1);

            type.GetMethod("UseBuiltIn").Invoke(watcher, null);

            Assert.AreEqual(-1f, (float)Get("calibrateAt"));
            Assert.AreEqual(0, Get("stage"));
        }

        // builds the real Stop watcher card and clicks its button
        [Test]
        public void The_Card_Button_Uses_The_Built_In_Reference()
        {
            Assert.IsTrue(Screenshot((x, y) => Title(x, y)));
            Card();

            var buttons = Array.FindAll(host.GetComponentsInChildren<Button>(true), b => b.name == "Use built-inButton");
            Assert.AreEqual(1, buttons.Length);
            buttons[0].onClick.Invoke();

            Assert.IsTrue(BuiltIn(watcher));
            Assert.IsFalse(File.Exists(bin));
        }

        // merged with #183: the card keeps the screenshot outcome, so the watcher must not show it as its Status as well
        [TestCase(true, TestName = "An_Accepted_Screenshot_Is_Reported_Once")]
        [TestCase(false, TestName = "A_Refused_Screenshot_Is_Reported_Once")]
        public void Screenshot_Outcome_Is_Reported_Once(bool accepted)
        {
            Assert.AreEqual(accepted, Screenshot((x, y) => accepted ? Title(x, y) : (byte)20)); // writes shot.png
            object ui = Card();

            AllowDestroy();
            app.GetType().GetMethod("UseScreenshot", Hidden).Invoke(app, new[] { ui, Path.Combine(dir, "shot.png") });

            var text = ((Text)ui.GetType().GetField("info").GetValue(ui)).text;
            var note = (string)ui.GetType().GetField("note").GetValue(ui);
            Assert.AreEqual(1, text.Split(new[] { note }, StringSplitOptions.None).Length - 1, text);
        }

        [Test]
        public void Use_Built_In_Drops_The_Screenshot_Message()
        {
            object ui = Card();
            ui.GetType().GetField("note").SetValue(ui, "calibrated from shot.png");

            AllowDestroy();
            Array.Find(host.GetComponentsInChildren<Button>(true), b => b.name == "Use built-inButton").onClick.Invoke();

            Assert.IsNull(ui.GetType().GetField("note").GetValue(ui));
        }

        // ---- helpers

        Component app;

        // the real Stop watcher card
        object Card()
        {
            Type appType = Type.GetType("BPChecklist.ChecklistApp, Assembly-CSharp", true);
            app = host.AddComponent(appType);
            appType.GetField("font", Hidden).SetValue(app, Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
            appType.GetField("stopWatcher", Hidden).SetValue(app, watcher);
            appType.GetMethod("BuildWatcherCard", Hidden).Invoke(app, new object[] { host.transform, "Stop watcher", "", "Auto stop", watcher });
            return ((System.Collections.IList)appType.GetField("watcherUis", Hidden).GetValue(app))[0];
        }

        // as at start-up: the saved calibration if there is one, else the shipped picture
        Component NewWatcher()
        {
            AllowDestroy();
            Component w = host.AddComponent(type);
            Type settingsType = type.GetNestedType("Settings", BindingFlags.NonPublic);
            object settings = Activator.CreateInstance(settingsType, true);
            Action<string, object> put = (name, value) => settingsType.GetField(name).SetValue(settings, value);
            put("relW", 1f); put("relH", 1f); put("maskBright", 225); put("minContrast", 50);
            type.GetField("settings", Hidden).SetValue(w, settings);
            type.GetField("dataDir", Hidden).SetValue(w, dir);
            type.GetProperty("WatchName").GetSetMethod(true).Invoke(w, new object[] { "stop" });
            type.GetMethod("LoadReference", Hidden).Invoke(w, null);
            type.GetMethod("UseBuiltInReferenceIfNone").Invoke(w, new object[] { "stop_ref_default" });
            return w;
        }

        // white upright strokes on a dark ground
        static byte Title(int x, int y) { return (byte)(y > 30 && y < 70 && x > 20 && x < 180 && x % 20 < 8 ? 250 : 30); }

        // the watcher calls Destroy, which edit mode logs as an error (set per test body: SetUp does not carry over)
        static void AllowDestroy() { UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true; }

        void Capture(Func<int, int, byte> shade)
        {
            AllowDestroy();
            var bgra = new byte[W * H * 4];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                    for (int c = 0; c < 3; c++) bgra[(y * W + x) * 4 + c] = shade(x, y);
            type.GetMethod("UseCapture", Hidden).Invoke(watcher, new object[] { bgra, W, H });
        }

        bool Screenshot(Func<int, int, byte> shade)
        {
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    byte v = shade(x, y);
                    tex.SetPixel(x, H - 1 - y, new Color32(v, v, v, 255));
                }
            File.WriteAllBytes(Path.Combine(dir, "shot.png"), tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            return CalibrateFromShot();
        }

        bool CalibrateFromShot()
        {
            AllowDestroy();
            var args = new object[] { Path.Combine(dir, "shot.png"), null };
            return (bool)type.GetMethod("CalibrateFromScreenshot").Invoke(watcher, args);
        }

        bool BuiltIn(Component w) { return (bool)type.GetProperty("UsingBuiltInReference").GetValue(w); }

        string Status { get { return (string)type.GetProperty("Status").GetValue(watcher); } }

        object Get(string field) { return type.GetField(field, Hidden).GetValue(watcher); }
    }
}
