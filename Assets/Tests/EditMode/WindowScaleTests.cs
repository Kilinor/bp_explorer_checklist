using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace BPChecklist.Tests
{
    // ChecklistApp is in Assembly-CSharp, which this assembly can't reference, so the canvas is built by reflection.
    // Awake never runs in edit mode: no files, no readers, no web requests.
    public class WindowScaleTests
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

        GameObject host;
        CanvasScaler scaler;

        [SetUp]
        public void SetUp()
        {
            Type appType = Type.GetType("BPChecklist.ChecklistApp, Assembly-CSharp", true);
            host = new GameObject("WindowScaleTests", typeof(RectTransform));
            Component app = host.AddComponent(appType);
            appType.GetField("font", Hidden).SetValue(app, Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
            appType.GetField("def", Hidden).SetValue(app, new ChecklistDefinition());
            appType.GetField("progress", Hidden).SetValue(app, new ProgressData());
            appType.GetMethod("BuildUI", Hidden).Invoke(app, null);
            scaler = host.GetComponentInChildren<CanvasScaler>();
        }

        [TearDown]
        public void TearDown() { UnityEngine.Object.DestroyImmediate(host); }

        [TestCase(700, 580)]
        [TestCase(1400, 580)]
        [TestCase(1920, 1050)]
        public void A_Wide_Window_Keeps_The_Default_Height_Of_Canvas(int width, int height)
        {
            Assert.AreEqual(580f * 360f / 340f, height / Scale(width, height), 0.01f);
        }

        [TestCase(340, 580)]
        [TestCase(340, 900)]
        public void The_Default_And_Tall_Windows_Still_Scale_With_The_Width(int width, int height)
        {
            Assert.AreEqual(width / 360f, Scale(width, height), 0.0001f);
        }

        // CanvasScaler's rule for ScaleWithScreenSize + Expand; the editor has no window of a chosen size to ask
        float Scale(int width, int height)
        {
            Assert.AreEqual(CanvasScaler.ScaleMode.ScaleWithScreenSize, scaler.uiScaleMode);
            Assert.AreEqual(CanvasScaler.ScreenMatchMode.Expand, scaler.screenMatchMode);
            return Mathf.Min(width / scaler.referenceResolution.x, height / scaler.referenceResolution.y);
        }
    }
}
