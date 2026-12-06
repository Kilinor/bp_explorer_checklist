using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace BPChecklist.Tests
{
    public class UnlistedItemsTests
    {
        // progress with "a" and "b" ticked, loaded against a checklist that only has "a" and "c"
        static ProgressData Load(out Dictionary<string, ItemState> states)
        {
            var progress = JsonUtility.FromJson<ProgressData>(
                @"{""items"":[{""id"":""a"",""done"":true,""time"":10},{""id"":""b"",""done"":true,""time"":20}]}");
            states = new Dictionary<string, ItemState>
            {
                { "a", progress.items[0] },
                { "c", new ItemState { id = "c" } }
            };
            progress.ListItems(new[] { "a", "c" }, states);
            return progress;
        }

        [Test]
        public void A_Tick_Whose_Id_Is_Missing_From_The_Checklist_Is_Saved_Again()
        {
            Dictionary<string, ItemState> states;
            var saved = JsonUtility.FromJson<ProgressData>(JsonUtility.ToJson(Load(out states)));

            CollectionAssert.AreEqual(new[] { "a", "c", "b" }, saved.items.ConvertAll(s => s.id));
            Assert.IsTrue(saved.items[2].done);
            Assert.AreEqual(20f, saved.items[2].time);
        }

        [Test]
        public void Reset_Drops_Unlisted_Ticks()
        {
            Dictionary<string, ItemState> states;
            var progress = Load(out states);

            progress.DropUnlisted(states);

            CollectionAssert.AreEqual(new[] { "a", "c" }, progress.items.ConvertAll(s => s.id));
        }
    }
}
