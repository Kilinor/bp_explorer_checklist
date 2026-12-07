using NUnit.Framework;

namespace BPChecklist.Tests
{
    public class IgtLineTests
    {
        [Test]
        public void A_Run_Started_By_IGT_Shows_The_Run_Clock()
        {
            Assert.AreEqual("IGT 1:02:03.45", IgtLine.Text(true, "1:02:03.45"));
        }

        [Test]
        public void Any_Other_Run_Shows_No_IGT_Instead_Of_The_Apps_Own_Clock()
        {
            Assert.AreEqual("IGT  --", IgtLine.Text(false, "1:02:03.45"));
            Assert.AreEqual(IgtLine.None, IgtLine.Text(false, "0:00.00"));
        }
    }
}
