using System;
using System.Collections;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace BPChecklist.Tests
{
    // #183: the outcome of "Use screenshot" stays on the Stop watcher card while the watcher keeps rewriting its Status.
    // ChecklistApp and RegionWatcher are in Assembly-CSharp, which this assembly can't reference, so they are driven by reflection.
    public class ScreenshotMessageTests
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

        Type appType, watcherType, uiType;
        string dir, path;
        GameObject host;
        Component app, watcher;
        object ui, settings;
        Text info;

        [SetUp]
        public void SetUp()
        {
            dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            path = Path.Combine(dir, "stop_screenshot.png");

            appType = Type.GetType("BPChecklist.ChecklistApp, Assembly-CSharp", true);
            watcherType = Type.GetType("BPChecklist.RegionWatcher, Assembly-CSharp", true);
            uiType = appType.GetNestedType("WatcherUi", BindingFlags.NonPublic);
            host = new GameObject("ScreenshotMessageTests", typeof(RectTransform));
            app = host.AddComponent(appType);
            watcher = host.AddComponent(watcherType);
            info = new GameObject("WatchInfo", typeof(RectTransform)).AddComponent<Text>();
            info.transform.SetParent(host.transform);

            settings = Activator.CreateInstance(watcherType.GetNestedType("Settings", BindingFlags.NonPublic), true);
            SetBox(0.5f);
            watcherType.GetField("settings", Hidden).SetValue(watcher, settings);
            watcherType.GetField("dataDir", Hidden).SetValue(watcher, dir);
            watcherType.GetProperty("WatchName").GetSetMethod(true).Invoke(watcher, new object[] { "stop" });

            ui = Activator.CreateInstance(uiType, true);
            uiType.GetField("w").SetValue(ui, watcher);
            uiType.GetField("info").SetValue(ui, info);
            ((IList)appType.GetField("watcherUis", Hidden).GetValue(app)).Add(ui);
            appType.GetField("settingsGo", Hidden).SetValue(app, host);
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(host);
            Directory.Delete(dir, true);
        }

        [Test]
        public void A_Missing_File_Is_Reported_Until_The_Panel_Is_Done_With_It()
        {
            UseScreenshot();
            AssertShownAfterTheNextRefresh("put a screenshot of the game window at " + path);
        }

        [Test]
        public void An_Image_That_Does_Not_Decode_Is_Reported()
        {
            File.WriteAllText(path, "not a picture");
            UseScreenshot();
            AssertShownAfterTheNextRefresh("could not read stop_screenshot.png");
        }

        [Test]
        public void A_File_That_Cannot_Be_Opened_Is_Reported()
        {
            File.WriteAllText(path, "locked");
            using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) UseScreenshot();
            AssertShownAfterTheNextRefresh("could not read stop_screenshot.png");
        }

        [Test]
        public void A_Box_In_Pixels_Is_Reported()
        {
            SetBox(0f);
            UseScreenshot();
            AssertShownAfterTheNextRefresh("the box must be set as fractions of the window");
        }

        [Test]
        public void A_Calibration_Is_Reported()
        {
            var tex = new Texture2D(64, 64, TextureFormat.RGBA32, false);
            // #179 refuses a picture without title text: dark, with a bright block in the watched top-left box
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++) tex.SetPixel(x, y, y >= 52 && x < 20 ? Color.white : Color.black);
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);

            UseScreenshot();

            AssertShownAfterTheNextRefresh("calibrated from stop_screenshot.png (32 x 32 box of a 64 x 64 screenshot)");
        }

        [Test]
        public void Calibrating_Again_Drops_The_Old_Message()
        {
            UseScreenshot();
            appType.GetMethod("Calibrate", Hidden).Invoke(app, new[] { ui });

            Refresh("Calibrating in 5s");

            Assert.AreEqual("Calibrating in 5s", info.text);
        }

        // merged with #181: the card shows the screenshot outcome and an unreadable settings file together
        [Test]
        public void The_Message_Does_Not_Hide_A_Settings_Problem()
        {
            File.WriteAllText(Path.Combine(dir, "watch_stop.json"), "{ broken");
            LogAssert.ignoreFailingMessages = true;
            watcherType.GetMethod("LoadSettings", Hidden).Invoke(watcher, new[] { settings });
            var problem = (string)watcherType.GetProperty("SettingsProblem").GetValue(watcher, null);
            Assert.IsNotNull(problem);

            UseScreenshot();

            AssertShownAfterTheNextRefresh("put a screenshot of the game window at " + path);
            StringAssert.Contains("match 0.10 (needs 0.60)\n" + problem, info.text);
        }

        // builds the real Stop watcher card: its two buttons must go through the code tested above
        [Test]
        public void The_Card_Buttons_Keep_And_Drop_The_Message()
        {
            appType.GetField("font", Hidden).SetValue(app, Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
            appType.GetField("stopWatcher", Hidden).SetValue(app, watcher);
            ((IList)appType.GetField("watcherUis", Hidden).GetValue(app)).Clear();
            appType.GetMethod("BuildWatcherCard", Hidden).Invoke(app, new object[] { host.transform, "Stop watcher", "", "Auto stop", watcher });
            info = (Text)uiType.GetField("info").GetValue(((IList)appType.GetField("watcherUis", Hidden).GetValue(app))[0]);
            LogAssert.ignoreFailingMessages = true;   // the watcher's Destroy calls complain in EditMode

            Click("Use screenshot");
            Refresh("match 0.10 (needs 0.60)");
            StringAssert.Contains("stop_screenshot.png", info.text);
            StringAssert.EndsWith("match 0.10 (needs 0.60)", info.text);

            Click("Calibrate (5 s countdown)");
            Refresh("Calibrating in 5s");
            Assert.AreEqual("Calibrating in 5s", info.text);
        }

        void Click(string label)
        {
            foreach (var button in host.GetComponentsInChildren<Button>(true))
                if (button.name == label + "Button") { button.onClick.Invoke(); return; }
            Assert.Fail("no button " + label);
        }

        void SetBox(float size)
        {
            foreach (var name in new[] { "relW", "relH" }) settings.GetType().GetField(name).SetValue(settings, size);
        }

        void UseScreenshot()
        {
            LogAssert.ignoreFailingMessages = true;   // the watcher's Destroy calls complain in EditMode
            appType.GetMethod("UseScreenshot", Hidden).Invoke(app, new[] { ui, path });
        }

        // the watcher has sampled again, then the panel refreshes
        void Refresh(string status)
        {
            watcherType.GetProperty("Status").GetSetMethod(true).Invoke(watcher, new object[] { status });
            var throttle = appType.GetField("infoThrottle", Hidden);
            throttle.FieldType.GetMethod("Reset").Invoke(throttle.GetValue(app), null);
            appType.GetMethod("RefreshSettingsLive", Hidden).Invoke(app, null);
        }

        void AssertShownAfterTheNextRefresh(string message)
        {
            Refresh("match 0.10 (needs 0.60)");
            StringAssert.Contains(message, info.text);
            StringAssert.Contains("match 0.10 (needs 0.60)", info.text);
        }
    }
}
