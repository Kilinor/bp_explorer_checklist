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
    /// Used to stop the timer: the Explorer's Trophy title card appearing, back-dated to the frame the trophy vanished
    /// from the table.
    ///
    /// Capture: Windows (GDI) and Linux (X11, including XWayland). Needs the game in windowed/borderless mode;
    /// exclusive fullscreen and native Wayland windows capture as black.
    ///
    /// Files in Application.persistentDataPath, per watcher name ("stop"):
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
            // box as fractions of the game window (0..1); when set, it replaces x/y/width/height and works at any resolution
            public float relX, relY, relW, relH;
            // > 0: compare only the reference's bright pixels (e.g. the letters of a title), so whatever is behind them
            // - the room, which changes every run - is ignored. The score is the share of those pixels still bright.
            public int maskBright = 0;
            public int liveBright = 185;        // a masked pixel counts as still showing when the live frame is this bright
            // > 0 (mask mode): the letters must also be this much brighter, on average, than a thin ring just outside
            // them (the title's dark outline / whatever is behind). Stops a plain bright wall from passing for the title.
            public int minContrast = 0;
            // seconds between the real event and what this watcher sees (e.g. trophy gone -> title card settled);
            // subtracted from the time when it fires
            public float backdateSeconds = 0f;
            public int version = 0;             // which built-in defaults have been applied (see UpgradeDefaults)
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
        /// <summary>What the watcher is doing; for a few seconds after a calibration, how that went.</summary>
        public string Status { get { return Time.unscaledTime < noticeUntil ? notice : status; } private set { status = value; } }
        string status, notice, builtInName;
        float noticeUntil;
        public string SettingsProblem { get { return settingsFile != null ? settingsFile.Problem : null; } }
        public Texture2D Preview { get; private set; }
        public int RegionWidth { get { return lastW > 0 ? lastW : settings != null ? settings.width : 0; } }
        public int RegionHeight { get { return lastH > 0 ? lastH : settings != null ? settings.height : 0; } }
        public bool UsingBuiltInReference { get; private set; }

        int lastW, lastH;   // size of the last capture
        int[] mask;         // reference pixel indices compared in mask mode (null = whole box, normalised correlation)
        int[] ring;         // pixels 3 px outside the letters, for the contrast check

        /// <summary>Mask mode: mean brightness of the letters minus that of the ring around them (last sample).</summary>
        public float Contrast { get; private set; }

        /// <summary>Time between the real event and the moment this watcher sees it; subtract it when it fires.</summary>
        public float BackdateSeconds { get { return settings == null ? 0f : Mathf.Max(0f, settings.backdateSeconds); } }

        // the letters: reference pixels at least maskBright whose 8 neighbours are too (drops soft, anti-aliased edges)
        void BuildMask()
        {
            mask = null; ring = null;
            if (settings == null || settings.maskBright <= 0 || refGray == null) return;
            var list = new System.Collections.Generic.List<int>();
            for (int y = 1; y < refH - 1; y++)
            {
                for (int x = 1; x < refW - 1; x++)
                {
                    bool all = true;
                    for (int dy = -1; dy <= 1 && all; dy++)
                        for (int dx = -1; dx <= 1 && all; dx++)
                            if (refGray[(y + dy) * refW + x + dx] < settings.maskBright) all = false;
                    if (all) list.Add(y * refW + x);
                }
            }
            if (list.Count < 50) return;
            mask = list.ToArray();

            // ring: within 3 px of a letter pixel but not within 2 (square neighbourhood)
            var core = new bool[refW * refH];
            foreach (int i in mask) core[i] = true;
            bool[] near3 = Dilate(core, refW, refH, 3), near2 = Dilate(core, refW, refH, 2);
            var r = new System.Collections.Generic.List<int>();
            for (int i = 0; i < core.Length; i++) if (near3[i] && !near2[i]) r.Add(i);
            ring = r.Count >= 50 ? r.ToArray() : null;
        }

        // square dilation, done as a horizontal then a vertical pass
        static bool[] Dilate(bool[] src, int w, int h, int r)
        {
            var tmp = new bool[src.Length];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    bool any = false;
                    for (int dx = Math.Max(0, x - r); dx <= Math.Min(w - 1, x + r) && !any; dx++) any = src[y * w + dx];
                    tmp[y * w + x] = any;
                }
            var dst = new bool[src.Length];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    bool any = false;
                    for (int dy = Math.Max(0, y - r); dy <= Math.Min(h - 1, y + r) && !any; dy++) any = tmp[dy * w + x];
                    dst[y * w + x] = any;
                }
            return dst;
        }

        /// <summary>How long ago the first matching/non-matching sample was, when the event fires.</summary>
        public float LeadSeconds { get; private set; }

        Settings settings;
        GuardedFile<Settings> settingsFile;
        string dataDir;
        float[] refGray;
        int refW, refH;

        bool armed;
        int stage;          // Appear: 0 waiting for absence, 1 ready.  Disappear: 0 waiting to see it, 1 seen.
        readonly SampleStreak streak = new SampleStreak();
        float nextSample;
        float calibrateAt = -1f;
        bool windowFound;
        byte[] captureBuf;
        float[] grayBuf;
        float[] resampleBuf;
        Color32[] previewBuf;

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
        public void Arm() { armed = true; ForgetSightings(); }

        /// <summary>True while it is waiting for its event and switched on: it samples from Update, one sample per frame at most.</summary>
        public bool Watching { get { return armed && Enabled; } }

        /// <summary>Stop waiting for the event.</summary>
        public void Disarm() { armed = false; ForgetSightings(); }

        // start the watch over, armed or not
        void ForgetSightings() { stage = 0; streak.Break(); }

        public void SetEnabled(bool value)
        {
            if (settings == null) return;
            settings.enabled = value;
            SaveSettings();
        }

        /// <summary>After the countdown, capture the watched region as the reference picture.</summary>
        public void CalibrateIn(float seconds) { calibrateAt = Time.unscaledTime + seconds; noticeUntil = 0f; }

        void OnDestroy()
        {
            if (Preview != null) Destroy(Preview);
            CloseCapture();
        }

        /// <summary>
        /// Switch to a box given as fractions of the game window, but only if the settings are still the old pixel
        /// defaults (x, y, width, height as passed to Initialize) - never over a box the user changed.
        /// </summary>
        public void UseRelativeRegionIfUnchanged(int oldX, int oldY, int oldW, int oldH,
                                                 float relX, float relY, float relW, float relH, float threshold, int maskBright)
        {
            if (settings == null || settings.relW > 0f) return;
            if (settings.x != oldX || settings.y != oldY || settings.width != oldW || settings.height != oldH) return;
            settings.relX = relX; settings.relY = relY; settings.relW = relW; settings.relH = relH;
            settings.threshold = threshold;
            settings.maskBright = maskBright;
            // the calibration belongs to the box in the file that did not load, not to the pixel defaults standing in
            if (SettingsFileBad) { BuildMask(); return; }
            SaveSettings();

            // an old whole-box reference doesn't fit the new box
            refGray = null; mask = null;
            try { File.Delete(Path.Combine(dataDir, WatchName + "_ref.bin")); } catch (Exception) { }
            Status = WatchName + ": now watching a box at " + relX.ToString("0.###") + "," + relY.ToString("0.###")
                   + " (" + relW.ToString("0.###") + " x " + relH.ToString("0.###") + " of the window)";
        }

        /// <summary>
        /// Apply newer built-in defaults once (tracked by settings.version), also over a settings file saved by an
        /// older version. Values the user can tune later in watch_NAME.json.
        /// </summary>
        public void UpgradeDefaults(int version, float threshold, int confirmSamples, int minContrast, float backdateSeconds)
        {
            if (settings == null || settings.version >= version) return;
            settings.version = version;
            settings.threshold = threshold;
            settings.confirmSamples = confirmSamples;
            settings.minContrast = minContrast;
            settings.backdateSeconds = backdateSeconds;
            if (!SettingsFileBad) SaveSettings();
        }

        /// <summary>Until the user calibrates, compare against a reference picture shipped in Resources (PNG bytes as a TextAsset).</summary>
        public void UseBuiltInReferenceIfNone(string resourceName)
        {
            builtInName = resourceName;
            if (HasReference) return;
            var asset = Resources.Load<TextAsset>(resourceName);
            if (asset == null) return;
            float[] g; int w, h;
            if (!DecodeGray(asset.bytes, out g, out w, out h)) return;
            refGray = g; refW = w; refH = h;
            UsingBuiltInReference = true;
            BuildMask();
        }

        /// <summary>
        /// Calibrate from a screenshot of the whole game window (any resolution): the watched box is cut out of it.
        /// Needs a box in fractions of the window.
        /// </summary>
        public bool CalibrateFromScreenshot(string path, out string message)
        {
            noticeUntil = 0f; // the outcome goes to the caller; an older capture's notice must not sit beside it
            message = null;
            if (settings.relW <= 0f || settings.relH <= 0f) { message = "the box must be set as fractions of the window (relX/relY/relW/relH)"; return false; }
            if (!File.Exists(path)) { message = "put a screenshot of the game window at " + path; return false; }

            byte[] bytes = null;
            try { bytes = File.ReadAllBytes(path); }
            catch (Exception e) { Debug.LogWarning("[BPChecklist] Could not read the screenshot: " + e.Message); }
            float[] full = null; int fw = 0, fh = 0;
            if (bytes == null || !DecodeGray(bytes, out full, out fw, out fh)) { message = "could not read " + Path.GetFileName(path); return false; }

            int x0 = Mathf.Clamp(Mathf.RoundToInt(settings.relX * fw), 0, fw - 1);
            int y0 = Mathf.Clamp(Mathf.RoundToInt(settings.relY * fh), 0, fh - 1);
            int w = Mathf.Clamp(Mathf.RoundToInt(settings.relW * fw), 8, fw - x0);
            int h = Mathf.Clamp(Mathf.RoundToInt(settings.relH * fh), 8, fh - y0);
            var g = new float[w * h];
            for (int y = 0; y < h; y++)
                Array.Copy(full, (y0 + y) * fw + x0, g, y * w, w);

            if (!TryReplaceReference(g, w, h)) { message = "not calibrated: " + NoTitle; return false; }
            message = "calibrated from " + Path.GetFileName(path) + " (" + w + " x " + h + " box of a " + fw + " x " + fh + " screenshot)";
            return true;
        }

        // PNG/JPG bytes -> greyscale, top row first (textures are stored bottom row first)
        static bool DecodeGray(byte[] bytes, out float[] gray, out int w, out int h)
        {
            gray = null; w = h = 0;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!tex.LoadImage(bytes)) return false;
                w = tex.width; h = tex.height;
                var px = tex.GetPixels32();
                gray = new float[w * h];
                for (int y = 0; y < h; y++)
                {
                    int src = (h - 1 - y) * w, dst = y * w;
                    for (int x = 0; x < w; x++)
                    {
                        var c = px[src + x];
                        gray[dst + x] = 0.114f * c.b + 0.587f * c.g + 0.299f * c.r;
                    }
                }
                return true;
            }
            catch (Exception) { return false; }
            finally { Destroy(tex); }
        }

        // where the box is on screen, for a game window whose client area starts at (ox, oy) and is cw x ch
        void Region(int ox, int oy, int cw, int ch, out int rx, out int ry, out int w, out int h)
        {
            if (settings.relW > 0f && settings.relH > 0f)
            {
                rx = ox + Mathf.RoundToInt(settings.relX * cw);
                ry = oy + Mathf.RoundToInt(settings.relY * ch);
                w = Mathf.Max(8, Mathf.RoundToInt(settings.relW * cw));
                h = Mathf.Max(8, Mathf.RoundToInt(settings.relH * ch));
            }
            else
            {
                if (settings.anchorCenter) { ox += cw / 2; oy += ch / 2; }
                rx = ox + settings.x;
                ry = oy + settings.y;
                w = Mathf.Max(8, settings.width);
                h = Mathf.Max(8, settings.height);
            }
            lastW = w; lastH = h;
        }

        // bilinear resize, so a reference taken at one window size still matches at another
        static float[] Resample(float[] src, int sw, int sh, int dw, int dh)
        {
            float[] dst = null;
            return Resample(src, sw, sh, dw, dh, ref dst);
        }

        static float[] Resample(float[] src, int sw, int sh, int dw, int dh, ref float[] dst)
        {
            int count = dw * dh;
            if (dst == null || dst.Length != count) dst = new float[count];
            for (int y = 0; y < dh; y++)
            {
                float fy = Mathf.Clamp((y + 0.5f) * sh / dh - 0.5f, 0f, sh - 1);
                int y0 = (int)fy, y1 = Mathf.Min(y0 + 1, sh - 1);
                float ty = fy - y0;
                for (int x = 0; x < dw; x++)
                {
                    float fx = Mathf.Clamp((x + 0.5f) * sw / dw - 0.5f, 0f, sw - 1);
                    int x0 = (int)fx, x1 = Mathf.Min(x0 + 1, sw - 1);
                    float tx = fx - x0;
                    float top = src[y0 * sw + x0] * (1 - tx) + src[y0 * sw + x1] * tx;
                    float bottom = src[y1 * sw + x0] * (1 - tx) + src[y1 * sw + x1] * tx;
                    dst[y * dw + x] = top * (1 - ty) + bottom * ty;
                }
            }
            return dst;
        }

        // ------------------------------------------------------------------ main loop

        void Update()
        {
            if (settings == null) return;

            if (calibrateAt > 0f)
            {
                streak.Break(); // not watching: samples on either side are not "in a row"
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
                streak.Break();
                Status = "off";
                return;
            }
            if (!armed && !PreviewActive)
            {
                Status = "idle";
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
                streak.Break();
                Status = "could not capture the screen (" + CaptureHelp() + ")";
                return;
            }

            if (PreviewActive) UpdatePreview(bgra, w, h);

            if (!HasReference)
            {
                Score = 0f;
                streak.Break();
                Status = "not calibrated - press Calibrate with the picture visible";
                return;
            }

            bool sameSize = refW == w && refH == h;
            if (!sameSize)
            {
                // a different window size: fine as long as the box has the same shape
                float aspectLive = (float)w / h, aspectRef = (float)refW / refH;
                if (Mathf.Abs(aspectLive - aspectRef) / aspectRef > 0.1f)
                {
                    Score = 0f;
                    streak.Break();
                    Status = "box shape changed (" + w + "x" + h + " vs reference " + refW + "x" + refH + ") - calibrate again";
                    return;
                }
            }

            if (mask != null && sameSize)
            {
                // the common case: grey only the mask and ring pixels, not the whole region (#146)
                float contrast;
                float score;
                MaskScore.Measure(bgra, mask, ring, settings.liveBright, out score, out contrast);
                Score = score;
                if (ring != null)
                {
                    Contrast = contrast;
                    // bright, but not shaped like the letters (a white wall, a flash): not the title
                    if (settings.minContrast > 0 && Contrast < settings.minContrast) Score = 0f;
                }
            }
            else
            {
                float[] live = ToGray(bgra, w, h, ref grayBuf);
                if (!sameSize) live = Resample(live, w, h, refW, refH, ref resampleBuf);
                if (mask != null)
                {
                    int on = 0;
                    double sumLetters = 0;
                    foreach (int i in mask) { if (live[i] >= settings.liveBright) on++; sumLetters += live[i]; }
                    Score = (float)on / mask.Length;
                    if (ring != null)
                    {
                        double sumRing = 0;
                        foreach (int i in ring) sumRing += live[i];
                        Contrast = (float)(sumLetters / mask.Length - sumRing / ring.Length);
                        // bright, but not shaped like the letters (a white wall, a flash): not the title
                        if (settings.minContrast > 0 && Contrast < settings.minContrast) Score = 0f;
                    }
                }
                else Score = Ncc(live, refGray);
            }
            bool present = Score >= settings.threshold;
            double now = Time.unscaledTimeAsDouble;

            if (armed && settings.enabled)
            {
                if (Mode == WatchMode.Appear)
                {
                    bool clearlyAbsent = Score < settings.threshold - 0.15f;
                    if (clearlyAbsent) { stage = 1; streak.Break(); }
                    else if (present && stage == 1) { if (streak.Add(now, settings.confirmSamples)) Fire(now); }
                    else streak.Break();
                }
                else
                {
                    if (stage == 0)
                    {
                        if (present) { if (streak.Add(now, settings.confirmSamples)) { stage = 1; streak.Break(); } }
                        else streak.Break();
                    }
                    else
                    {
                        if (!present) { if (streak.Add(now, settings.confirmSamples)) Fire(now); }
                        else streak.Break();
                    }
                }
            }
            else streak.Break();

            string state;
            if (!settings.enabled) state = "off";
            else if (!armed) state = "idle";
            else if (Mode == WatchMode.Appear) state = stage == 1 ? "armed, waiting for it to appear" : "waiting for it to disappear first";
            else state = stage == 1 ? "seen, waiting for it to disappear" : "waiting to see it";

            if (PreviewActive)
            {
                Status = state + string.Format("  |  match {0:0.00} (needs {1:0.00})", Score, settings.threshold)
                       + (UsingBuiltInReference ? "  |  built-in reference" : "")
                       + (mask != null ? "  |  letters only (" + mask.Length + " px" + (ring != null && settings.minContrast > 0
                            ? string.Format(", contrast {0:0} / {1}", Contrast, settings.minContrast) : "") + ")" : "")
                       + (windowFound ? "" : "  |  game window not found, using screen");
            }
            else Status = state;
        }

        void Fire(double now)
        {
            LeadSeconds = (float)streak.Age(now); // measured: samples wait for a frame, so they run late
            armed = false;
            streak.Break();
            if (Triggered != null) Triggered();
        }

        void DoCalibrate()
        {
            byte[] bgra; int w, h;
            if (!Capture(out bgra, out w, out h))
            {
                Notice("calibration failed: could not capture the screen (" + CaptureHelp() + ")");
                return;
            }
            UseCapture(bgra, w, h);
        }

        void UseCapture(byte[] bgra, int w, int h)
        {
            UpdatePreview(bgra, w, h);
            Notice(TryReplaceReference(ToGray(bgra, w, h), w, h)
                ? "calibrated - saved " + WatchName + "_ref.png"
                : "not calibrated: " + NoTitle);
        }

        const string NoTitle = "no bright title text in the picture, the old reference is kept";

        void Notice(string text)
        {
            status = notice = text;
            noticeUntil = Time.unscaledTime + 6f;
        }

        // A new reference must pass what a live sample of the title has to: enough bright letters that stand out from
        // what is around them. Anything else (a dark or blank screen) leaves the working reference alone (#179)
        bool TryReplaceReference(float[] g, int w, int h)
        {
            float[] oldGray = refGray;
            int oldW = refW, oldH = refH;
            refGray = g; refW = w; refH = h;
            BuildMask();
            if (!LooksLikeTitle())
            {
                refGray = oldGray; refW = oldW; refH = oldH;
                BuildMask();
                return false;
            }
            UsingBuiltInReference = false;
            SaveReference();
            ForgetSightings();
            return true;
        }

        bool LooksLikeTitle()
        {
            if (settings.maskBright <= 0) // whole-box comparison (a box of the user's own): only asks for something bright, not all over
            {
                int bright = 0;
                foreach (float v in refGray) if (v >= settings.liveBright) bright++;
                return bright >= 50 && bright < refGray.Length * 9 / 10;
            }
            if (mask == null || ring == null) return false;
            double letters = 0, around = 0;
            foreach (int i in mask) letters += refGray[i];
            foreach (int i in ring) around += refGray[i];
            return letters / mask.Length - around / ring.Length >= settings.minContrast;
        }

        /// <summary>Drop the user's calibration (a copy stays as NAME_ref.bin.old) and use the shipped picture again.</summary>
        public void UseBuiltIn()
        {
            calibrateAt = -1f;
            try
            {
                string path = Path.Combine(dataDir, WatchName + "_ref.bin");
                if (File.Exists(path))
                {
                    File.Copy(path, path + ".old", true);
                    File.Delete(path);
                }
                File.Delete(Path.Combine(dataDir, WatchName + "_ref.png"));
            }
            catch (Exception e) { Notice("could not remove the calibration: " + e.Message); return; }

            refGray = null; mask = null; ring = null;
            UseBuiltInReferenceIfNone(builtInName);
            ForgetSightings();
            Notice("using the built-in reference");
        }

        // ------------------------------------------------------------------ image helpers

        static float[] ToGray(byte[] bgra, int w, int h)
        {
            float[] g = null;
            return ToGray(bgra, w, h, ref g);
        }

        static float[] ToGray(byte[] bgra, int w, int h, ref float[] g)
        {
            int count = w * h;
            if (g == null || g.Length != count) g = new float[count];
            for (int i = 0, p = 0; i < count; i++, p += 4)
                g[i] = 0.114f * bgra[p] + 0.587f * bgra[p + 1] + 0.299f * bgra[p + 2];
            return g;
        }

        byte[] EnsureCaptureBuffer(int w, int h)
        {
            int len = w * h * 4;
            if (captureBuf == null || captureBuf.Length != len) captureBuf = new byte[len];
            return captureBuf;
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
            int count = w * h;
            if (previewBuf == null || previewBuf.Length != count) previewBuf = new Color32[count];
            var px = previewBuf;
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
            string name = "watch_" + WatchName + ".json";
            string path = Path.Combine(dataDir, name);
            settingsFile = new GuardedFile<Settings>(path, JsonUtility.FromJson<Settings>,
                s => JsonUtility.ToJson(s, true), m => Debug.LogWarning("[BPChecklist] " + name + ": " + m));
            return settingsFile.LoadOrCreate(defaults);
        }

        // A file that did not load (a typo made by hand, say) is the user's to repair: only a change they make in the
        // app writes over it, and a copy is kept then (see GuardedFile)
        bool SettingsFileBad { get { return settingsFile.State != FileState.Ok || settingsFile.Lost; } }

        void SaveSettings() { settingsFile.Write(settings); }

        void SaveReference()
        {
            try
            {
                var bin = new MemoryStream();
                using (var bw = new BinaryWriter(bin))
                {
                    bw.Write(refW); bw.Write(refH);
                    for (int i = 0; i < refGray.Length; i++)
                        bw.Write((byte)Mathf.Clamp(Mathf.RoundToInt(refGray[i]), 0, 255));
                    bw.Flush();
                    SafeFile.WriteAllBytes(Path.Combine(dataDir, WatchName + "_ref.bin"), bin.ToArray());
                }
                var tex = new Texture2D(refW, refH, TextureFormat.RGBA32, false);
                var px = new Color32[refW * refH];
                for (int y = 0; y < refH; y++)
                    for (int x = 0; x < refW; x++)
                    {
                        byte v = (byte)Mathf.Clamp(Mathf.RoundToInt(refGray[y * refW + x]), 0, 255);
                        px[(refH - 1 - y) * refW + x] = new Color32(v, v, v, 255);   // textures are bottom row first
                    }
                tex.SetPixels32(px);
                tex.Apply(false);
                SafeFile.WriteAllBytes(Path.Combine(dataDir, WatchName + "_ref.png"), tex.EncodeToPNG());
                Destroy(tex);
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
                BuildMask();
            }
            catch (Exception e) { Debug.LogWarning("[BPChecklist] Could not read reference: " + e.Message); refGray = null; }
        }

        // ------------------------------------------------------------------ screen capture
        // The editor runs on its host OS whatever the build target is, so the host decides there; a player, its target.

