using System;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;

namespace BPChecklist
{
    public enum WatchMode
    {
        Appear,     // fire when the picture shows up (after having been absent)
        Disappear   // fire when the picture goes away (after having been seen)
    }

    /// <summary>
    /// Watches a small region of the game window and fires when a calibrated picture appears or disappears.
    /// Used twice: the steps icon appearing (start the timer) and the Explorer Trophy disappearing (stop it).
    ///
    /// Capture: Windows (GDI) and Linux (X11, including XWayland). Needs the game in windowed/borderless mode;
    /// exclusive fullscreen and native Wayland windows capture as black.
    ///
    /// Files in Application.persistentDataPath, per watcher name ("start", "stop"):
    ///   watch_NAME.json   settings (region, window title, threshold ...)
    ///   NAME_ref.bin      calibration reference (raw grayscale)
    ///   NAME_ref.png      the calibration capture as a picture
    /// </summary>
    public class RegionWatcher : MonoBehaviour
    {
        [Serializable]
        class Settings
        {
            public bool enabled = true;
            public string windowTitle = "BLUE PRINCE";
            public bool anchorCenter = false;   // false: offsets from the window's top-left; true: from its centre
            public int x = 16;
            public int y = 16;
            public int width = 220;
            public int height = 110;
            public float threshold = 0.6f;      // 0..1 similarity needed to count as "picture visible"
            public float sampleSeconds = 0.1f;
            public int confirmSamples = 3;      // consecutive samples needed before firing
        }

        public event Action Triggered;

        public bool PreviewActive;              // set by the UI while the settings panel is open
        public string WatchName { get; private set; }
        public WatchMode Mode { get; private set; }
        public bool Enabled { get { return settings != null && settings.enabled; } }
        public bool HasReference { get { return refGray != null; } }
        public float Score { get; private set; }
        public string Status { get; private set; }
        public Texture2D Preview { get; private set; }
        public int RegionWidth { get { return settings != null ? settings.width : 0; } }
        public int RegionHeight { get { return settings != null ? settings.height : 0; } }

        /// <summary>How long ago the first matching/non-matching sample was, when the event fires.</summary>
        public float LeadSeconds { get { return settings == null ? 0f : Mathf.Max(0, settings.confirmSamples - 1) * settings.sampleSeconds; } }

        Settings settings;
        string dataDir;
        float[] refGray;
        int refW, refH;

        bool armed;
        int stage;          // Appear: 0 waiting for absence, 1 ready.  Disappear: 0 waiting to see it, 1 seen.
        int count;
        float nextSample;
        float calibrateAt = -1f;
        bool windowFound;

        // ------------------------------------------------------------------ public API

        public void Initialize(string watchName, WatchMode mode, int x, int y, int width, int height,
                               bool anchorCenter, float sampleSeconds, int confirmSamples, bool enabled = true)
        {
            WatchName = watchName;
            Mode = mode;
            dataDir = Application.persistentDataPath;
            settings = LoadSettings(new Settings
            {
                x = x, y = y, width = width, height = height,
                anchorCenter = anchorCenter, sampleSeconds = sampleSeconds, confirmSamples = confirmSamples, enabled = enabled
            });
            LoadReference();
            Arm();
            Status = WatchName + ": starting...";
        }

        /// <summary>Start waiting for the event (a new run is about to begin / is running).</summary>
        public void Arm() { armed = true; stage = 0; count = 0; }

        /// <summary>Stop waiting for the event.</summary>
        public void Disarm() { armed = false; stage = 0; count = 0; }

        public void SetEnabled(bool value)
        {
            if (settings == null) return;
            settings.enabled = value;
            SaveSettings();
        }

        /// <summary>After the countdown, capture the watched region as the reference picture.</summary>
        public void CalibrateIn(float seconds) { calibrateAt = Time.unscaledTime + seconds; }

        void OnDestroy()
        {
            if (Preview != null) Destroy(Preview);
            CloseCapture();
        }

        // ------------------------------------------------------------------ main loop

        void Update()
        {
            if (settings == null) return;

            if (calibrateAt > 0f)
            {
                float left = calibrateAt - Time.unscaledTime;
                if (left > 0f)
                {
                    Status = "Calibrating in " + Mathf.CeilToInt(left) + "s - switch to the game and show the picture";
                    return;
                }
                calibrateAt = -1f;
                DoCalibrate();
                return;
            }

            if (!settings.enabled && !PreviewActive)
            {
                Status = "off";
                return;
            }

            if (Time.unscaledTime < nextSample) return;
            nextSample = Time.unscaledTime + Mathf.Max(0.02f, settings.sampleSeconds);
            Sample();
        }

