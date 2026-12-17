using NUnit.Framework;

namespace BPChecklist.Tests
{
    public class LiveSegmentTextTests
    {
        int builds;
        System.Func<float, string> Format { get { return t => { builds++; return ((int)t).ToString(); }; } }

        [SetUp] public void SetUp() { builds = 0; }

        [Test]
        public void Text_Is_Built_Once_Per_Whole_Second()
        {
            var live = new LiveSegmentText();
            var row = new object();
            Assert.AreEqual("+5", live.Next(row, true, 5.00f, Format));
            for (float t = 5.01f; t < 5.99f; t += 0.0166f)
                Assert.IsNull(live.Next(row, true, t, Format), "same second at " + t);
            Assert.AreEqual(1, builds);
        }

        [Test]
        public void Text_Updates_On_The_Next_Second()
        {
            var live = new LiveSegmentText();
            var row = new object();
            live.Next(row, true, 5.5f, Format);
            Assert.AreEqual("+6", live.Next(row, true, 6.0f, Format));
            Assert.AreEqual(2, builds);
        }

        [Test]
        public void A_Different_Row_Gets_Its_Text_Straight_Away()
        {
            var live = new LiveSegmentText();
            live.Next(new object(), true, 5.2f, Format);
            Assert.AreEqual("+5", live.Next(new object(), true, 5.3f, Format));
        }

        [Test]
        public void Hiding_And_Showing_Changes_The_Text_Once()
        {
            var live = new LiveSegmentText();
            var row = new object();
            Assert.AreEqual("", live.Next(row, false, 0f, Format));
            Assert.IsNull(live.Next(row, false, 0.4f, Format));
            Assert.IsNull(live.Next(row, false, 7.4f, Format), "hidden text does not change with time");
            Assert.AreEqual("+7", live.Next(row, true, 7.5f, Format));
            Assert.AreEqual("", live.Next(row, false, 8f, Format));
            Assert.AreEqual(1, builds);
        }

        [Test]
        public void Reset_Gives_The_Text_Again_Within_The_Same_Second()
        {
            var live = new LiveSegmentText();
            var row = new object();
            live.Next(row, true, 5.1f, Format);
            live.Reset();
            Assert.AreEqual("+5", live.Next(row, true, 5.2f, Format));
        }

        [Test]
        public void Negative_Time_Counts_As_Zero()
        {
            var live = new LiveSegmentText();
            var row = new object();
            Assert.AreEqual("+0", live.Next(row, true, -0.5f, Format));
            Assert.IsNull(live.Next(row, true, 0.5f, Format));
        }
    }
}