#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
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
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr hWnd);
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

        IntPtr memDc, bmp;
        int bmpW, bmpH;
        WindowCache gameWindow;

        static string CaptureHelp() { return "Windows"; }

        void CloseCapture()
        {
            if (bmp != IntPtr.Zero) { DeleteObject(bmp); bmp = IntPtr.Zero; }
            if (memDc != IntPtr.Zero) { DeleteDC(memDc); memDc = IntPtr.Zero; }
            bmpW = bmpH = 0;
        }

        bool Capture(out byte[] bgra, out int w, out int h)
        {
            bgra = null;

            int ox = 0, oy = 0;
            int cw = Screen.currentResolution.width, ch = Screen.currentResolution.height;
            windowFound = false;
            if (gameWindow == null) gameWindow = new WindowCache(() => FindWindow(null, settings.windowTitle), IsWindow);
            IntPtr hwnd = gameWindow.Get(Time.unscaledTimeAsDouble);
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
            int rx, ry;
            Region(ox, oy, cw, ch, out rx, out ry, out w, out h);

            IntPtr screenDc = GetDC(IntPtr.Zero);
            if (screenDc == IntPtr.Zero) return false;

            if (memDc == IntPtr.Zero) memDc = CreateCompatibleDC(screenDc);
            if (bmp == IntPtr.Zero || bmpW != w || bmpH != h)
            {
                if (bmp != IntPtr.Zero) { DeleteObject(bmp); bmp = IntPtr.Zero; }
                bmp = CreateCompatibleBitmap(screenDc, w, h);
                bmpW = w;
                bmpH = h;
            }

            bool ok = false;
            if (memDc != IntPtr.Zero && bmp != IntPtr.Zero)
            {
                IntPtr old = SelectObject(memDc, bmp);
                ok = BitBlt(memDc, 0, 0, w, h, screenDc, rx, ry, SRCCOPY);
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
                    bgra = EnsureCaptureBuffer(w, h);
                    ok = GetDIBits(screenDc, bmp, 0, (uint)h, bgra, ref bih, 0) != 0;
                }
            }

            ReleaseDC(IntPtr.Zero, screenDc);
            if (!ok) CloseCapture();
            return ok;
        }

