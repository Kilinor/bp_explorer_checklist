using System;

namespace BPChecklist
{
    /// <summary>
    /// Keeps the handle of a window that was searched for by name. It is searched for again at once when the window
    /// has gone, and otherwise every few seconds, not on every capture.
    /// </summary>
    public class WindowCache
    {
        public const double LookupSeconds = 2.0;

        readonly Func<IntPtr> find;
        readonly Func<IntPtr, bool> exists;
        IntPtr handle;
        double nextLookup;

        public WindowCache(Func<IntPtr> find, Func<IntPtr, bool> exists)
        {
            this.find = find;
            this.exists = exists;
        }

        /// <summary>The window as of `now`, or zero when there is none.</summary>
        public IntPtr Get(double now)
        {
            if (now >= nextLookup || (handle != IntPtr.Zero && !exists(handle)))
            {
                handle = find();
                nextLookup = now + LookupSeconds;
            }
            return handle;
        }
    }
}
