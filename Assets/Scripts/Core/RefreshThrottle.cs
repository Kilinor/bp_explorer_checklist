namespace BPChecklist
{
    /// <summary>Says when a slow-changing display is due for a refresh, so it is not rebuilt every frame.</summary>
    public class RefreshThrottle
    {
        double nextAt;
        bool started;

        /// <summary>True the first time, then at most once per `interval` seconds. Call with a clock that only moves forward.</summary>
        public bool Due(double now, double interval)
        {
            if (started && now < nextAt) return false;
            started = true;
            nextAt = now + interval;
            return true;
        }

        /// <summary>The next Due call is true.</summary>
        public void Reset() { started = false; }
    }
}
