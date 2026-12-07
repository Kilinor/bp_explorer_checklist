using System;
using System.Collections.Generic;

namespace BPChecklist
{
    public struct MemRegion
    {
        public long Base;
        public long Size;
        public bool Writable;
    }

    /// <summary>Read-only view of another process's memory (Windows ReadProcessMemory, Linux /proc/PID/mem).</summary>
    public interface IProcessMemory : IDisposable
    {
        int Pid { get; }
        bool IsAlive { get; }
        /// <summary>Committed, readable regions.</summary>
        IEnumerable<MemRegion> Regions();
        /// <summary>Reads up to count bytes; returns how many were read (0 on failure).</summary>
        int Read(long address, byte[] buffer, int count);
    }

    /// <summary>Memory scanning and reading helpers for the IGT reader.</summary>
    public static class IgtDiscovery
    {
        public const int ChunkSize = 256 * 1024;
        const int MaxHits = 100000;

        [ThreadStatic] static byte[] tlsScanBytes;
        [ThreadStatic] static long[] tlsScanWords;
        [ThreadStatic] static byte[] tls4;
        [ThreadStatic] static byte[] tls8;

        static byte[] ScanByteBuffer(int minSize)
        {
            if (tlsScanBytes == null || tlsScanBytes.Length < minSize) tlsScanBytes = new byte[minSize];
            return tlsScanBytes;
        }

        static long[] ScanWordBuffer(int minLen)
        {
            if (tlsScanWords == null || tlsScanWords.Length < minLen) tlsScanWords = new long[minLen];
            return tlsScanWords;
        }

        static byte[] Buf4() { return tls4 ?? (tls4 = new byte[4]); }
        static byte[] Buf8() { return tls8 ?? (tls8 = new byte[8]); }

        // ------------------------------------------------------------------ scanning primitives

        public static List<long> FindBytes(IProcessMemory mem, byte[] needle, Func<bool> cancelled)
        {
            var hits = new List<long>();
            if (needle == null || needle.Length == 0) return hits;
            var buf = ScanByteBuffer(ChunkSize + needle.Length);

            foreach (var r in mem.Regions())
            {
                for (long off = 0; off < r.Size; off += ChunkSize)
                {
                    if (cancelled != null && cancelled()) return hits;

                    // read a little past the chunk so matches straddling the boundary are seen exactly once
                    int want = (int)Math.Min((long)ChunkSize + needle.Length - 1, r.Size - off);
                    int got = mem.Read(r.Base + off, buf, want);
                    if (got < needle.Length) continue;

                    int limit = Math.Min(got - needle.Length, ChunkSize - 1); // start positions inside this chunk only
                    int i = 0;
                    while (i <= limit)
                    {
                        i = Array.IndexOf(buf, needle[0], i, limit - i + 1);
                        if (i < 0) break;

                        bool match = true;
                        for (int j = 1; j < needle.Length; j++)
                            if (buf[i + j] != needle[j]) { match = false; break; }
                        if (match)
                        {
                            hits.Add(r.Base + off + i);
                            if (hits.Count >= MaxHits) return hits;
                        }
                        i++;
                    }
                }
            }
            return hits;
        }

        /// <summary>Addresses (8-byte aligned) whose 64-bit value is one of the targets.</summary>
        public static List<long> FindWords(IProcessMemory mem, HashSet<long> targets, bool writableOnly, Func<bool> cancelled)
        {
            var hits = new List<long>();
            if (targets == null || targets.Count == 0) return hits;

            long lo = long.MaxValue, hi = long.MinValue;
            foreach (long t in targets) { if (t < lo) lo = t; if (t > hi) hi = t; }

            var buf = ScanByteBuffer(ChunkSize);
            var words = ScanWordBuffer(ChunkSize / 8);

            foreach (var r in mem.Regions())
            {
                if (writableOnly && !r.Writable) continue;
                for (long off = 0; off < r.Size; off += ChunkSize)
                {
                    if (cancelled != null && cancelled()) return hits;

                    int want = (int)Math.Min(ChunkSize, r.Size - off);
                    int got = mem.Read(r.Base + off, buf, want);
                    int n = got / 8;
                    if (n == 0) continue;

                    Buffer.BlockCopy(buf, 0, words, 0, n * 8);
                    for (int i = 0; i < n; i++)
                    {
                        long v = words[i];
                        if (v < lo || v > hi) continue;       // cheap range check before the hash lookup
                        if (!targets.Contains(v)) continue;
                        hits.Add(r.Base + off + (long)i * 8);
                        if (hits.Count >= MaxHits) return hits;
                    }
                }
            }
            return hits;
        }

        public static long ReadLong(IProcessMemory mem, long address)
        {
            var b = Buf8();
            return mem.Read(address, b, 8) < 8 ? 0 : BitConverter.ToInt64(b, 0);
        }

        public static bool TryReadFloat(IProcessMemory mem, long address, out float value)
        {
            var b = Buf4();
            if (mem.Read(address, b, 4) < 4) { value = 0f; return false; }
            value = BitConverter.ToSingle(b, 0);
            return true;
        }

        public static bool SaneTimer(float v)
        {
            return !float.IsNaN(v) && !float.IsInfinity(v) && v >= 0f && v < 10000000f;
        }
    }
}
