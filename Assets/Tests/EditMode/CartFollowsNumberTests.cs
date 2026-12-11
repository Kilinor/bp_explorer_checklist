using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace BPChecklist.Tests
{
    // #118: "Cart pulled" follows the MineCart number only when it changes; otherwise the box stays as it is.
    // ChecklistApp is in Assembly-CSharp, which this assembly can't reference, so it is driven by reflection.
    // Awake never runs in edit mode, and badChecklist stops Save: no files, no readers, no web requests.
    public class CartFollowsNumberTests
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        const string Rule = "field:MineCart>=0.45";

        Type appType;
        GameObject host;
        Component app;
        ItemState state;
        ProgressData progress;

        [SetUp]
        public void SetUp()
        {
            appType = Type.GetType("BPChecklist.ChecklistApp, Assembly-CSharp", true);
            host = new GameObject("CartFollowsNumberTests", typeof(RectTransform));
        }

        [TearDown]
        public void TearDown() { UnityEngine.Object.DestroyImmediate(host); }

        [TestCase("0", false)]
        [TestCase("0.3325113", false)]
        [TestCase("0.34", false)]
        [TestCase("0.4499999", false)]
        [TestCase("0.45", true)]
        [TestCase("0.5116908", true)]
        [TestCase("0.5561134", true)]
        public void The_First_Number_Ticks_Only_From_The_Limit_Up(string number, bool ticks)
        {
            Launch(new ProgressData());

            ReadSave(number);

            Assert.AreEqual(ticks, state.done);
        }

        [Test]
        public void The_Same_Number_Leaves_A_Hand_Tick_Alone()
        {
            Launch(new ProgressData { mineCart = "0.3325113" });
            state.done = true; // ticked by hand
            state.time = 90f;

            ReadSave("0.3325113");

            Assert.IsTrue(state.done);
            Assert.AreEqual(90f, state.time);
        }

        [Test]
        public void A_Number_Never_Seen_Before_Leaves_A_Tick_Alone()
        {
            Launch(new ProgressData()); // progress from before the number was kept
            state.done = true;

            ReadSave("0.3325113");

            Assert.IsTrue(state.done);
            Assert.AreEqual("0.3325113", progress.mineCart);
        }

        // progress.json written by the app holds "mineCart":"" until a number has been seen
        [Test]
        public void Progress_Saved_And_Reloaded_Without_A_Number_Keeps_A_Tick()
        {
            Launch(new ProgressData());
            Relaunch();
            state.done = true;

            ReadSave("0.3325113");

            Assert.IsTrue(state.done);
            Assert.AreEqual("0.3325113", progress.mineCart);
        }

        [Test]
        public void A_Number_Rising_Past_The_Limit_Ticks()
        {
            Launch(new ProgressData { mineCart = "0.3325113" });

            ReadSave("0.5561134");

            Assert.IsTrue(state.done);
            Assert.AreEqual("0.5561134", progress.mineCart);
        }

        [TestCase("0.4499999")]
        [TestCase("0.34")]
        [TestCase("0.3325113")]
        [TestCase("0")]
        public void A_Number_Dropping_Below_The_Limit_Unticks(string number)
        {
            Launch(new ProgressData { mineCart = "0.5561134" });
            state.done = true;
            state.time = 90f;

            ReadSave(number);

            Assert.IsFalse(state.done);
            Assert.AreEqual(0f, state.time);
            Assert.AreEqual(number, progress.mineCart);
        }

        [Test]
        public void A_Number_Moving_Above_The_Limit_Keeps_The_Tick_And_Its_Time()
        {
            Launch(new ProgressData { mineCart = "0.5" });
            state.done = true;
            state.time = 90f;

            ReadSave("0.9");

            Assert.IsTrue(state.done);
            Assert.AreEqual(90f, state.time);
        }

        [Test]
        public void The_Same_Number_Leaves_A_Hand_Untick_Alone()
        {
            Launch(new ProgressData { mineCart = "0.5561134" });
            Call("OnToggled", "req_tomb_cart", true);
            Call("OnToggled", "req_tomb_cart", false); // the player takes it off

            ReadSave("0.5561134");

            Assert.IsFalse(state.done);
        }

        [Test]
        public void A_New_Number_Above_The_Limit_Ticks_A_Box_The_Player_Took_Off()
        {
            Launch(new ProgressData { mineCart = "0.5561134" });
            Call("OnToggled", "req_tomb_cart", true);
            Call("OnToggled", "req_tomb_cart", false);

            ReadSave("0.7");

            Assert.IsTrue(state.done);
        }

        [Test]
        public void A_Relaunch_With_The_Same_Number_Does_Not_Touch_The_Box()
        {
            Launch(new ProgressData());
            ReadSave("0.5561134");
            state.done = false; // taken off by hand, then the app is closed and opened again
            Relaunch();
            state.done = true;

            ReadSave("0.5561134");

            Assert.IsTrue(state.done);
            Assert.AreEqual("0.5561134", progress.mineCart);
        }

        [Test]
        public void A_Save_Without_The_Number_Leaves_The_Box_And_The_Last_Number_Alone()
        {
            Launch(new ProgressData { mineCart = "0.5561134" });
            state.done = true;

            var snapshot = new BPSnapshot { slotFound = true, fileWriteUtc = DateTime.UtcNow.AddMinutes(1) };
            Call("OnSnapshot", snapshot);

            Assert.IsTrue(state.done);
            Assert.AreEqual("0.5561134", progress.mineCart);
        }

        [Test]
        public void A_Rule_Written_In_The_File_Is_Not_Followed()
        {
            Launch(new ProgressData { mineCart = "0.5561134" }, "field:MineCart>=1");
            state.done = true;

            ReadSave("0");

            Assert.IsTrue(state.done);
            Assert.AreEqual("0.5561134", progress.mineCart);
        }

        // what progress.json holds is all that the next launch gets
        void Relaunch()
        {
            string json = JsonUtility.ToJson(Get("progress"));
            UnityEngine.Object.DestroyImmediate(host);
            host = new GameObject("CartFollowsNumberTests", typeof(RectTransform));
            Launch(JsonUtility.FromJson<ProgressData>(json));
        }

        void Launch(ProgressData start, string rule = Rule)
        {
            app = host.AddComponent(appType);
            progress = start;
            if (progress.collapsed == null) progress.collapsed = new List<string>();
            state = new ItemState { id = "req_tomb_cart" };

            var section = new ChecklistSection { title = "Tomb" };
            section.items.Add(new ChecklistItem { id = "req_tomb_cart", text = "Cart pulled", trigger = rule });
            var definition = new ChecklistDefinition();
            definition.sections.Add(section);

            Set("font", Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
            Set("def", definition);
            Set("progress", progress);
            Set("badChecklist", true);
            Set("pbFile", new PbFile(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")), json => null, best => ""));
            ((List<string>)Get("order")).Add("req_tomb_cart");
            ((Dictionary<string, ItemState>)Get("states"))["req_tomb_cart"] = state;
            ((Dictionary<string, string>)Get("triggers"))["req_tomb_cart"] = rule;

            Component src = AddReader("SpeedrunComClient", "src");
            src.GetType().GetProperty("Settings").SetValue(src, new SrcSettings(), null);
            src.GetType().GetProperty("Result").SetValue(src, new SrcResult(), null);
            AddReader("RegionWatcher", "stopWatcher");
            AddReader("IgtReader", "igt");

            Call("BuildUI");
        }

        Component AddReader(string typeName, string field)
        {
            Component reader = host.AddComponent(Type.GetType("BPChecklist." + typeName + ", Assembly-CSharp", true));
            Set(field, reader);
            return reader;
        }

        void ReadSave(string mineCart)
        {
            var snapshot = new BPSnapshot { slotFound = true, fileWriteUtc = DateTime.UtcNow.AddMinutes(1) };
            snapshot.fields["MineCart"] = mineCart;
            Call("OnSnapshot", snapshot);
        }

        object Get(string field) { return appType.GetField(field, Hidden).GetValue(app); }

        void Set(string field, object value) { appType.GetField(field, Hidden).SetValue(app, value); }

        void Call(string method, params object[] args) { appType.GetMethod(method, Hidden).Invoke(app, args); }
    }
}
