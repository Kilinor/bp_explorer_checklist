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
    }
}