#elif UNITY_EDITOR_LINUX || (UNITY_STANDALONE_LINUX && !UNITY_EDITOR)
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

        // The whole title must match: a browser or editor on a Blue Prince page is not the game. One written in the same
        // case wins, so that a file manager on the "Blue Prince" folder doesn't pass for "BLUE PRINCE".
        static IntPtr FindWindowByName(IntPtr display, IntPtr parent, string title)
        {
            IntPtr otherCase = IntPtr.Zero;
            IntPtr exact = SearchWindows(display, parent, title, 0, ref otherCase);
            return exact != IntPtr.Zero ? exact : otherCase;
        }

        static IntPtr SearchWindows(IntPtr display, IntPtr parent, string title, int depth, ref IntPtr otherCase)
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
                        if (string.Equals(name, title, StringComparison.Ordinal)) { found = child; continue; }
                        if (otherCase == IntPtr.Zero && string.Equals(name, title, StringComparison.OrdinalIgnoreCase)) otherCase = child;
                    }
                    if (depth < 3) found = SearchWindows(display, child, title, depth + 1, ref otherCase);
                }
            }
            finally
            {
                if (children != IntPtr.Zero) XFree(children);
            }
            return found;
        }

        // one rectangle of a window (or of the root) as top-down BGRA in the shared buffer
        bool Grab(IntPtr drawable, int x, int y, int w, int h, out byte[] bgra)
        {
            bgra = null;
            UIntPtr allPlanes = UIntPtr.Size == 8 ? new UIntPtr(ulong.MaxValue) : new UIntPtr(uint.MaxValue);
            IntPtr img = XGetImage(dpy, drawable, x, y, (uint)w, (uint)h, allPlanes, 2 /* ZPixmap */);
            XSync(dpy, 0);
            if (img == IntPtr.Zero) return false;

            try
            {
                var xi = (XImage)Marshal.PtrToStructure(img, typeof(XImage));
                if (xi.data == IntPtr.Zero || xi.bits_per_pixel != 32) return false;

                bgra = EnsureCaptureBuffer(w, h);
                for (int row = 0; row < h; row++)
                    Marshal.Copy(IntPtr.Add(xi.data, row * xi.bytes_per_line), bgra, row * w * 4, w * 4);
                return true;
            }
            finally
            {
                XDestroyImage(img);
            }
        }

        bool Capture(out byte[] bgra, out int w, out int h)
        {
            w = h = 8;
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
                    cachedWin = FindWindowByName(dpy, root, settings.windowTitle);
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
                int rx, ry;
                Region(ox, oy, cw, ch, out rx, out ry, out w, out h);

                // Under XWayland the root window cannot be read (XGetImage on it always raises BadMatch), but the game
                // window can, so read from that whenever the box lies inside it.
                if (windowFound && CaptureRect.Inside(rx - ox, ry - oy, w, h, cw, ch)
                    && Grab(cachedWin, rx - ox, ry - oy, w, h, out bgra))
                    return true;

                // XGetImage raises BadMatch when the rectangle leaves the screen, so check first.
                XWindowAttributes rootAttrs;
                if (XGetWindowAttributes(dpy, root, out rootAttrs) == 0) return false;
                if (!CaptureRect.Inside(rx, ry, w, h, rootAttrs.width, rootAttrs.height)) return false;

                return Grab(root, rx, ry, w, h, out bgra);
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
