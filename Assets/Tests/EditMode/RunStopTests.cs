using NUnit.Framework;
using UnityEngine;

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
        public void Pause_Then_Finish_Is_Unofficial()
        {
            var run = new ProgressData();
            RunStop.NewRun(run);
            RunStop.PlayerPaused(run);
            Assert.IsFalse(RunStop.Finish(run, false), "must not update the PB");
            Assert.IsTrue(run.finished);
            Assert.IsTrue(run.wasPaused);
        }

        [Test]
        public void Pause_Resume_Then_Finish_Is_Unofficial()
        {
            var run = new ProgressData();
            RunStop.NewRun(run);
            RunStop.PlayerPaused(run); // Pause
            RunStop.PlayerPaused(run); // Resume
            Assert.IsFalse(RunStop.Finish(run, false), "must not update the PB");
            Assert.IsTrue(run.finished);
            Assert.IsTrue(run.wasPaused);
        }

        [Test]
        public void Unpaused_Finish_Counts_For_The_Pb()
        {
            var run = new ProgressData();
            RunStop.NewRun(run);
            Assert.IsTrue(RunStop.Finish(run, false));
            Assert.IsTrue(run.finished);
            Assert.IsFalse(run.wasPaused);
        }

        [Test]
        public void Finish_While_Stopped_Without_A_Pause_Click_Is_Unofficial()
        {
            var run = new ProgressData { rta = 300, elapsed = 300f }; // reloaded after a restart: clock stopped
            Assert.IsTrue(RunStop.Accepts(false, run.finished, run.elapsed));
            Assert.IsFalse(RunStop.Finish(run, true), "must not update the PB");
            Assert.IsTrue(run.finished);
            Assert.IsTrue(run.wasPaused, "the header shows it as unofficial");
        }

        [Test]
        public void New_Run_Or_Reset_Clears_The_Pause_Flag()
        {
            var run = new ProgressData();
            RunStop.PlayerPaused(run);
            RunStop.NewRun(run);
            Assert.IsFalse(run.wasPaused);
            Assert.IsTrue(RunStop.Finish(run, false));
        }

        [Test]
        public void Pause_Flag_Survives_A_Save_And_Reload()
        {
            var run = new ProgressData();
            RunStop.PlayerPaused(run);
            var loaded = JsonUtility.FromJson<ProgressData>(JsonUtility.ToJson(run));
            Assert.IsTrue(loaded.wasPaused);
            Assert.IsFalse(RunStop.Finish(loaded, false));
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
