using System;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace BPChecklist.Tests
{
    // ChecklistApp is in Assembly-CSharp, which this assembly can't reference, so the header is built by reflection.
    // Awake never runs in edit mode: no files, no readers, no web requests.
    public class TimerRedrawTests
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        const string Untouched = "untouched";

        Type appType;
        GameObject host;
        Component app;
        ProgressData progress;
        RectTransform header;

        [SetUp]
        public void SetUp()
        {
            appType = Type.GetType("BPChecklist.ChecklistApp, Assembly-CSharp", true);
            host = new GameObject("TimerRedrawTests", typeof(RectTransform), typeof(Canvas));
            app = host.AddComponent(appType);
            progress = new ProgressData();
            Set("font", Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
            Set("progress", progress);
            var best = new PersonalBest { rta = 100.5 };
            string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            File.WriteAllText(path, "{}");
            var pbFile = new PbFile(path, json => best, value => "{}");
            pbFile.Load();
            File.Delete(path);
            Set("pbFile", pbFile);

            appType.GetMethod("BuildHeader", Hidden).Invoke(app, new object[] { host.transform });
            header = (RectTransform)host.transform.Find("Header");
        }

        [TearDown]
        public void TearDown() { UnityEngine.Object.DestroyImmediate(host); }

        [TestCase("Timer")]
        [TestCase("Igt")]
        public void A_Clock_Has_A_Canvas_Of_Its_Own(string name)
        {
            Assert.IsNotNull(header.Find(name).GetComponent<Canvas>());
        }

        [Test]
        public void The_Pb_Line_Is_Not_Written_Again_Within_The_Same_Second()
        {
            At(10.6, "UpdateTimerText");
            Label("PersonalBest").text = Untouched;
            At(11.4, "TickTimerText");   // 89.9 and 89.1 s short of the PB: the same second
            Assert.AreEqual(Untouched, Label("PersonalBest").text);
            StringAssert.StartsWith("0:11.", Label("Timer").text);   // the clock itself still moves
        }

        [Test]
        public void The_Pb_Line_Turns_Over_With_The_Seconds_Past_The_Pb()
        {
            At(100.2, "UpdateTimerText");
            Assert.AreEqual("PB 1:40", Label("PersonalBest").text);
            At(100.7, "TickTimerText");  // the same second of the run, but now past the PB
            Assert.AreEqual("PB +0:00", Label("PersonalBest").text);
            At(101.6, "TickTimerText");
            Assert.AreEqual("PB +0:01", Label("PersonalBest").text);
        }

        void At(double seconds, string method)
        {
            progress.rta = seconds;
            appType.GetMethod(method, Hidden).Invoke(app, null);
        }

        Text Label(string name) { return header.Find(name).GetComponent<Text>(); }

        void Set(string field, object value) { appType.GetField(field, Hidden).SetValue(app, value); }
    }
}
