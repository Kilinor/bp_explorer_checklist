using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace BPChecklist.Tests
{
    // ChecklistApp is in Assembly-CSharp, which this assembly can't reference, so the header is built by reflection.
    // Awake never runs in edit mode: no files, no readers, no web requests.
    public class HeaderWorldRecordTests
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        const string Holder = "AVeryLongRunnerName_1234";

        Type appType;
        GameObject host;
        Component app;
        RectTransform header;

        [SetUp]
        public void SetUp()
        {
            appType = Type.GetType("BPChecklist.ChecklistApp, Assembly-CSharp", true);
            host = new GameObject("HeaderWorldRecordTests", typeof(RectTransform));
            app = host.AddComponent(appType);
            Set("font", Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
            Set("progress", new ProgressData());
            Set("pbFile", new PbFile(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")), json => null, best => ""));

            Type srcType = Type.GetType("BPChecklist.SpeedrunComClient, Assembly-CSharp", true);
            Component src = host.AddComponent(srcType);
            srcType.GetProperty("Settings").SetValue(src, new SrcSettings(), null);
            srcType.GetProperty("Result").SetValue(src, new SrcResult { wr = 5599, wrPlayer = Holder }, null);
            Set("src", src);

            appType.GetMethod("BuildHeader", Hidden).Invoke(app, new object[] { host.transform });
            header = (RectTransform)host.transform.Find("Header");
            header.anchorMin = header.anchorMax = new Vector2(0, 1);
            header.sizeDelta = new Vector2(360, header.sizeDelta.y);       // the reference width of the canvas
            appType.GetMethod("UpdatePbText", Hidden).Invoke(app, null);
        }

        [TearDown]
        public void TearDown() { UnityEngine.Object.DestroyImmediate(host); }

        [Test]
        public void The_Holders_Name_Is_Shown_In_Full()
        {
            StringAssert.EndsWith(" " + Holder, WorldRecord.text);
            Assert.Greater(WorldRecord.preferredWidth, 130f); // the font was measured, and it is long
            Assert.LessOrEqual(WorldRecord.preferredWidth, WorldRecord.rectTransform.rect.width);
        }

        // #174: tags in a name from speedrun.com are not formatting
        [Test]
        public void Names_Are_Plain_Text_And_The_Last_Split_Keeps_Its_Colours()
        {
            Assert.IsFalse(WorldRecord.supportRichText);
            Assert.IsTrue(header.Find("LastSplit").GetComponent<Text>().supportRichText);
            Assert.IsTrue(header.Find("LastSplitTime").GetComponent<Text>().supportRichText);
        }

        // #174: a ticked step in a group line gets its split time added in tags
        [Test]
        public void A_Grouped_Steps_Label_Keeps_Rich_Text()
        {
            var states = (Dictionary<string, ItemState>)appType.GetField("states", Hidden).GetValue(app);
            states["knight"] = new ItemState();
            Set("content", (RectTransform)host.transform);
            var members = new List<ChecklistItem> { new ChecklistItem { id = "knight", text = "Knight" } };

            appType.GetMethod("BuildGroup", Hidden).Invoke(app, new object[] { "Chess", members });

            Assert.IsTrue(host.transform.Find("Group_Chess/knight/Label").GetComponent<Text>().supportRichText);
        }

        [Test]
        public void The_World_Record_Line_Overlaps_Nothing_And_Stays_In_The_Header()
        {
            Rect wr = InHeader(WorldRecord.rectTransform);
            foreach (RectTransform other in header)
                if (other != WorldRecord.rectTransform)
                    Assert.IsFalse(wr.Overlaps(InHeader(other)), other.name);
            foreach (RectTransform child in header)
                Assert.GreaterOrEqual(InHeader(child).yMin, header.rect.yMin, child.name);
        }

        Text WorldRecord { get { return header.Find("WorldRecord").GetComponent<Text>(); } }

        Rect InHeader(RectTransform child)
        {
            var corners = new Vector3[4];
            child.GetWorldCorners(corners);
            Vector2 min = header.InverseTransformPoint(corners[0]), max = header.InverseTransformPoint(corners[2]);
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        void Set(string field, object value) { appType.GetField(field, Hidden).SetValue(app, value); }
    }
}
