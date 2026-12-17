using System;
using System.IO;
using System.Runtime.InteropServices;

namespace BPChecklist
{
    public enum LockResult { Acquired, AlreadyRunning, Unavailable }

    /// <summary>
    /// One tracker per data folder (#149): an exclusive lock on a file in the folder, held for the life of the process.
    /// A second instance finds it taken and should quit, instead of loading the same progress.json and overwriting the
    /// first one's ticks. The operating system drops the lock when the process ends, even by a crash, so a stale file
    /// never blocks the next start.
    ///
    /// Windows enforces FileShare.None between processes. Mono on Linux and macOS only enforces it inside one process
    /// (two copies of the app both opened the file), so there the lock is also taken with flock(2).
    /// </summary>
    public sealed class InstanceLock : IDisposable
    {
        public const string FileName = "instance.lock";

        const int LockExclusive = 2, LockNonBlocking = 4;           // LOCK_EX, LOCK_NB (the same on Linux and macOS)
        const int WouldBlockLinux = 11, WouldBlockMac = 35;         // EWOULDBLOCK

        [DllImport("libc", SetLastError = true)]
        static extern int flock(int fd, int operation);

        FileStream stream;

        InstanceLock(FileStream stream) { this.stream = stream; }

        /// <summary>
        /// Takes the lock for `folder`. `Unavailable` (the folder can't be written to, say) is not "already running":
        /// the app starts as before rather than refuse to run.
        /// </summary>
        public static LockResult TryAcquire(string folder, out InstanceLock held)
        {
            held = null;
            string path = Path.Combine(folder, FileName);
            try
            {
                Directory.CreateDirectory(folder);
                var stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                if (Environment.OSVersion.Platform == PlatformID.Unix && TakenElsewhere(stream))
                {
                    stream.Dispose();
                    return LockResult.AlreadyRunning;
                }
                held = new InstanceLock(stream);
                return LockResult.Acquired;
            }
            catch (IOException)
            {
                // the file is there but can't be opened exclusively: somebody holds it
                return File.Exists(path) ? LockResult.AlreadyRunning : LockResult.Unavailable;
            }
            catch (Exception)
            {
                return LockResult.Unavailable;
            }
        }

        // true only when flock says another process holds the file; a missing libc or any other failure is not "taken"
        static bool TakenElsewhere(FileStream stream)
        {
            try
            {
                if (flock((int)stream.SafeFileHandle.DangerousGetHandle(), LockExclusive | LockNonBlocking) == 0) return false;
                int errno = Marshal.GetLastWin32Error();
                return errno == WouldBlockLinux || errno == WouldBlockMac;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public void Dispose()
        {
            if (stream == null) return;
            stream.Dispose();
            stream = null;
        }
    }
}
