using System;

namespace BPChecklist
{
    /// <summary>What the process's memory layout looked like at one moment: how many regions, and how big the writable ones are.</summary>
    public struct RegionSignature : IEquatable<RegionSignature>
    {
        public int Count;
        public long WritableBytes;

        public bool Equals(RegionSignature o) { return Count == o.Count && WritableBytes == o.WritableBytes; }
        public override bool Equals(object o) { return o is RegionSignature && Equals((RegionSignature)o); }
        public override int GetHashCode() { return unchecked(Count * 397 ^ WritableBytes.GetHashCode()); }
    }

    /// <summary>
    /// When the IGT reader may skip a full pass over the game's memory. Both passes (the class name, then the pointers
    /// to it) repeat while the game sits at the title screen, and each re-reads gigabytes.
    /// </summary>
    public sealed class IgtScanPlan
    {
        /// <summary>A pass that found nothing is never put off for longer than this after it ran.</summary>
        public const double MaxSkipSeconds = 15;

        /// <summary>Seconds between the safety-net passes while a class record is already known: 15, 30, then 60.</summary>
        public static int SafetyNetSeconds(int round)
        {
            return round <= 0 ? 15 : round == 1 ? 30 : 60;
        }

        /// <summary>The layout the memory has now (no reads, only the region list).</summary>
        public static RegionSignature Signature(IProcessMemory mem)
        {
            var s = new RegionSignature();
            foreach (var r in mem.Regions())
            {
                s.Count++;
                if (r.Writable) s.WritableBytes += r.Size;
            }
            return s;
        }

        bool haveEmpty;
        RegionSignature emptyAt;
        DateTime emptyRanAt;

        /// <summary>Forget the last empty pass (new process, manual search, or something was found).</summary>
        public void Reset() { haveEmpty = false; }

        /// <summary>A full pass just ran and found nothing, with the memory laid out as <paramref name="sig"/>.</summary>
        public void RecordEmpty(RegionSignature sig, DateTime now)
        {
            haveEmpty = true;
            emptyAt = sig;
            emptyRanAt = now;
        }

        /// <summary>
        /// True when the pass due now can wait because the layout is the same as at the last empty pass; then
        /// <paramref name="until"/> is when it must run at the latest, so a class created inside an existing region is still found.
        /// </summary>
        public bool CanDefer(RegionSignature sig, DateTime now, out DateTime until)
        {
            until = emptyRanAt.AddSeconds(MaxSkipSeconds);
            return haveEmpty && sig.Equals(emptyAt) && now < until;
        }
    }
}
