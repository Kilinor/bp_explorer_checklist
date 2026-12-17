using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace BPChecklist.Tests
{
    /// <summary>The stop watcher greys only the mask and ring pixels (#146); the result must equal the whole-region way.</summary>
    public class MaskScoreTests
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        const float LiveBright = 185f;

        Type type;
        GameObject host;
        Component watcher;
        int[] mask, ring;
        int w, h;

        [SetUp]
        public void SetUp()
        {
            // RegionWatcher is in Assembly-CSharp, which this assembly can't reference: reflection, and no Awake in edit mode
            type = Type.GetType("BPChecklist.RegionWatcher, Assembly-CSharp", true);
            host = new GameObject("MaskScoreTests");
            watcher = host.AddComponent(type);
            var settings = Activator.CreateInstance(type.GetNestedType("Settings", BindingFlags.NonPublic), true);
            settings.GetType().GetField("maskBright").SetValue(settings, 225);
            type.GetField("settings", Hidden).SetValue(watcher, settings);
            LoadBuiltInReference();

            mask = (int[])type.GetField("mask", Hidden).GetValue(watcher);
            ring = (int[])type.GetField("ring", Hidden).GetValue(watcher);
            w = (int)type.GetField("refW", Hidden).GetValue(watcher);
            h = (int)type.GetField("refH", Hidden).GetValue(watcher);
        }

        // The shipped reference, decoded here (the watcher's own decoder calls Destroy, which edit mode refuses),
        // then the watcher's real BuildMask works out the letters and the ring from it.
        void LoadBuiltInReference()
        {
            var asset = Resources.Load<TextAsset>("stop_ref_default");
            Assert.IsNotNull(asset);
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                Assert.IsTrue(tex.LoadImage(asset.bytes));
                int rw = tex.width, rh = tex.height;
                var px = tex.GetPixels32();
                var gray = new float[rw * rh];
                for (int y = 0; y < rh; y++)
                    for (int x = 0; x < rw; x++)
                    {
                        var c = px[(rh - 1 - y) * rw + x];
                        gray[y * rw + x] = 0.114f * c.b + 0.587f * c.g + 0.299f * c.r;
                    }
                type.GetField("refGray", Hidden).SetValue(watcher, gray);
                type.GetField("refW", Hidden).SetValue(watcher, rw);
                type.GetField("refH", Hidden).SetValue(watcher, rh);
                type.GetMethod("BuildMask", Hidden).Invoke(watcher, null);
            }
            finally { UnityEngine.Object.DestroyImmediate(tex); }
        }

        [TearDown]
        public void TearDown() { UnityEngine.Object.DestroyImmediate(host); }

        [Test]
        public void The_Built_In_Reference_Has_A_Mask_And_A_Ring()
        {
            Assert.IsNotNull(mask);
            Assert.IsNotNull(ring);
            Assert.Less(mask.Length + ring.Length, w * h / 2);   // the saving is real: far fewer pixels than the region
        }

        [Test]
        public void Gray_Matches_The_Whole_Region_Conversion()
        {
            byte[] frame = RandomFrame(1);
            float[] all = WholeGray(frame);
            for (int i = 0; i < all.Length; i += 7) Assert.AreEqual(all[i], MaskScore.Gray(frame, i));
        }

        [Test]
        public void Random_Frames_Score_The_Same_As_Before()
        {
            for (int seed = 1; seed <= 5; seed++) AssertSame(RandomFrame(seed));
        }

        [Test]
        public void The_Reference_Itself_Scores_The_Same_As_Before()
        {
            var gray = (float[])type.GetField("refGray", Hidden).GetValue(watcher);
            var frame = new byte[w * h * 4];
            for (int i = 0; i < w * h; i++)
            {
                byte g = (byte)Mathf.Clamp(Mathf.RoundToInt(gray[i]), 0, 255);
                frame[i * 4] = frame[i * 4 + 1] = frame[i * 4 + 2] = g; frame[i * 4 + 3] = 255;
            }
            float score, contrast;
            AssertSame(frame, out score, out contrast);
            Assert.Greater(score, 0.9f);       // the title matches itself
            Assert.Greater(contrast, 50f);
        }

        [Test]
        public void Without_A_Ring_Contrast_Is_Zero()
        {
            float score, contrast;
            MaskScore.Measure(RandomFrame(3), mask, null, LiveBright, out score, out contrast);
            Assert.AreEqual(0f, contrast);
            Assert.GreaterOrEqual(score, 0f);
        }

        void AssertSame(byte[] frame) { float s, c; AssertSame(frame, out s, out c); }

        void AssertSame(byte[] frame, out float score, out float contrast)
        {
            // what Sample() did before: grey for every pixel, then read the mask and ring from it
            float[] live = WholeGray(frame);
            int on = 0;
            double sumLetters = 0;
            foreach (int i in mask) { if (live[i] >= LiveBright) on++; sumLetters += live[i]; }
            float oldScore = (float)on / mask.Length;
            double sumRing = 0;
            foreach (int i in ring) sumRing += live[i];
            float oldContrast = (float)(sumLetters / mask.Length - sumRing / ring.Length);

            MaskScore.Measure(frame, mask, ring, LiveBright, out score, out contrast);
            Assert.AreEqual(oldScore, score);
            Assert.AreEqual(oldContrast, contrast);
        }

        float[] WholeGray(byte[] frame)
        {
            var toGray = type.GetMethod("ToGray", BindingFlags.Static | BindingFlags.NonPublic, null,
                new[] { typeof(byte[]), typeof(int), typeof(int) }, null);
            return (float[])toGray.Invoke(null, new object[] { frame, w, h });
        }

        byte[] RandomFrame(int seed)
        {
            var rng = new System.Random(seed);
            var frame = new byte[w * h * 4];
            rng.NextBytes(frame);
            return frame;
        }
    }
}
