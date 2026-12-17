using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace BPChecklist
{
    /// <summary>Whether this app's own window is minimised. Windows only; elsewhere it says no, so nothing is throttled.</summary>
    public static class MinimisedWindow
    {
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr hWnd);

        static readonly WindowCache own = new WindowCache(FindOwn, IsWindow);

        static IntPtr FindOwn()
        {
            try { using (var p = Process.GetCurrentProcess()) return p.MainWindowHandle; }
            catch (Exception) { return IntPtr.Zero; }
        }

        public static bool IsMinimised(double now)
        {
            IntPtr h = own.Get(now);
            return h != IntPtr.Zero && IsIconic(h);
        }
#else
        public static bool IsMinimised(double now) { return false; }
#endif
    }
}
