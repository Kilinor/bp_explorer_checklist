using NUnit.Framework;
using UnityEngine;

namespace BPChecklist.Tests
{
    public class ChecklistDefinitionTests
    {
        static bool Usable(string json)
        {
            return ChecklistDefinition.IsUsable(JsonUtility.FromJson<ChecklistDefinition>(json));
        }

        [Test]
        public void A_Definition_With_An_Item_Is_Usable()
        {
            Assert.IsTrue(Usable(@"{""title"":""t"",""sections"":[{""title"":""s"",""items"":[{""id"":""a"",""text"":""A""}]}]}"));
        }

        [Test]
        public void A_Definition_That_Did_Not_Load_Is_Not_Usable()
        {
            Assert.IsFalse(ChecklistDefinition.IsUsable(null));
            Assert.IsFalse(ChecklistDefinition.IsUsable(new ChecklistDefinition { sections = null }));
        }

        [Test]
        public void Valid_Json_Without_Items_Is_Not_Usable()
        {
            Assert.IsFalse(Usable("{}"));
            Assert.IsFalse(Usable(@"{""title"":""t"",""section"":[{""items"":[{""id"":""a""}]}]}")); // misspelt "sections"
            Assert.IsFalse(Usable(@"{""title"":""t"",""sections"":[{""title"":""s"",""itmes"":[{""id"":""a""}]}]}"));
        }

        // #118: the save never takes a tick back, so a tick the loose cart rule made is cleaned up once
        [Test]
        public void A_Tick_The_Rule_Does_Not_Give_Is_Taken_Off_Once()
        {
            var progress = new ProgressData();
            var box = new ItemState { id = "req_tomb_cart", done = true, time = 120f };

            Assert.IsTrue(progress.UntickOnce("fix", box, true, false));

            Assert.IsFalse(box.done);
            Assert.AreEqual(0f, box.time);
            CollectionAssert.Contains(progress.retired, "fix");
            CollectionAssert.DoesNotContain(progress.unticked, "req_tomb_cart"); // the save may tick it again
        }

        [Test]
        public void A_Tick_The_Rule_Gives_Is_Kept_With_Its_Time()
        {
            var progress = new ProgressData();
            var box = new ItemState { id = "req_tomb_cart", done = true, time = 120f };

            Assert.IsTrue(progress.UntickOnce("fix", box, true, true));

            Assert.IsTrue(box.done);
            Assert.AreEqual(120f, box.time);
        }

        [Test]
        public void The_Clean_Up_Waits_Until_The_Save_Can_Answer()
        {
            var progress = new ProgressData();
            var box = new ItemState { id = "req_tomb_cart", done = true };

            Assert.IsFalse(progress.UntickOnce("fix", box, false, false));

            Assert.IsTrue(box.done);
            CollectionAssert.IsEmpty(progress.retired);
        }

        [Test]
        public void The_Clean_Up_Does_Not_Run_Twice()
        {
            var progress = new ProgressData();
            var box = new ItemState { id = "req_tomb_cart", done = false };
            progress.UntickOnce("fix", box, true, false);
            box.done = true; // ticked by hand afterwards

            Assert.IsFalse(progress.UntickOnce("fix", box, true, false));

            Assert.IsTrue(box.done);
        }

        [Test]
        public void An_Unticked_Box_Only_Records_That_The_Clean_Up_Ran()
        {
            var progress = new ProgressData { retired = null };

            Assert.IsTrue(progress.UntickOnce("fix", new ItemState { id = "a" }, true, false));
            Assert.IsTrue(progress.UntickOnce("other", null, true, false));

            CollectionAssert.AreEqual(new[] { "fix", "other" }, progress.retired);
        }
    }
}
