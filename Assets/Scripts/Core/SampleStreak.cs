namespace BPChecklist
{
    /// <summary>
    /// Matching samples in a row, and when the first of them was taken. Samples can be further apart than the interval
    /// asked for (each waits for a frame), so the time since the first one has to be measured, not worked out.
    /// </summary>
    public class SampleStreak
    {
        int count;
        double firstAt;

        /// <summary>A matching sample taken at `now`. True once `needed` in a row have matched.</summary>
        public bool Add(double now, int needed)
        {
            if (count == 0) firstAt = now;
            return ++count >= needed;
        }

        /// <summary>A sample did not match, or none could be judged.</summary>
        public void Break() { count = 0; }

        /// <summary>Seconds from the first sample of the streak to `now`; 0 when there is no streak.</summary>
        public double Age(double now) { return count == 0 ? 0.0 : now - firstAt; }
    }
}
