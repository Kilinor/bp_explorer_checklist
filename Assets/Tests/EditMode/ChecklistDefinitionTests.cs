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

        // #118: "Cart pulled" follows the MineCart number only when it changes
        [Test]
        public void The_First_Number_Seen_Is_Not_A_Change()
        {
            var progress = new ProgressData();

            Assert.IsFalse(progress.MineCartMoved("0.5561134"));
            Assert.AreEqual("0.5561134", progress.mineCart);
        }

        [Test]
        public void The_Same_Number_Is_Not_A_Change()
        {
            var progress = new ProgressData { mineCart = "0.5561134" };

            Assert.IsFalse(progress.MineCartMoved("0.5561134"));
        }

        [Test]
        public void A_Different_Number_Is_A_Change_And_Is_Remembered()
        {
            var progress = new ProgressData { mineCart = "0.3325113" };

            Assert.IsTrue(progress.MineCartMoved("0.5561134"));
            Assert.IsFalse(progress.MineCartMoved("0.5561134"));
            Assert.AreEqual("0.5561134", progress.mineCart);
        }

        [Test]
        public void Progress_Saved_Before_The_Number_Was_Kept_Has_None()
        {
            var progress = JsonUtility.FromJson<ProgressData>(@"{""elapsed"":0,""collapsed"":[]}");

            Assert.IsNull(progress.mineCart);
            Assert.IsFalse(progress.MineCartMoved("0"));
        }

        // JsonUtility writes a text that was never set as "", so progress.json saved with no number reads back as ""
        [Test]
        public void Progress_Saved_And_Reloaded_Without_A_Number_Has_None_To_Compare()
        {
            var progress = JsonUtility.FromJson<ProgressData>(JsonUtility.ToJson(new ProgressData()));

            Assert.IsFalse(progress.MineCartMoved("0.3325113"));
            Assert.AreEqual("0.3325113", progress.mineCart);
        }
    }
}
