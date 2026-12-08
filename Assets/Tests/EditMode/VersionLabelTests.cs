using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace BPChecklist.Tests
{
    // ChecklistApp and the build stamp are in assemblies this one can't reference, so they are driven by reflection.
    public class VersionLabelTests
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

        Type appType;
        GameObject host;
        Component app;
        string folder;

        [SetUp]
        public void SetUp()
        {
            appType = Type.GetType("BPChecklist.ChecklistApp, Assembly-CSharp", true);
            host = new GameObject("VersionLabelTests", typeof(RectTransform));
            app = host.AddComponent(appType);

            Set("font", Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
            Set("def", new ChecklistDefinition());
            Set("progress", new ProgressData { collapsed = new List<string>() });
            Set("badChecklist", true);
            Set("pbFile", new PbFile(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")), json => null, best => ""));

            Type srcType = Type.GetType("BPChecklist.SpeedrunComClient, Assembly-CSharp", true);
            Component src = host.AddComponent(srcType);
            srcType.GetProperty("Settings").SetValue(src, new SrcSettings(), null);
            srcType.GetProperty("Result").SetValue(src, new SrcResult(), null);
            Set("src", src);
            Component monitor = AddComponent("monitor", "BPChecklist.BPSaveMonitor");
            FieldInfo settings = monitor.GetType().GetField("settings", Hidden); // set by Awake, which doesn't run here
            settings.SetValue(monitor, Activator.CreateInstance(settings.FieldType, true));
            AddComponent("igt", "BPChecklist.IgtReader");
            AddComponent("stopWatcher", "BPChecklist.RegionWatcher");

            folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(host);
            foreach (var file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
                File.SetAttributes(file, FileAttributes.Normal); // git's object files are read-only
            Directory.Delete(folder, true);
        }

        [TestCase("b5b2704", "v1.1.0 (b5b2704)")]
        [TestCase("b5b2704\n", "v1.1.0 (b5b2704)")]
        [TestCase("", "v1.1.0")]
        [TestCase(null, "v1.1.0")]
        public void The_Label_Names_The_Version_And_The_Commit(string commit, string label)
        {
            Assert.AreEqual(label, VersionLabel.Format("1.1.0", commit));
        }

        [Test]
        public void Settings_Shows_The_Version_Of_This_Build()
        {
            Call("BuildUI");
            Call("OpenSettings");

            Assert.AreEqual("v" + Application.version, VersionTexts()[0].text);
        }

        [Test]
        public void The_Stream_View_Has_No_Version_Label()
        {
            Set("compact", true);

            Call("BuildUI");

            Assert.IsEmpty(VersionTexts());
        }

        [Test]
        public void The_Build_Stamp_Is_The_Commit_Checked_Out()
        {
            Git("init -q");
            Git("-c user.name=t -c user.email=t@example.com -c commit.gpgsign=false commit -q --allow-empty -m one");
            string head = Git("rev-parse HEAD");

            string stamp = ReadCommit(folder);

            Assert.AreEqual(head.Substring(0, 7), stamp);
        }

        [Test]
        public void The_Build_Stamp_Is_Empty_Outside_A_Repository()
        {
            Assert.AreEqual("", ReadCommit(folder));
        }

        List<Text> VersionTexts()
        {
            var found = new List<Text>(host.GetComponentsInChildren<Text>(true));
            found.RemoveAll(text => text.name != "Version");
            return found;
        }

        static string ReadCommit(string folder)
        {
            Type stamp = Type.GetType("BPChecklist.EditorTools.BuildCommitStamp, Assembly-CSharp-Editor", true);
            return (string)stamp.GetMethod("ReadCommit").Invoke(null, new object[] { folder });
        }

        string Git(string arguments)
        {
            var start = new ProcessStartInfo("git", arguments)
            {
                WorkingDirectory = folder,
                UseShellExecute = false,
                RedirectStandardOutput = true
            };
            using (var git = Process.Start(start))
            {
                string output = git.StandardOutput.ReadToEnd();
                git.WaitForExit();
                Assert.AreEqual(0, git.ExitCode, "git " + arguments);
                return output.Trim();
            }
        }

        Component AddComponent(string field, string type)
        {
            Component component = host.AddComponent(Type.GetType(type + ", Assembly-CSharp", true));
            Set(field, component);
            return component;
        }

        void Set(string field, object value) { appType.GetField(field, Hidden).SetValue(app, value); }

        void Call(string method, params object[] args) { appType.GetMethod(method, Hidden).Invoke(app, args); }
    }
}