        void Sample()
        {
            byte[] bgra; int w, h;
            if (!Capture(out bgra, out w, out h))
            {
                Status = "could not capture the screen (" + CaptureHelp() + ")";
                return;
            }

            if (PreviewActive) UpdatePreview(bgra, w, h);

            if (!HasReference)
            {
                Score = 0f;
                Status = "not calibrated - press Calibrate with the picture visible";
                return;
            }
            if (refW != w || refH != h)
            {
                Score = 0f;
                Status = "region size changed - calibrate again";
                return;
            }

            Score = Ncc(ToGray(bgra, w, h), refGray);
            bool present = Score >= settings.threshold;

            if (armed && settings.enabled)
            {
                if (Mode == WatchMode.Appear)
                {
                    bool clearlyAbsent = Score < settings.threshold - 0.15f;
                    if (clearlyAbsent) { stage = 1; count = 0; }
                    else if (present && stage == 1) { if (++count >= settings.confirmSamples) Fire(); }
                    else count = 0;
                }
                else
                {
                    if (stage == 0)
                    {
                        if (present) { if (++count >= settings.confirmSamples) { stage = 1; count = 0; } }
                        else count = 0;
                    }
                    else
                    {
                        if (!present) { if (++count >= settings.confirmSamples) Fire(); }
                        else count = 0;
                    }
                }
            }

            string state;
            if (!settings.enabled) state = "off";
            else if (!armed) state = "idle";
            else if (Mode == WatchMode.Appear) state = stage == 1 ? "armed, waiting for it to appear" : "waiting for it to disappear first";
            else state = stage == 1 ? "seen, waiting for it to disappear" : "waiting to see it";

            Status = state + string.Format("  |  match {0:0.00} (needs {1:0.00})", Score, settings.threshold)
                   + (windowFound ? "" : "  |  game window not found, using screen");
        }

        void Fire()
        {
            armed = false;
            count = 0;
            if (Triggered != null) Triggered();
        }

        void DoCalibrate()
        {
            byte[] bgra; int w, h;
            if (!Capture(out bgra, out w, out h))
            {
                Status = "calibration failed: could not capture the screen (" + CaptureHelp() + ")";
                return;
            }

            refGray = ToGray(bgra, w, h);
            refW = w; refH = h;
            UpdatePreview(bgra, w, h);
            SaveReference();
            Arm();
            Status = "calibrated - saved " + WatchName + "_ref.png";
        }

        // ------------------------------------------------------------------ image helpers

        static float[] ToGray(byte[] bgra, int w, int h)
        {
            var g = new float[w * h];
            for (int i = 0, p = 0; i < g.Length; i++, p += 4)
                g[i] = 0.114f * bgra[p] + 0.587f * bgra[p + 1] + 0.299f * bgra[p + 2];
            return g;
        }

        // Normalised cross-correlation: 1 = same pattern, ~0 = unrelated. Ignores overall brightness.
        static float Ncc(float[] a, float[] b)
        {
            int n = a.Length;
            double ma = 0, mb = 0;
            for (int i = 0; i < n; i++) { ma += a[i]; mb += b[i]; }
            ma /= n; mb /= n;

            double sab = 0, saa = 0, sbb = 0;
            for (int i = 0; i < n; i++)
            {
                double da = a[i] - ma, db = b[i] - mb;
                sab += da * db; saa += da * da; sbb += db * db;
            }
            if (saa < 1e-6 || sbb < 1e-6) return 0f;
            return (float)(sab / Math.Sqrt(saa * sbb));
        }

        void UpdatePreview(byte[] bgra, int w, int h)
        {
            if (Preview == null || Preview.width != w || Preview.height != h)
            {
                if (Preview != null) Destroy(Preview);
                Preview = new Texture2D(w, h, TextureFormat.RGBA32, false);
            }
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                int dstRow = (h - 1 - y) * w; // textures are bottom-up, captures are top-down
                for (int x = 0; x < w; x++)
                {
                    int p = (y * w + x) * 4;
                    px[dstRow + x] = new Color32(bgra[p + 2], bgra[p + 1], bgra[p], 255);
                }
            }
            Preview.SetPixels32(px);
            Preview.Apply(false);
        }

