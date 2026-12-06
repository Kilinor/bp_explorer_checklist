using NUnit.Framework;

namespace BPChecklist.Tests
{
    public class SampleStreakTests
    {
        [Test]
        public void Age_Is_The_Measured_Time_When_Samples_Run_Late()
        {
            var streak = new SampleStreak();
            Assert.IsFalse(streak.Add(10.0, 3));
            Assert.IsFalse(streak.Add(10.1, 3));
            Assert.IsTrue(streak.Add(10.2, 3));
            Assert.AreEqual(0.2, streak.Age(10.2), 1e-9);
        }

        [Test]
        public void Break_Starts_A_New_Streak()
        {
            var streak = new SampleStreak();
            streak.Add(1.0, 3);
            streak.Add(1.1, 3);
            streak.Break();
            Assert.AreEqual(0.0, streak.Age(5.0), 1e-9);
            Assert.IsFalse(streak.Add(5.0, 3));
            Assert.IsFalse(streak.Add(5.05, 3));
            Assert.IsTrue(streak.Add(5.1, 3));
            Assert.AreEqual(0.1, streak.Age(5.1), 1e-9);
        }

        [Test]
        public void A_Single_Sample_Has_No_Lead()
        {
            var streak = new SampleStreak();
            Assert.IsTrue(streak.Add(3.0, 1));
            Assert.AreEqual(0.0, streak.Age(3.0), 1e-9);
        }
    }
}
