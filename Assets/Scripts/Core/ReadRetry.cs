using System;

namespace BPChecklist
{
    /// <summary>When to read the save again after a failed read: 2 s, doubling up to a minute.</summary>
    public sealed class ReadRetry
    {
        const float FirstDelay = 2f;
        const float MaxDelay = 60f;

        float delay;
        float dueAt;
        bool pending;

        public void Failed(float now)
        {
            delay = delay > 0f ? Math.Min(delay * 2f, MaxDelay) : FirstDelay;
            dueAt = now + delay;
            pending = true;
        }

        /// <summary>The read worked, or a different one replaces it.</summary>
        public void Clear()
        {
            delay = 0f;
            pending = false;
        }

        /// <summary>True once, when the retry's time has come.</summary>
        public bool Due(float now)
        {
            if (!pending || now < dueAt) return false;
            pending = false;
            return true;
        }
    }
}
