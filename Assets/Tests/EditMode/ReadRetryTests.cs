using NUnit.Framework;

namespace BPChecklist.Tests
{
    public class ReadRetryTests
    {
        [Test]
        public void Nothing_Is_Due_Until_A_Read_Fails()
        {
            Assert.IsFalse(new ReadRetry().Due(1000f));
        }

        [Test]
        public void A_Failed_Read_Is_Due_Once_After_Two_Seconds()
        {
            var retry = new ReadRetry();
            retry.Failed(10f);
            Assert.IsFalse(retry.Due(11.9f));
            Assert.IsTrue(retry.Due(12f));
            Assert.IsFalse(retry.Due(13f));
        }

        [Test]
        public void The_Delay_Doubles_Up_To_A_Minute()
        {
            var retry = new ReadRetry();
            float now = 0f;
            foreach (float delay in new[] { 2f, 4f, 8f, 16f, 32f, 60f, 60f })
            {
                retry.Failed(now);
                Assert.IsFalse(retry.Due(now + delay - 0.1f));
                now += delay;
                Assert.IsTrue(retry.Due(now));
            }
        }

        [Test]
        public void Clearing_Drops_The_Retry_And_The_Delay()
        {
            var retry = new ReadRetry();
            retry.Failed(0f);
            retry.Failed(2f);
            retry.Clear();
            Assert.IsFalse(retry.Due(1000f));
            retry.Failed(1000f);
            Assert.IsTrue(retry.Due(1002f));
        }
    }
}
