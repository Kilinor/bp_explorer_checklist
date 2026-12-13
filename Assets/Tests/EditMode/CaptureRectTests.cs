using NUnit.Framework;

namespace BPChecklist.Tests
{
    // The Linux screen capture reads the game window when the box lies inside it (the root window cannot be read
    // under XWayland) and the root otherwise: this is the bounds check that picks between them.
    public class CaptureRectTests
    {
        [Test]
        public void A_Box_Inside_The_Area_Fits()
        {
            Assert.IsTrue(CaptureRect.Inside(10, 20, 100, 50, 1920, 1080));
        }

        [Test]
        public void A_Box_Touching_The_Far_Edges_Fits()
        {
            Assert.IsTrue(CaptureRect.Inside(0, 0, 1920, 1080, 1920, 1080));
            Assert.IsTrue(CaptureRect.Inside(1820, 1030, 100, 50, 1920, 1080));
        }

        [TestCase(-1, 0, 10, 10)]
        [TestCase(0, -1, 10, 10)]
        [TestCase(1911, 0, 10, 10)]
        [TestCase(0, 1071, 10, 10)]
        [TestCase(0, 0, 1921, 10)]
        [TestCase(0, 0, 10, 1081)]
        public void A_Box_Leaving_The_Area_Does_Not_Fit(int x, int y, int w, int h)
        {
            Assert.IsFalse(CaptureRect.Inside(x, y, w, h, 1920, 1080));
        }

        [TestCase(0, 0, 0, 10)]
        [TestCase(0, 0, 10, 0)]
        public void An_Empty_Box_Does_Not_Fit(int x, int y, int w, int h)
        {
            Assert.IsFalse(CaptureRect.Inside(x, y, w, h, 1920, 1080));
        }
    }
}
