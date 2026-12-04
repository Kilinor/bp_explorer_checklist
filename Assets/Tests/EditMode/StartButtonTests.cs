using NUnit.Framework;

namespace BPChecklist.Tests
{
    public class StartButtonTests
    {
        [Test]
        public void A_Finished_Run_Cannot_Be_Resumed()
        {
            var progress = new ProgressData { finished = true, elapsed = 300f };
            Assert.IsFalse(StartButton.Enabled(progress));
            Assert.AreEqual("Finished", StartButton.Label(progress, false));
        }

        [Test]
        public void An_Unfinished_Run_Can_Start_Pause_And_Resume()
        {
            var progress = new ProgressData();
            Assert.IsTrue(StartButton.Enabled(progress));
            Assert.AreEqual("Start", StartButton.Label(progress, false));
            progress.elapsed = 5f;
            Assert.AreEqual("Pause", StartButton.Label(progress, true));
            Assert.AreEqual("Resume", StartButton.Label(progress, false));
        }
    }
}