        // ------------------------------------------------------------------ persistence

        Settings LoadSettings(Settings defaults)
        {
            string path = Path.Combine(dataDir, "watch_" + WatchName + ".json");
            try
            {
                if (File.Exists(path))
                {
                    var loaded = JsonUtility.FromJson<Settings>(File.ReadAllText(path));
                    if (loaded != null) return loaded;
                }
                else File.WriteAllText(path, JsonUtility.ToJson(defaults, true));
            }
            catch (Exception e) { Debug.LogWarning("[BPChecklist] watch_" + WatchName + ".json: " + e.Message); }
            return defaults;
        }

        void SaveSettings()
        {
            try { File.WriteAllText(Path.Combine(dataDir, "watch_" + WatchName + ".json"), JsonUtility.ToJson(settings, true)); }
            catch (Exception e) { Debug.LogWarning("[BPChecklist] Could not save watch settings: " + e.Message); }
        }

        void SaveReference()
        {
            try
            {
                using (var bw = new BinaryWriter(File.Create(Path.Combine(dataDir, WatchName + "_ref.bin"))))
                {
                    bw.Write(refW); bw.Write(refH);
                    for (int i = 0; i < refGray.Length; i++)
                        bw.Write((byte)Mathf.Clamp(Mathf.RoundToInt(refGray[i]), 0, 255));
                }
                File.WriteAllBytes(Path.Combine(dataDir, WatchName + "_ref.png"), Preview.EncodeToPNG());
            }
            catch (Exception e) { Debug.LogWarning("[BPChecklist] Could not save calibration: " + e.Message); }
        }

        void LoadReference()
        {
            string path = Path.Combine(dataDir, WatchName + "_ref.bin");
            if (!File.Exists(path)) return;
            try
            {
                using (var br = new BinaryReader(File.OpenRead(path)))
                {
                    int w = br.ReadInt32(), h = br.ReadInt32();
                    var g = new float[w * h];
                    for (int i = 0; i < g.Length; i++) g[i] = br.ReadByte();
                    refGray = g; refW = w; refH = h;
                }
            }
            catch (Exception e) { Debug.LogWarning("[BPChecklist] Could not read reference: " + e.Message); refGray = null; }
        }

        // ------------------------------------------------------------------ screen capture

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        // ---------------- Windows (GDI) ----------------
        const int SRCCOPY = 0x00CC0020;

        [StructLayout(LayoutKind.Sequential)] struct POINT { public int x, y; }
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int left, top, right, bottom; }

        [StructLayout(LayoutKind.Sequential)]
        struct BITMAPINFOHEADER
        {
            public uint biSize; public int biWidth; public int biHeight; public ushort biPlanes; public ushort biBitCount;
            public uint biCompression; public uint biSizeImage; public int biXPelsPerMeter; public int biYPelsPerMeter;
            public uint biClrUsed; public uint biClrImportant;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr hWnd, ref POINT p);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr hWnd, out RECT r);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int w, int h);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr dest, int x, int y, int w, int h, IntPtr src, int sx, int sy, int rop);
        [DllImport("gdi32.dll")] static extern int GetDIBits(IntPtr hdc, IntPtr hbmp, uint start, uint lines, byte[] bits, ref BITMAPINFOHEADER bmi, uint usage);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);

        static string CaptureHelp() { return "Windows"; }
        void CloseCapture() { }

        bool Capture(out byte[] bgra, out int w, out int h)
        {
            w = Mathf.Max(8, settings.width);
            h = Mathf.Max(8, settings.height);
            bgra = null;

            int ox = 0, oy = 0;
            int cw = Screen.currentResolution.width, ch = Screen.currentResolution.height;
            windowFound = false;
            IntPtr hwnd = FindWindow(null, settings.windowTitle);
            if (hwnd != IntPtr.Zero)
            {
                var p = new POINT();
                RECT r;
                if (ClientToScreen(hwnd, ref p) && GetClientRect(hwnd, out r))
                {
                    ox = p.x; oy = p.y;
                    cw = r.right - r.left; ch = r.bottom - r.top;
                    windowFound = true;
                }
            }
            if (settings.anchorCenter) { ox += cw / 2; oy += ch / 2; }

            IntPtr screenDc = GetDC(IntPtr.Zero);
            if (screenDc == IntPtr.Zero) return false;
            IntPtr memDc = CreateCompatibleDC(screenDc);
            IntPtr bmp = CreateCompatibleBitmap(screenDc, w, h);
            IntPtr old = SelectObject(memDc, bmp);

            bool ok = BitBlt(memDc, 0, 0, w, h, screenDc, ox + settings.x, oy + settings.y, SRCCOPY);
            SelectObject(memDc, old); // the bitmap must not be selected into a DC for GetDIBits

            if (ok)
            {
                var bih = new BITMAPINFOHEADER
                {
                    biSize = (uint)Marshal.SizeOf(typeof(BITMAPINFOHEADER)),
                    biWidth = w,
                    biHeight = -h,      // negative = top-down rows
                    biPlanes = 1,
                    biBitCount = 32
                };
                bgra = new byte[w * h * 4];
                ok = GetDIBits(screenDc, bmp, 0, (uint)h, bgra, ref bih, 0) != 0;
            }

            DeleteObject(bmp);
            DeleteDC(memDc);
            ReleaseDC(IntPtr.Zero, screenDc);
            return ok;
        }

