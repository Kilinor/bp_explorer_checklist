using NUnit.Framework;

namespace BPChecklist.Tests
{
    public class RunStopTests
    {
        [Test]
        public void Running_Run_Ends()
        {
            Assert.IsTrue(RunStop.Accepts(true, false, 100f));
            Assert.IsTrue(RunStop.Accepts(true, false, 0f));
        }

        [Test]
        public void Paused_Run_Ends()
        {
            Assert.IsTrue(RunStop.Accepts(false, false, 100f));
        }

        [Test]
        public void Unstarted_Or_Finished_Run_Is_Ignored()
        {
            Assert.IsFalse(RunStop.Accepts(false, false, 0f));
            Assert.IsFalse(RunStop.Accepts(false, true, 100f));
        }

        [Test]
        public void Only_The_Time_The_Clock_Ran_Is_Taken_Off()
        {
            Assert.AreEqual(0.0, RunStop.ClockBackdate(2.5, 60.0), 1e-9);   // paused long before the trophy
            Assert.AreEqual(1.5, RunStop.ClockBackdate(2.5, 1.0), 1e-9);    // paused just after it
            Assert.AreEqual(2.5, RunStop.ClockBackdate(2.5, 0.0), 1e-9);
        }
    }
}
