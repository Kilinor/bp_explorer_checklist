using System;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace BPChecklist.Tests
{
    // #180, through the app's own Pause/Resume button and stop: which runs may replace the PB.
    // ChecklistApp is in Assembly-CSharp, so it is driven by reflection. badChecklist stops Save; pb.json is a temp file.
    public class SegmentedRunTests
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

        Type appType;
        GameObject host;
        Component app;
        PbFile pbFile;
        string pbPath;

        [SetUp]
        public void SetUp()
        {
            appType = Type.GetType("BPChecklist.ChecklistApp, Assembly-CSharp", true);
            pbPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json");
            Launch(new ProgressData());
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(host);
            foreach (var path in Directory.GetFiles(Path.GetTempPath(), Path.GetFileName(pbPath) + "*")) File.Delete(path);
        }

        [Test]
        public void A_Run_With_Valid_Breaks_And_A_Short_Last_Section_Becomes_The_Pb()
        {
            Tap();                       // start
            BreakAt(7200);               // exactly 2 hours: one tap
            BreakAt(14400);
            Clock(14500);
            Finish();

            Assert.IsNotNull(pbFile.Best, "a validly segmented run updates the PB");
            Assert.AreEqual(14500, pbFile.Best.rta, 1.0);
            Assert.AreEqual("NEW PB", Label("pbText"));
            Assert.AreEqual("Segmented (2 breaks)", Label("breaksText"));
        }

        [Test]
        public void A_Pause_Just_Under_Two_Hours_Takes_Two_Taps_And_Leaves_The_Pb_Alone()
        {
            Tap();
            Clock(7199);

            Tap();
            Assert.IsTrue(Running, "the first tap only warns");
            Assert.IsFalse(Progress.wasPaused);
            Assert.AreEqual("Sure?", StartLabel);
            Assert.AreEqual((Color)appType.GetField("DangerColor", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null), StartFill);
            StringAssert.Contains("unofficial", Label("pauseHintText"));
            StringAssert.Contains("Save and Quit to the main title first, then pause.", Label("pauseHintText"));

            Tap();
            Assert.IsFalse(Running);
            Assert.IsTrue(Progress.wasPaused);
            Assert.AreEqual("Resume", StartLabel);
            Assert.AreEqual("", Label("pauseHintText"));

            Tap();
            Finish();
            Assert.IsNull(pbFile.Best, "an unofficial run must not update the PB");
            Assert.AreEqual("Unofficial (paused)", Label("pbText"));
            Assert.AreEqual("", Label("breaksText"));
        }

        [Test]
        public void A_Second_Break_Too_Early_Is_Unofficial()
        {
            Tap();
            BreakAt(7200);
            Clock(14399);
            Tap();
            Tap();
            Tap();
            Finish();

            Assert.IsNull(pbFile.Best);
            Assert.AreEqual("Unofficial (paused)", Label("pbText"));
        }

        [Test]
        public void The_Message_Shows_Once_A_Pause_Would_Be_A_Break()
        {
            Tap();
            Clock(7199);
            Call("UpdatePauseHint");
            Assert.AreEqual("", Label("pauseHintText"));

            Clock(7200);
            Call("UpdatePauseHint");
            Assert.AreEqual("Save and Quit to the main title first, then pause.", Label("pauseHintText"));
        }

        [Test]
        public void Finishing_While_Paused_Is_Unofficial_Even_On_A_Valid_Break()
        {
            Tap();
            Clock(7200);
            Tap();
            Finish();

            Assert.IsNull(pbFile.Best);
            Assert.AreEqual("Unofficial (paused)", Label("pbText"));
        }

        [TestCase(7199, true)]
        [TestCase(7200, false)]
        public void A_Run_Resumed_After_A_Restart_Is_Judged_By_Its_Last_Saved_Time(int saved, bool unofficial)
        {
            Tap();
            Clock(saved);
            Relaunch(JsonUtility.ToJson(Progress)); // closed with the clock running: no Pause

            Tap();
            Assert.AreEqual(unofficial, Progress.wasPaused);
            Assert.AreEqual(unofficial ? 0 : 1, Progress.breaks);
            Finish();
            Assert.AreEqual(unofficial, pbFile.Best == null);
        }

        [Test]
        public void A_Break_Survives_A_Restart_And_Resume_Does_Not_Count_It_Twice()
        {
            Tap();
            Clock(7200);
            Tap();
            Relaunch(JsonUtility.ToJson(Progress));

            Tap();
            Finish();

            Assert.AreEqual(1, Progress.breaks);
            Assert.IsNotNull(pbFile.Best);
            Assert.AreEqual("Segmented (1 break)", Label("breaksText"));
        }

        [Test]
        public void The_Warning_Expires_And_The_Next_Tap_Only_Warns_Again()
        {
            Tap();
            Clock(100);
            Tap();
            Set("pauseArmedUntil", -1f); // 3 seconds later
            Call("Update");

            Assert.AreEqual("Pause", StartLabel);
            Tap();
            Assert.IsTrue(Running);
            Assert.IsFalse(Progress.wasPaused);
        }

        [Test]
        public void The_Status_Line_Asks_To_Confirm_The_Pause()
        {
            Tap();
            Clock(100);
            Tap();
            Call("UpdateStatusLine"); // badChecklist is set here: the question still wins, as for Reset

            Assert.AreEqual("Confirm pause", Label("statusText"));
        }

        [Test]
        public void The_List_Makes_Room_For_The_Message()
        {
            Tap();
            Assert.AreEqual(50f, ListBottom);
            Clock(100);
            Tap();
            Assert.AreEqual(82f, ListBottom, "two-line warning");
            Tap();
            Assert.AreEqual(50f, ListBottom);
        }

        [Test]
        public void An_Unofficial_Run_Pauses_On_One_Tap_With_No_Message()
        {
            Tap();
            Clock(100);
            Tap();
            Tap();                       // paused early
            Tap();                       // resumed
            Clock(8000);
            Call("UpdatePauseHint");
            Assert.AreEqual("", Label("pauseHintText"));

            Clock(200);
            Tap();
            Assert.IsFalse(Running, "nothing left to lose");
        }

        [Test]
        public void Finishing_Disarms_The_Warning()
        {
            Tap();
            Clock(100);
            Tap();
            Finish();

            Assert.AreEqual("Finished", StartLabel);
            Assert.AreEqual("", Label("pauseHintText"));
        }

        [Test]
        public void Reset_Disarms_The_Warning_And_Clears_The_Breaks()
        {
            Tap();
            BreakAt(7200);
            Clock(7300);
            Tap();                       // armed
            Call("OnResetClicked");
            Call("OnResetClicked");

            Assert.AreEqual("Start", StartLabel);
            Assert.AreEqual("", Label("pauseHintText"));
            Assert.AreEqual(0, Progress.breaks);
            Assert.AreEqual(0.0, Progress.sectionStart);
        }

        // an older progress.json has no breaks, sectionStart or onBreak
        [TestCase(@"{""elapsed"":9000,""rta"":9000,""wasPaused"":true}", true)]
        [TestCase(@"{""elapsed"":9000,""rta"":9000,""wasPaused"":false}", false)]
        public void An_Older_Progress_File_Loads(string json, bool unofficial)
        {
            Relaunch(json);

            Tap();
            Finish();

            Assert.AreEqual(unofficial, pbFile.Best == null);
        }

        [Test]
        public void A_Crash_After_A_Break_And_Resume_Is_Judged_Again()
        {
            Tap();
            BreakAt(7200);
            Clock(7300);
            Relaunch(JsonUtility.ToJson(Progress)); // closed 100 s into the second section

            Tap();
            Assert.IsTrue(Progress.wasPaused);
            Finish();
            Assert.IsNull(pbFile.Best);
        }

        [Test]
        public void The_Segmented_Note_Is_Only_For_A_Finished_Official_Run()
        {
            Tap();
            BreakAt(7200);
            Call("UpdatePbText");
            Assert.AreEqual("", Label("breaksText"), "still running");

            Clock(7300);
            Tap();
            Tap();                       // paused too early
            Tap();
            Finish();
            Assert.AreEqual("", Label("breaksText"), "unofficial");
        }

        [Test]
        public void The_Message_Appears_By_Itself_While_Running()
        {
            Tap();
            Clock(7200);
            Call("Update");

            Assert.AreEqual("Save and Quit to the main title first, then pause.", Label("pauseHintText"));
        }

        [Test]
        public void A_Pause_Is_Judged_On_The_Running_Clock_Not_The_Last_Saved_Time()
        {
            Tap();
            Clock(7199.99);              // last saved just short of 2 hours
            Set("rtaClock", System.Diagnostics.Stopwatch.StartNew());
            System.Threading.Thread.Sleep(30);

            Call("UpdatePauseHint");
            Assert.AreEqual("Save and Quit to the main title first, then pause.", Label("pauseHintText"));

            Tap();
            Assert.IsFalse(Running, "a break takes one tap");
            Assert.AreEqual(1, Progress.breaks);
            Assert.IsFalse(Progress.wasPaused);
        }

        [Test]
        public void A_Run_Started_After_A_Reset_During_A_Break_Is_Judged_Again()
        {
            Tap();
            Clock(7200);
            Tap();                       // on a break
            Call("OnResetClicked");
            Call("OnResetClicked");

            Tap();
            Clock(100);
            Relaunch(JsonUtility.ToJson(Progress)); // closed long before 2 hours
            Tap();

            Assert.IsTrue(Progress.wasPaused);
        }

        [Test]
        public void No_Message_After_A_Finish_While_The_Clock_Is_Stopped()
        {
            Tap();
            Clock(7200);
            Finish();
            Call("UpdatePauseHint");

            Assert.AreEqual("", Label("pauseHintText"));
        }

        // ---- helpers

        void Launch(ProgressData progress)
        {
            host = new GameObject("SegmentedRunTests", typeof(RectTransform));
            app = host.AddComponent(appType);
            Set("font", Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
            Set("progress", progress);
            Set("badChecklist", true);
            pbFile = new PbFile(pbPath, json => JsonUtility.FromJson<PersonalBest>(json), best => JsonUtility.ToJson(best));
            pbFile.Load();
            Set("pbFile", pbFile);

            Type srcType = Type.GetType("BPChecklist.SpeedrunComClient, Assembly-CSharp", true);
            Component src = host.AddComponent(srcType);
            srcType.GetProperty("Settings").SetValue(src, new SrcSettings(), null);
            srcType.GetProperty("Result").SetValue(src, new SrcResult(), null);
            Set("src", src);
            Set("stopWatcher", host.AddComponent(Type.GetType("BPChecklist.RegionWatcher, Assembly-CSharp", true)));
            Set("igt", host.AddComponent(Type.GetType("BPChecklist.IgtReader, Assembly-CSharp", true)));

            Call("BuildHeader", host.transform);
            Set("def", new ChecklistDefinition());
            Call("BuildControls", host.transform);
            Call("BuildList", host.transform);
        }

        void Relaunch(string json)
        {
            UnityEngine.Object.DestroyImmediate(host);
            Launch(JsonUtility.FromJson<ProgressData>(json));
        }

        void Tap() { Call("OnStartPauseClicked"); }

        // puts a running run at this real time (and a non-zero run time: at 0 the button would Start a new run)
        void Clock(double rta)
        {
            Progress.rta = rta;
            Progress.elapsed = (float)rta;
            Set("rtaClock", new System.Diagnostics.Stopwatch());
        }

        // one tap pauses, one resumes
        void BreakAt(double rta)
        {
            Clock(rta);
            Tap();
            Assert.IsFalse(Running, "a break takes one tap");
            Assert.AreEqual("", Label("pauseHintText"), "no message while on a break");
            Tap();
            Assert.IsTrue(Running);
            Assert.IsFalse(Progress.wasPaused);
        }

        void Finish() { Call("StopRun", 0f); }

        bool Running { get { return (bool)Get("running"); } }

        ProgressData Progress { get { return (ProgressData)Get("progress"); } }

        string Label(string field) { return ((Text)Get(field)).text; }

        float ListBottom { get { return ((RectTransform)((ScrollRect)Get("scroll")).transform).offsetMin.y; } }

        Color StartFill
        {
            get
            {
                object button = Get("startBtn");
                return ((Button)button.GetType().GetField("button").GetValue(button)).colors.normalColor;
            }
        }

        string StartLabel
        {
            get
            {
                object button = Get("startBtn");
                return ((Text)button.GetType().GetField("label").GetValue(button)).text;
            }
        }

        object Get(string field) { return appType.GetField(field, Hidden).GetValue(app); }

        void Set(string field, object value) { appType.GetField(field, Hidden).SetValue(app, value); }

        void Call(string method, params object[] args) { appType.GetMethod(method, Hidden).Invoke(app, args); }
    }
}