#elif UNITY_STANDALONE_LINUX || UNITY_EDITOR_LINUX
        // ---------------- Linux (X11 / XWayland) ----------------
        const string X11 = "libX11.so.6";

        delegate int XErrorHandler(IntPtr display, IntPtr errorEvent);
        static readonly XErrorHandler IgnoreErrors = (d, e) => 0; // static: must stay alive while installed

        [StructLayout(LayoutKind.Sequential)]
        struct XWindowAttributes
        {
            public int x, y, width, height, border_width, depth;
            public IntPtr visual;
            public IntPtr root;
            public int klass, bit_gravity, win_gravity, backing_store;
            public IntPtr backing_planes, backing_pixel;
            public int save_under;
            public IntPtr colormap;
            public int map_installed, map_state;
            public IntPtr all_event_masks, your_event_mask, do_not_propagate_mask;
            public int override_redirect;
            public IntPtr screen;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct XImage
        {
            public int width, height, xoffset, format;
            public IntPtr data;
            public int byte_order, bitmap_unit, bitmap_bit_order, bitmap_pad, depth, bytes_per_line, bits_per_pixel;
            public UIntPtr red_mask, green_mask, blue_mask;
        }

        [DllImport(X11)] static extern IntPtr XOpenDisplay(IntPtr name);
        [DllImport(X11)] static extern int XCloseDisplay(IntPtr dpy);
        [DllImport(X11)] static extern IntPtr XDefaultRootWindow(IntPtr dpy);
        [DllImport(X11)] static extern int XQueryTree(IntPtr dpy, IntPtr w, out IntPtr root, out IntPtr parent, out IntPtr children, out uint n);
        [DllImport(X11)] static extern int XFetchName(IntPtr dpy, IntPtr w, out IntPtr name);
        [DllImport(X11)] static extern int XFree(IntPtr data);
        [DllImport(X11)] static extern int XSync(IntPtr dpy, int discard);
        [DllImport(X11)] static extern int XTranslateCoordinates(IntPtr dpy, IntPtr src, IntPtr dst, int sx, int sy, out int dx, out int dy, out IntPtr child);
        [DllImport(X11)] static extern int XGetWindowAttributes(IntPtr dpy, IntPtr w, out XWindowAttributes attrs);
        [DllImport(X11)] static extern IntPtr XGetImage(IntPtr dpy, IntPtr drawable, int x, int y, uint w, uint h, UIntPtr planeMask, int format);
        [DllImport(X11)] static extern int XDestroyImage(IntPtr image);
        [DllImport(X11)] static extern IntPtr XSetErrorHandler(XErrorHandler handler);
        [DllImport(X11, EntryPoint = "XSetErrorHandler")] static extern IntPtr XSetErrorHandlerPtr(IntPtr handler);

        IntPtr dpy;
        IntPtr cachedWin;
        float nextWinLookup;

        static string CaptureHelp() { return "X11 - native Wayland windows can't be captured"; }

        void CloseCapture()
        {
            if (dpy != IntPtr.Zero) { XCloseDisplay(dpy); dpy = IntPtr.Zero; }
        }

        static IntPtr FindWindowByName(IntPtr display, IntPtr parent, string title, int depth)
        {
            IntPtr root, par, children;
            uint n;
            if (XQueryTree(display, parent, out root, out par, out children, out n) == 0) return IntPtr.Zero;

            IntPtr found = IntPtr.Zero;
            try
            {
                for (int i = 0; i < n && found == IntPtr.Zero; i++)
                {
                    IntPtr child = Marshal.ReadIntPtr(children, i * IntPtr.Size);
                    IntPtr namePtr;
                    if (XFetchName(display, child, out namePtr) != 0 && namePtr != IntPtr.Zero)
                    {
                        string name = Marshal.PtrToStringAnsi(namePtr);
                        XFree(namePtr);
                        if (name != null && name.IndexOf(title, StringComparison.OrdinalIgnoreCase) >= 0) { found = child; continue; }
                    }
                    if (depth < 3) found = FindWindowByName(display, child, title, depth + 1);
                }
            }
            finally
            {
                if (children != IntPtr.Zero) XFree(children);
            }
            return found;
        }

        bool Capture(out byte[] bgra, out int w, out int h)
        {
            w = Mathf.Max(8, settings.width);
            h = Mathf.Max(8, settings.height);
            bgra = null;
            windowFound = false;

            if (dpy == IntPtr.Zero)
            {
                dpy = XOpenDisplay(IntPtr.Zero);
                if (dpy == IntPtr.Zero) return false;
            }

            // X errors (e.g. the game window closing) would terminate the process with the default handler.
            IntPtr previous = XSetErrorHandler(IgnoreErrors);
            try
            {
                IntPtr root = XDefaultRootWindow(dpy);

                if (Time.unscaledTime >= nextWinLookup)
                {
                    cachedWin = FindWindowByName(dpy, root, settings.windowTitle, 0);
                    nextWinLookup = Time.unscaledTime + 2f;
                }

                int ox = 0, oy = 0;
                int cw = Screen.currentResolution.width, ch = Screen.currentResolution.height;
                if (cachedWin != IntPtr.Zero)
                {
                    XWindowAttributes at;
                    int dx, dy;
                    IntPtr child;
                    if (XGetWindowAttributes(dpy, cachedWin, out at) != 0
                        && XTranslateCoordinates(dpy, cachedWin, root, 0, 0, out dx, out dy, out child) != 0)
                    {
                        ox = dx; oy = dy; cw = at.width; ch = at.height;
                        windowFound = true;
                    }
                    else cachedWin = IntPtr.Zero;
                }
                if (settings.anchorCenter) { ox += cw / 2; oy += ch / 2; }

                int rx = ox + settings.x, ry = oy + settings.y;

                // XGetImage raises BadMatch when the rectangle leaves the screen, so check first.
                XWindowAttributes rootAttrs;
                if (XGetWindowAttributes(dpy, root, out rootAttrs) == 0) return false;
                if (rx < 0 || ry < 0 || rx + w > rootAttrs.width || ry + h > rootAttrs.height) return false;

                UIntPtr allPlanes = UIntPtr.Size == 8 ? new UIntPtr(ulong.MaxValue) : new UIntPtr(uint.MaxValue);
                IntPtr img = XGetImage(dpy, root, rx, ry, (uint)w, (uint)h, allPlanes, 2 /* ZPixmap */);
                XSync(dpy, 0);
                if (img == IntPtr.Zero) return false;

                try
                {
                    var xi = (XImage)Marshal.PtrToStructure(img, typeof(XImage));
                    if (xi.data == IntPtr.Zero || xi.bits_per_pixel != 32) return false;

                    bgra = new byte[w * h * 4];
                    for (int y = 0; y < h; y++)
                        Marshal.Copy(IntPtr.Add(xi.data, y * xi.bytes_per_line), bgra, y * w * 4, w * 4);
                    return true;
                }
                finally
                {
                    XDestroyImage(img);
                }
            }
            finally
            {
                XSetErrorHandlerPtr(previous);
            }
        }

#else
        static string CaptureHelp() { return "screen capture is only implemented for Windows and Linux"; }
        void CloseCapture() { }

        bool Capture(out byte[] bgra, out int w, out int h)
        {
            bgra = null; w = h = 0;
            return false;
        }
#endif
    }
}
