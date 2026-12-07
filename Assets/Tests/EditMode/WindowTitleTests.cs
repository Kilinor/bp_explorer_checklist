#if UNITY_EDITOR_LINUX
using System;
using System.Reflection;
using System.Runtime.InteropServices;
using NUnit.Framework;

namespace BPChecklist.Tests
{
    // Searches real X11 windows, all under one parent of the test's own and never mapped, so nothing shows on screen.
    // RegionWatcher is in Assembly-CSharp, which this assembly can't reference, so it is driven by reflection.
    public class WindowTitleTests
    {
        const string X11 = "libX11.so.6";

        [DllImport(X11)] static extern IntPtr XOpenDisplay(IntPtr name);
        [DllImport(X11)] static extern int XCloseDisplay(IntPtr dpy);
        [DllImport(X11)] static extern IntPtr XDefaultRootWindow(IntPtr dpy);
        [DllImport(X11)] static extern IntPtr XCreateSimpleWindow(IntPtr dpy, IntPtr parent, int x, int y, uint w, uint h, uint border, UIntPtr borderColor, UIntPtr background);
        [DllImport(X11)] static extern int XStoreName(IntPtr dpy, IntPtr w, string name);
        [DllImport(X11)] static extern int XDestroyWindow(IntPtr dpy, IntPtr w);

        IntPtr dpy, parent;

        [SetUp]
        public void SetUp()
        {
            dpy = XOpenDisplay(IntPtr.Zero);
            if (dpy == IntPtr.Zero) Assert.Ignore("no X display");
            parent = Window(XDefaultRootWindow(dpy), null);
        }

        [TearDown]
        public void TearDown()
        {
            if (dpy == IntPtr.Zero) return;
            XDestroyWindow(dpy, parent);
            XCloseDisplay(dpy);
        }

        [Test]
        public void A_Title_That_Only_Contains_The_Game_Name_Is_Not_The_Game()
        {
            Window(parent, "BLUE PRINCE - Wiki - Browser");

            Assert.AreEqual(IntPtr.Zero, Find("BLUE PRINCE"));
        }

        [Test]
        public void The_Game_Is_Found_Behind_Windows_Named_After_It()
        {
            // children are listed bottom of the stack first, so these are all searched before the game
            Window(parent, "Blue Prince - Wiki - Browser");
            Window(parent, "Blue Prince");
            IntPtr frame = Window(parent, null); // a window manager's frame
            IntPtr game = Window(frame, "BLUE PRINCE");

            Assert.AreEqual(game, Find("BLUE PRINCE"));
        }

        [Test]
        public void A_Title_Typed_In_Another_Case_Still_Finds_The_Game()
        {
            IntPtr game = Window(parent, "BLUE PRINCE");

            Assert.AreEqual(game, Find("Blue Prince"));
        }

        IntPtr Window(IntPtr under, string name)
        {
            IntPtr window = XCreateSimpleWindow(dpy, under, 0, 0, 10, 10, 0, UIntPtr.Zero, UIntPtr.Zero);
            if (name != null) XStoreName(dpy, window, name);
            return window;
        }

        IntPtr Find(string title)
        {
            Type watcher = Type.GetType("BPChecklist.RegionWatcher, Assembly-CSharp", true);
            MethodInfo method = watcher.GetMethod("FindWindowByName", BindingFlags.Static | BindingFlags.NonPublic);
            return (IntPtr)method.Invoke(null, new object[] { dpy, parent, title });
        }
    }
}
#endif
