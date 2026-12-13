namespace BPChecklist
{
    /// <summary>Bounds check for a screen-capture rectangle.</summary>
    public static class CaptureRect
    {
        /// <summary>Whether the box at (x, y), w by h, lies wholly inside an area of boundW by boundH.</summary>
        public static bool Inside(int x, int y, int w, int h, int boundW, int boundH)
        {
            return x >= 0 && y >= 0 && w > 0 && h > 0 && x + w <= boundW && y + h <= boundH;
        }
    }
}
