using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;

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

    public sealed class IgtOptions
    {
        public string ClassName = "StatsLogger";
        public int TimerOffset = 0xB0;                                   // StatsLogger._recordTimer (from the community autosplitter)
        public int RoomIdOffset = 0x70;                                  // StatsLogger._lastRoomID (int)
        public int EventsOffset = 0xB8;                                  // a reference field: null or an object pointer
        public int[] NameOffsets = { 0x40, 0x48, 0x50, 0x38, 0x58 };    // where MonoClass.name may sit inside the class struct
    }

    public sealed class IgtDiscoveryResult
    {
        public bool ClassFound;                                     // the class name string exists in the process
        public List<long> VTables = new List<long>();               // MonoVTable candidates for the class
        public List<long> Instances = new List<long>();             // objects whose header points at one of those vtables
        public long ChainPointer;                                   // static-data block whose first field is the active instance (0 = not found)
        public long ChainSlot;                                      // address (inside a vtable) that holds ChainPointer
        public HashSet<long> ClassStructs = new HashSet<long>();    // MonoClass candidates found so far
        public List<long> NameStrings = new List<long>();           // the class name in metadata (stable for the process)
    }

    /// <summary>
    /// Finds the game's StatsLogger object without any helper: it follows Mono's own structures through memory.
    ///
    ///   "StatsLogger\0" string  ->  MonoClass.name pointer  ->  class struct K
    ///   K  ->  MonoVTable (its first field is the class pointer)
    ///   vtable  ->  object header (first field of every instance is the vtable pointer)
    ///   vtable  ->  static data block  ->  first static field = the active instance   (what the autosplitter reads)
    ///
    /// Only the first field of MonoVTable / MonoObject and the adjacency of Mono's data structures are assumed, so
    /// no per-version offset tables are needed except the position of MonoClass.name (tried at several offsets).
    /// </summary>
    public static class IgtDiscovery
    {
        public const int ChunkSize = 256 * 1024;
        const int MaxHits = 100000;

        [ThreadStatic] static byte[] tlsScanBytes;
        [ThreadStatic] static long[] tlsScanWords;
        [ThreadStatic] static byte[] tls4;
        [ThreadStatic] static byte[] tls8;
        [ThreadStatic] static byte[] tlsVTable;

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
        static byte[] VTableBuf() { return tlsVTable ?? (tlsVTable = new byte[0x300]); }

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

        // ------------------------------------------------------------------ discovery

        public static IgtDiscoveryResult Discover(IProcessMemory mem, IgtOptions opt, Action<string> log, Func<bool> cancelled)
        {
            if (log == null) log = s => { };
            var res = new IgtDiscoveryResult();
            var sw = Stopwatch.StartNew();

            // 1) the class name string (lives in the assembly's metadata)
            var strs = FindBytes(mem, Encoding.ASCII.GetBytes(opt.ClassName + "\0"), cancelled);
            log("scan 1: " + strs.Count + " occurrence(s) of \"" + opt.ClassName + "\"  (" + sw.ElapsedMilliseconds + " ms)");
            if (strs.Count == 0) return res;
            res.ClassFound = true;
            res.NameStrings = strs;

            // 2) pointers to that string = MonoClass.name fields
            sw.Reset(); sw.Start();
            var nameLocs = FindWords(mem, new HashSet<long>(strs), true, cancelled);
            log("scan 2: " + nameLocs.Count + " pointer(s) to the name  (" + sw.ElapsedMilliseconds + " ms)");

            // the class struct starts some unknown (version dependent) number of bytes before the name pointer
            AddClassCandidates(res, nameLocs, opt);
            if (res.ClassStructs.Count == 0) return res;

            // 3) MonoVTable.klass (its first field) points at the class struct
            sw.Reset(); sw.Start();
            int hits;
            res.VTables.AddRange(FindVTables(mem, res.ClassStructs, cancelled, out hits));
            log("scan 3: " + hits + " pointer(s) to class candidates, " + res.VTables.Count + " look like vtables  (" + sw.ElapsedMilliseconds + " ms)");
            if (res.VTables.Count == 0) return res;

            return FindInstances(mem, opt, res, log, cancelled);
        }

        /// <summary>
        /// Mono creates a class's runtime vtable only when the game first uses the class - for StatsLogger, when a run
        /// starts, which can be long after the first scan (e.g. the game was sitting in the main menu). Repeats scan 3
        /// against the class structs found earlier and adds any new vtables. Returns how many were added.
        /// </summary>
        /// <remarks>
        /// Mono also creates the MonoClass itself lazily, so the class struct can be new too: the pointers to the name
        /// found at the main menu can all be lookup-table entries. One memory pass looks for both new name pointers
        /// (new class structs) and pointers to known class structs (vtables); a second pass runs only when new class
        /// structs turned up.
        /// </remarks>
        public static int RefreshVTables(IProcessMemory mem, IgtDiscoveryResult res, Action<string> log, Func<bool> cancelled)
        {
            return RefreshVTables(mem, new IgtOptions(), res, log, cancelled);
        }

        public static int RefreshVTables(IProcessMemory mem, IgtOptions opt, IgtDiscoveryResult res, Action<string> log, Func<bool> cancelled)
        {
            if (log == null) log = s => { };
            if (res.NameStrings.Count == 0 && res.ClassStructs.Count == 0) return 0;
            var sw = Stopwatch.StartNew();

            // pass 1: name pointers and class-struct pointers in one sweep
            var names = new HashSet<long>(res.NameStrings);
            var targets = new HashSet<long>(names);
            targets.UnionWith(res.ClassStructs);
            var hitsAll = FindWords(mem, targets, true, cancelled);

            var nameLocs = new List<long>();
            var classPtrs = new List<long>();
            foreach (long h in hitsAll)
            {
                long v = ReadLong(mem, h);
                if (names.Contains(v)) nameLocs.Add(h);
                if (res.ClassStructs.Contains(v)) classPtrs.Add(h);
            }

            int before = res.ClassStructs.Count;
            AddClassCandidates(res, nameLocs, opt);
            int newClasses = res.ClassStructs.Count - before;

            var found = VTablesFrom(mem, classPtrs, res.ClassStructs);
            if (newClasses > 0)
            {
                // pass 2: the new class structs' vtables
                int hits;
                found.AddRange(FindVTables(mem, res.ClassStructs, cancelled, out hits));
            }

            int added = 0;
            foreach (long v in found)
            {
                if (res.VTables.Contains(v) || res.VTables.Count >= 64) continue;
                res.VTables.Add(v);
                added++;
                log("new vtable 0x" + v.ToString("X"));
            }
            log("rescan: " + nameLocs.Count + " pointer(s) to the name (" + newClasses + " new class candidate(s)), "
                + added + " new vtable(s), " + res.VTables.Count + " in total  (" + sw.ElapsedMilliseconds + " ms)");
            return added;
        }

        static void AddClassCandidates(IgtDiscoveryResult res, List<long> nameLocs, IgtOptions opt)
        {
            foreach (long n in nameLocs)
                foreach (int o in opt.NameOffsets)
                    res.ClassStructs.Add(n - o);
        }

        static List<long> FindVTables(IProcessMemory mem, HashSet<long> classStructs, Func<bool> cancelled, out int pointerHits)
        {
            var classHits = FindWords(mem, classStructs, true, cancelled);
            pointerHits = classHits.Count;
            return VTablesFrom(mem, classHits, classStructs);
        }

        // which of these pointers-to-a-class-struct look like the first field of a MonoVTable
        static List<long> VTablesFrom(IProcessMemory mem, List<long> classHits, HashSet<long> classStructs)
        {
            var vts = new List<long>();
            foreach (long h in classHits)
            {
                long k = ReadLong(mem, h);
                if (!classStructs.Contains(k)) continue;
                if (h >= k - 8 && h < k + 0x20) continue;          // the class struct's own element_class / cast_class
                if (ReadLong(mem, h + 0x10) < 0x10000) continue;   // MonoVTable.domain must look like a pointer
                vts.Add(h);
                if (vts.Count >= 64) break;
            }
            return vts;
        }

        /// <summary>Re-scan for objects (and the static chain) using vtables found earlier.</summary>
        public static IgtDiscoveryResult FindInstances(IProcessMemory mem, IgtOptions opt, IgtDiscoveryResult res, Action<string> log, Func<bool> cancelled)
        {
            if (log == null) log = s => { };
            var sw = Stopwatch.StartNew();

            // 4) every instance starts with a pointer to its vtable; keep only the ones shaped like a StatsLogger
            var headers = FindWords(mem, new HashSet<long>(res.VTables), true, cancelled);
            var objs = new List<long>();
            foreach (long o in headers)
                if (PlausibleInstance(mem, opt, o)) objs.Add(o);
            var objSet = new HashSet<long>(objs);
            log("scan 4: " + headers.Count + " object header(s) pointing at those vtables, " + objs.Count
                + " shaped like " + opt.ClassName + "  (" + sw.ElapsedMilliseconds + " ms)");

            // 5) after the vtable's method slots comes a pointer to the static data block;
            //    its first static field is the active instance, which is what the autosplitter follows
            res.ChainPointer = 0;
            res.ChainSlot = 0;
            foreach (long h in res.VTables)
            {
                var buf = VTableBuf();
                int got = mem.Read(h, buf, buf.Length);
                for (int i = 0x30; i + 8 <= got; i += 8)
                {
                    long p = BitConverter.ToInt64(buf, i);
                    if (p < 0x10000 || (p & 7) != 0) continue;
                    long x = ReadLong(mem, p);
                    if (x != 0 && objSet.Contains(x))
                    {
                        res.ChainPointer = p;
                        res.ChainSlot = h + i;
                        break;
                    }
                }
                if (res.ChainPointer != 0) break;
            }
            log(res.ChainPointer != 0
                ? "static chain found: slot 0x" + res.ChainSlot.ToString("X") + " -> static block 0x" + res.ChainPointer.ToString("X")
                : "static chain not found (falling back to watching instances)");

            res.Instances.Clear();
            foreach (long o in objs)
            {
                res.Instances.Add(o);
                if (res.Instances.Count >= 64) break;
            }
            log(res.Instances.Count + " instance candidate(s)");
            return res;
        }

        /// <summary>
        /// Does the object at o look like a StatsLogger? A sane timer float, a small room-ID int, and a reference field
        /// that is null or a plausible pointer. Rejects the unrelated objects that share a false-positive vtable.
        /// </summary>
        public static bool PlausibleInstance(IProcessMemory mem, IgtOptions opt, long o)
        {
            float timer;
            if (!TryReadFloat(mem, o + opt.TimerOffset, out timer) || !SaneTimer(timer)) return false;

            var b4 = Buf4();
            if (mem.Read(o + opt.RoomIdOffset, b4, 4) < 4) return false;
            int room = BitConverter.ToInt32(b4, 0);
            if (room < -1 || room > 4096) return false;

            long reference = ReadLong(mem, o + opt.EventsOffset);
            if (reference != 0 && (reference < 0x10000 || (reference & 7) != 0 || reference > 0x7FFFFFFFFFFFL)) return false;
            return true;
        }
    }
}
