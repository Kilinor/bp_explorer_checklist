using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BPChecklist.Tests
{
    public class MemoryLeakTests
    {
        const BindingFlags HiddenInstance = BindingFlags.Instance | BindingFlags.NonPublic;
        const BindingFlags HiddenStatic = BindingFlags.Static | BindingFlags.NonPublic;

        GameObject host;

        [TearDown]
        public void TearDown()
        {
            if (host != null) UnityEngine.Object.DestroyImmediate(host);
            host = null;
        }

        [Test]
        public void IgtDiscovery_Reuses_Scan_Buffers_Across_Calls()
        {
            var mem = new FakeMemory(0x100000, 0x2000);
            mem.PutAscii(0x100100, "StatsLogger\0");
            mem.PutLong(0x100200, 0x100100);
            byte[] needle = Encoding.ASCII.GetBytes("StatsLogger\0");
            var targets = new HashSet<long> { 0x100100 };

            IgtDiscovery.FindBytes(mem, needle, null);
            IgtDiscovery.FindWords(mem, targets, true, null);

            byte[] scanBytes = (byte[])typeof(IgtDiscovery).GetField("tlsScanBytes", HiddenStatic).GetValue(null);
            long[] scanWords = (long[])typeof(IgtDiscovery).GetField("tlsScanWords", HiddenStatic).GetValue(null);
            Assert.IsNotNull(scanBytes);
            Assert.IsNotNull(scanWords);

            for (int i = 0; i < 10; i++)
            {
                IgtDiscovery.FindBytes(mem, needle, null);
                IgtDiscovery.FindWords(mem, targets, true, null);
            }

            Assert.AreSame(scanBytes, typeof(IgtDiscovery).GetField("tlsScanBytes", HiddenStatic).GetValue(null));
            Assert.AreSame(scanWords, typeof(IgtDiscovery).GetField("tlsScanWords", HiddenStatic).GetValue(null));
        }

        [Test]
        public void MonoClassReader_Reuses_Scratch_Buffers_Across_Resolve()
        {
            var mem = new FakeMemory(0x200000, 0x2000);
            mem.PutAscii(0x200100, "StatsLogger\0");
            mem.PutAscii(0x200120, "_recordTimer\0");
            mem.PutLong(0x200400, 0x200400);
            mem.PutLong(0x200448, 0x200100);
            mem.PutLong(0x200450, 0x20010B);
            mem.PutInt(0x200458, 0x02000001);
            mem.PutLong(0x200498, 0x200800);
            mem.PutLong(0x200800, 0x200900);
            mem.PutLong(0x200808, 0x200120);
            mem.PutLong(0x200810, 0x200400);
            mem.PutInt(0x200818, 0xB0);

            var cls = MonoClassReader.Inspect(mem, 0x200448);
            MonoClassReader.Resolve(mem, cls);

            byte[] clsBuf = (byte[])typeof(MonoClassReader).GetField("tlsClass", HiddenStatic).GetValue(null);
            byte[] buf4 = (byte[])typeof(MonoClassReader).GetField("tls4", HiddenStatic).GetValue(null);
            byte[] asciiBuf = (byte[])typeof(MonoClassReader).GetField("tlsAscii", HiddenStatic).GetValue(null);
            StringBuilder sb = (StringBuilder)typeof(MonoClassReader).GetField("tlsSb", HiddenStatic).GetValue(null);

            for (int i = 0; i < 10; i++)
            {
                cls.Fields.Clear();
                MonoClassReader.Resolve(mem, cls);
            }

            Assert.AreSame(clsBuf, typeof(MonoClassReader).GetField("tlsClass", HiddenStatic).GetValue(null));
            Assert.AreSame(buf4, typeof(MonoClassReader).GetField("tls4", HiddenStatic).GetValue(null));
            Assert.AreSame(asciiBuf, typeof(MonoClassReader).GetField("tlsAscii", HiddenStatic).GetValue(null));
            Assert.AreSame(sb, typeof(MonoClassReader).GetField("tlsSb", HiddenStatic).GetValue(null));
        }

        [Test]
        public void RegionWatcher_Skips_Sampling_When_Disarmed_And_Not_Previewing()
        {
            Type watcherType = Type.GetType("BPChecklist.RegionWatcher, Assembly-CSharp", true);
            host = new GameObject("RegionWatcherSkipTest");
            Component watcher = host.AddComponent(watcherType);

            object settings = Activator.CreateInstance(watcherType.GetNestedType("Settings", BindingFlags.NonPublic), true);
            watcherType.GetField("settings", HiddenInstance).SetValue(watcher, settings);
            watcherType.GetField("nextSample", HiddenInstance).SetValue(watcher, -1f);
            watcherType.GetMethod("Disarm").Invoke(watcher, null);
            watcherType.GetField("PreviewActive").SetValue(watcher, false);

            watcherType.GetMethod("Update", HiddenInstance).Invoke(watcher, null);

            Assert.AreEqual(-1f, (float)watcherType.GetField("nextSample", HiddenInstance).GetValue(watcher));
            Assert.AreEqual("idle", (string)watcherType.GetProperty("Status").GetValue(watcher));

            settings.GetType().GetField("enabled").SetValue(settings, false);
            watcherType.GetMethod("Update", HiddenInstance).Invoke(watcher, null);
            Assert.AreEqual("off", (string)watcherType.GetProperty("Status").GetValue(watcher));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RegionWatcher_Calibrating_From_A_Screenshot_Does_Not_Change_Whether_It_Is_Armed(bool armed)
        {
            Type watcherType = Type.GetType("BPChecklist.RegionWatcher, Assembly-CSharp", true);
            host = new GameObject("RegionWatcherCalibrateTest");
            Component watcher = host.AddComponent(watcherType);

            object settings = Activator.CreateInstance(watcherType.GetNestedType("Settings", BindingFlags.NonPublic), true);
            settings.GetType().GetField("relW").SetValue(settings, 0.5f);
            settings.GetType().GetField("relH").SetValue(settings, 0.5f);
            watcherType.GetField("settings", HiddenInstance).SetValue(watcher, settings);

            string dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            var shot = new Texture2D(32, 32, TextureFormat.RGBA32, false);
            try
            {
                watcherType.GetField("dataDir", HiddenInstance).SetValue(watcher, dir);
                string path = Path.Combine(dir, "shot.png");
                // something to calibrate on: a bright block in a dark box (a blank picture is refused, #179)
                for (int y = 0; y < 32; y++)
                    for (int x = 0; x < 32; x++) shot.SetPixel(x, y, x < 8 ? Color.white : Color.black);
                File.WriteAllBytes(path, shot.EncodeToPNG());
                watcherType.GetMethod(armed ? "Arm" : "Disarm").Invoke(watcher, null);
                watcherType.GetField("stage", HiddenInstance).SetValue(watcher, 1);

                // the watcher frees its scratch textures with Destroy, which edit mode only logs as an error
                for (int i = 0; i < 2; i++) LogAssert.Expect(LogType.Error, new Regex("^Destroy may not be called"));
                var args = new object[] { path, null };
                Assert.IsTrue((bool)watcherType.GetMethod("CalibrateFromScreenshot").Invoke(watcher, args), (string)args[1]);

                Assert.AreEqual(armed, (bool)watcherType.GetField("armed", HiddenInstance).GetValue(watcher));
                Assert.AreEqual(0, (int)watcherType.GetField("stage", HiddenInstance).GetValue(watcher));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(shot);
                Directory.Delete(dir, true);
            }
        }

        [Test]
        public void RegionWatcher_Reuses_Capture_Gray_Resample_And_Preview_Buffers()
        {
            Type watcherType = Type.GetType("BPChecklist.RegionWatcher, Assembly-CSharp", true);
            host = new GameObject("RegionWatcherBufferTest");
            Component watcher = host.AddComponent(watcherType);

            MethodInfo ensureCapture = watcherType.GetMethod("EnsureCaptureBuffer", HiddenInstance);
            MethodInfo toGray = watcherType.GetMethod("ToGray", HiddenStatic, null,
                new[] { typeof(byte[]), typeof(int), typeof(int), typeof(float[]).MakeByRefType() }, null);
            MethodInfo resample = watcherType.GetMethod("Resample", HiddenStatic, null,
                new[] { typeof(float[]), typeof(int), typeof(int), typeof(int), typeof(int), typeof(float[]).MakeByRefType() }, null);
            MethodInfo updatePreview = watcherType.GetMethod("UpdatePreview", HiddenInstance);

            const int w = 32, h = 16;
            byte[] cap1 = (byte[])ensureCapture.Invoke(watcher, new object[] { w, h });
            object[] grayArgs = { cap1, w, h, null };
            float[] gray1 = (float[])toGray.Invoke(null, grayArgs);
            object[] resArgs = { gray1, w, h, 16, 8, null };
            float[] res1 = (float[])resample.Invoke(null, resArgs);
            updatePreview.Invoke(watcher, new object[] { cap1, w, h });

            Texture2D tex1 = (Texture2D)watcherType.GetProperty("Preview").GetValue(watcher);
            Color32[] px1 = (Color32[])watcherType.GetField("previewBuf", HiddenInstance).GetValue(watcher);

            for (int i = 0; i < 10; i++)
            {
                byte[] cap2 = (byte[])ensureCapture.Invoke(watcher, new object[] { w, h });
                Assert.AreSame(cap1, cap2);

                grayArgs[0] = cap2;
                float[] gray2 = (float[])toGray.Invoke(null, grayArgs);
                Assert.AreSame(gray1, gray2);

                resArgs[0] = gray2;
                float[] res2 = (float[])resample.Invoke(null, resArgs);
                Assert.AreSame(res1, res2);

                updatePreview.Invoke(watcher, new object[] { cap2, w, h });
                Assert.AreSame(tex1, watcherType.GetProperty("Preview").GetValue(watcher));
                Assert.AreSame(px1, watcherType.GetField("previewBuf", HiddenInstance).GetValue(watcher));
            }
        }
    }
}
