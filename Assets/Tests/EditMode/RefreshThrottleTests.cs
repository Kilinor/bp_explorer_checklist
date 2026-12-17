using NUnit.Framework;

namespace BPChecklist.Tests
{
    public class RefreshThrottleTests
    {
        [Test]
        public void First_Call_Is_Due()
        {
            Assert.IsTrue(new RefreshThrottle().Due(100.0, 0.25));
        }

        [Test]
        public void Sixty_Frames_A_Second_Refresh_About_Four_Times()
        {
            var t = new RefreshThrottle();
            int due = 0;
            for (int frame = 0; frame < 60; frame++)
                if (t.Due(10.0 + frame / 60.0, 0.25)) due++;
            Assert.AreEqual(4, due);
        }

        [Test]
        public void Not_Due_Before_The_Interval_And_Due_After()
        {
            var t = new RefreshThrottle();
            t.Due(1.0, 0.25);
            Assert.IsFalse(t.Due(1.1, 0.25));
            Assert.IsFalse(t.Due(1.2499, 0.25));
            Assert.IsTrue(t.Due(1.25, 0.25));
            Assert.IsFalse(t.Due(1.3, 0.25));
        }

        [Test]
        public void Reset_Makes_The_Next_Call_Due()
        {
            var t = new RefreshThrottle();
            t.Due(1.0, 0.25);
            t.Reset();
            Assert.IsTrue(t.Due(1.01, 0.25));
        }
    }
}
