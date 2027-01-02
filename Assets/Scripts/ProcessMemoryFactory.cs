using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace BPChecklist
{
    /// <summary>Opens another process for reading. Windows: ReadProcessMemory. Linux: /proc/PID/mem (works for Proton games).</summary>
    public static class ProcessMemoryFactory
    {
        /// <summary>
        /// Null on failure: <paramref name="error"/> says why, <paramref name="notRunning"/> that there is simply no
        /// such process (yet).
        /// </summary>
        public static IProcessMemory Open(string processName, out string error, out bool notRunning)
        {
            error = null;
            notRunning = false;
            // the editor runs on its host OS whatever the build target is
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
            return WinProcessMemory.Open(processName, out error, out notRunning);
#elif UNITY_EDITOR_LINUX || (UNITY_STANDALONE_LINUX && !UNITY_EDITOR)
            return LinuxProcessMemory.Open(processName, out error, out notRunning);
#else
            error = "reading game memory is only implemented for Windows and Linux";
            return null;
#endif
        }

        // Candidates are (memory used, pid). The largest one that opens is taken: another user's game can't be opened,
        // however large it is (#178). open returns a handle, or minus an error code; if none opens, the largest one's.
        static long OpenLargest(List<KeyValuePair<long, int>> candidates, Func<int, long> open, out int pid)
        {
            candidates.Sort((a, b) => b.Key.CompareTo(a.Key));
            pid = 0;
            long firstError = 0;
            foreach (var candidate in candidates)
            {
                long handle = open(candidate.Value);
                if (handle > 0) { pid = candidate.Value; return handle; }
                if (pid == 0) { pid = candidate.Value; firstError = handle; }
            }
            return firstError;
        }

#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
        sealed class WinProcessMemory : IProcessMemory
        {
            [StructLayout(LayoutKind.Sequential)]
            struct MEMORY_BASIC_INFORMATION
            {
                public IntPtr BaseAddress;
                public IntPtr AllocationBase;
                public uint AllocationProtect;
                public ushort PartitionId;
                public UIntPtr RegionSize;
                public uint State;
                public uint Protect;
                public uint Type;
            }

            [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
            [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
            [DllImport("kernel32.dll", SetLastError = true)] static extern bool ReadProcessMemory(IntPtr h, IntPtr addr, byte[] buf, IntPtr size, out IntPtr read);
            [DllImport("kernel32.dll")] static extern IntPtr VirtualQueryEx(IntPtr h, IntPtr addr, out MEMORY_BASIC_INFORMATION mbi, IntPtr len);
            [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(IntPtr h, out uint code);

            readonly IntPtr handle;
            public int Pid { get; private set; }

            WinProcessMemory(IntPtr h, int pid) { handle = h; Pid = pid; }

            public static IProcessMemory Open(string processName, out string error, out bool notRunning)
            {
                error = null;
                notRunning = false;
                System.Diagnostics.Process[] procs;
                try { procs = System.Diagnostics.Process.GetProcessesByName(processName); }
                catch (Exception e) { error = e.Message; return null; }
                if (procs.Length == 0) { error = "not running"; notRunning = true; return null; }

                var candidates = new List<KeyValuePair<long, int>>();   // working set, pid
                try
                {
                    foreach (var p in procs)
                    {
                        long ws = -1;                                   // unreadable: tried last
                        try { ws = p.WorkingSet64; } catch (Exception) { }
                        try { if (p.Id > 0) candidates.Add(new KeyValuePair<long, int>(ws, p.Id)); } catch (Exception) { }
                    }
                }
                finally
                {
                    foreach (var p in procs) p.Dispose();
                }
                if (candidates.Count == 0) { error = "not running"; notRunning = true; return null; }

                int pid;
                long h = OpenLargest(candidates, OpenHandle, out pid);
                if (h <= 0)
                {
                    error = "OpenProcess failed, error " + (-h) + " (run this app and the game as the same user, not one as admin)";
                    return null;
                }
                return new WinProcessMemory((IntPtr)h, pid);
            }

            // the handle, or minus the error code
            static long OpenHandle(int pid)
            {
                IntPtr h = OpenProcess(0x0410 /* QUERY_INFORMATION | VM_READ */, false, pid);
                return h != IntPtr.Zero ? (long)h : -Math.Max(1, Marshal.GetLastWin32Error());
            }

            public bool IsAlive
            {
                get
                {
                    uint code;
                    return GetExitCodeProcess(handle, out code) && code == 259; // STILL_ACTIVE
                }
            }

            public IEnumerable<MemRegion> Regions()
            {
                long addr = 0;
                int size = Marshal.SizeOf(typeof(MEMORY_BASIC_INFORMATION));
                MEMORY_BASIC_INFORMATION mbi;
                while (addr < 0x7FFFFFFFFFFFL && VirtualQueryEx(handle, (IntPtr)addr, out mbi, (IntPtr)size) != IntPtr.Zero)
                {
                    long b = (long)mbi.BaseAddress;
                    long sz = (long)(ulong)mbi.RegionSize;
                    if (sz <= 0) break;

                    bool committed = mbi.State == 0x1000;                                   // MEM_COMMIT
                    bool readable = (mbi.Protect & 0xEE) != 0 && (mbi.Protect & 0x101) == 0; // not NOACCESS / GUARD
                    if (committed && readable)
                        yield return new MemRegion { Base = b, Size = sz, Writable = (mbi.Protect & 0xCC) != 0 };

                    addr = b + sz;
                }
            }

            public int Read(long address, byte[] buffer, int count)
            {
                IntPtr read;
                ReadProcessMemory(handle, (IntPtr)address, buffer, (IntPtr)count, out read);
                return (int)read;
            }

            public void Dispose() { CloseHandle(handle); }
        }
#endif

#if UNITY_EDITOR_LINUX || (UNITY_STANDALONE_LINUX && !UNITY_EDITOR)
        sealed class LinuxProcessMemory : IProcessMemory
        {
            [DllImport("libc", SetLastError = true)] static extern int open(string path, int flags);
            [DllImport("libc")] static extern int close(int fd);
            [DllImport("libc", SetLastError = true)] static extern IntPtr pread(int fd, byte[] buf, UIntPtr count, long offset);

            readonly int fd;
            public int Pid { get; private set; }

            LinuxProcessMemory(int fd, int pid) { this.fd = fd; Pid = pid; }

            public static IProcessMemory Open(string processName, out string error, out bool notRunning)
            {
                error = null;
                notRunning = false;
                string seen;
                List<int> pids = FindPids(processName, out seen);
                if (pids.Count == 0) { error = "not running" + seen; notRunning = true; return null; }

                int pid;
                int fd = OpenFirst(pids, OpenMem, out pid);
                if (fd < 0)
                {
                    int errno = -fd;
                    error = "cannot read the game's memory (/proc/" + pid + "/mem, errno " + errno + ")"
                          + (errno == 13 || errno == 1
                              ? ": allow it with 'sudo sysctl kernel.yama.ptrace_scope=0', or run this app as a Windows build in the game's Proton prefix"
                              : "");
                    return null;
                }
                return new LinuxProcessMemory(fd, pid);
            }

            // the file descriptor, or minus errno
            static int OpenMem(int pid)
            {
                int fd = open("/proc/" + pid + "/mem", 0 /* O_RDONLY */);
                return fd >= 0 ? fd : -Math.Max(1, Marshal.GetLastWin32Error());
            }

            // The first candidate that opens: another user's process can't be, however large it is (#176).
            // If none opens, the first one's pid and error.
            static int OpenFirst(List<int> pids, Func<int, int> openMem, out int pid)
            {
                pid = 0;
                int firstError = -1;
                foreach (int candidate in pids)
                {
                    int fd = openMem(candidate);
                    if (fd >= 0) { pid = candidate; return fd; }
                    if (pid == 0) { pid = candidate; firstError = fd; }
                }
                return firstError;
            }

            // The Windows game runs under Proton/Wine; its process name (comm, max 15 chars) is "BLUE PRINCE.exe".
            // Several processes can match (wrappers, helpers); the one using the most memory is the game, so it comes first.
            static List<int> FindPids(string name, out string seen)
            {
                string want = name.ToLowerInvariant();
                var matches = new List<KeyValuePair<long, int>>();     // resident pages, pid
                var found = new List<string>();
                try
                {
                    foreach (string dir in Directory.GetDirectories("/proc"))
                    {
                        int pid;
                        if (!int.TryParse(Path.GetFileName(dir), out pid)) continue;
                        string comm;
                        try { comm = File.ReadAllText(dir + "/comm").Trim(); }
                        catch (Exception) { continue; }
                        string lc = comm.ToLowerInvariant();
                        if (!(lc.StartsWith(want) || want.StartsWith(lc) && lc.Length >= 10)) continue;

                        long rss = ReadRssPages(pid);
                        found.Add(pid + " \"" + comm + "\" " + (rss * 4 / 1024) + " MB");
                        matches.Add(new KeyValuePair<long, int>(rss, pid));
                    }
                }
                catch (Exception) { }
                seen = found.Count == 0 ? " (no process named \"" + name + "*\")" : " (candidates: " + string.Join(", ", found.ToArray()) + ")";
                return LargestFirst(matches);
            }

            // pids of (resident pages, pid) matches, the most pages first
            static List<int> LargestFirst(List<KeyValuePair<long, int>> matches)
            {
                matches.Sort((a, b) => b.Key.CompareTo(a.Key));
                return matches.ConvertAll(m => m.Value);
            }

            // resident pages from /proc/PID/statm (second field); 0 if unreadable
            static long ReadRssPages(int pid)
            {
                try
                {
                    string[] f = File.ReadAllText("/proc/" + pid + "/statm").Split(' ');
                    long v;
                    return f.Length > 1 && long.TryParse(f[1], out v) ? v : 0;
                }
                catch (Exception) { return 0; }
            }

            public bool IsAlive { get { return Directory.Exists("/proc/" + Pid); } }

            static string[] ReadMaps(int pid)
            {
                try { return File.ReadAllLines("/proc/" + pid + "/maps"); }
                catch (Exception) { return new string[0]; }
            }

            public IEnumerable<MemRegion> Regions()
            {
                foreach (string line in ReadMaps(Pid))
                {
                    string[] parts = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length < 2 || parts[1].Length < 2 || parts[1][0] != 'r') continue;
                    if (parts.Length >= 6 && (parts[5] == "[vvar]" || parts[5] == "[vsyscall]" || parts[5] == "[vdso]")) continue;

                    int dash = parts[0].IndexOf('-');
                    if (dash < 0) continue;
                    long start, end;
                    try
                    {
                        start = Convert.ToInt64(parts[0].Substring(0, dash), 16);
                        end = Convert.ToInt64(parts[0].Substring(dash + 1), 16);
                    }
                    catch (Exception) { continue; }
                    if (end <= start) continue;

                    yield return new MemRegion { Base = start, Size = end - start, Writable = parts[1][1] == 'w' };
                }
            }

            public int Read(long address, byte[] buffer, int count)
            {
                long n = (long)pread(fd, buffer, (UIntPtr)(uint)count, address);
                return n < 0 ? 0 : (int)n;
            }

            public void Dispose() { close(fd); }
        }
#endif
    }
}
