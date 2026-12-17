namespace BPChecklist
{
    /// <summary>
    /// Mask-mode scoring of a captured frame (#146): grey is worked out only for the letter and ring pixels that are
    /// read, straight from the BGRA capture, instead of for every pixel of the region. Same formula and float
    /// arithmetic as the whole-region conversion, so the result is identical.
    /// </summary>
    public static class MaskScore
    {
        /// <summary>Grey level of pixel `i` of a BGRA buffer (the weights used everywhere for the stop watcher).</summary>
        public static float Gray(byte[] bgra, int i)
        {
            int p = i * 4;
            return 0.114f * bgra[p] + 0.587f * bgra[p + 1] + 0.299f * bgra[p + 2];
        }

        /// <summary>
        /// Share of the mask pixels at least `liveBright`, and (when there is a ring) the mean brightness of the mask
        /// minus that of the ring. `contrast` is 0 without a ring. The frame must be the size of the reference.
        /// </summary>
        public static void Measure(byte[] bgra, int[] mask, int[] ring, float liveBright, out float score, out float contrast)
        {
            int on = 0;
            double sumLetters = 0;
            foreach (int i in mask)
            {
                float g = Gray(bgra, i);
                if (g >= liveBright) on++;
                sumLetters += g;
            }
            score = (float)on / mask.Length;
            contrast = 0f;
            if (ring == null) return;
            double sumRing = 0;
            foreach (int i in ring) sumRing += Gray(bgra, i);
            contrast = (float)(sumLetters / mask.Length - sumRing / ring.Length);
        }
    }
}
