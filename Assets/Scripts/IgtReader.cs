using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using UnityEngine;

namespace BPChecklist
{
    /// <summary>
    /// Reads the game's own in-game timer (IGT) straight from its memory, the same value the community autosplitter
    /// uses (StatsLogger._recordTimer), without LiveSplit. Windows (native) and Linux (Proton, needs ptrace access).
    ///
    /// A background thread attaches to the game, finds the StatsLogger object (see IgtDiscovery), then polls the timer.
    /// Days are accumulated like the autosplitter does: when the timer goes backwards (a new day) the previous day's time is kept.
    ///
    /// Files in Application.persistentDataPath:
    ///   igt.json   settings (process name, offsets)
    ///   igt_log.txt   what the scanner found and the timer values it sees - send this if IGT doesn't work
    /// </summary>
    public class IgtReader : MonoBehaviour
    {
        [Serializable]
        class Settings
        {
            public bool enabled = true;
            public string processName = "BLUE PRINCE";
            public string className = "StatsLogger";
            public int timerOffset = 176;                              // 0xB0
            public int[] nameOffsets = { 64, 72, 80, 56, 88 };         // MonoClass.name candidates (0x40, 0x48, 0x50, 0x38, 0x58)
            public int pollMs = 16;
            public int rescanSeconds = 10;
            public int waitRescanSeconds = 4;                          // while no active StatsLogger is known (menus, loading)
            public float startLimitSeconds = 120f;                     // a newly seen timer below this can still start the run
        }

        public event Action Started;   // main thread: the in-game timer began counting from 0

        public bool Enabled { get { return settings != null && settings.enabled; } }
        public bool Active { get { lock (gate) { return active; } } }
        public float TotalSeconds { get { lock (gate) { return (float)(baseTimer + current); } } }
        public string Status { get { lock (gate) { return status; } } }

        Settings settings;
        string dataDir;
        int generation;

        readonly object gate = new object();
        bool active;
        double current, baseTimer;
        string status = "IGT: starting...";
        bool armed = true, sawZero, startedPending, rescanRequested;
        float prevTimer = float.NaN;   // previous sample (NaN while the timer can't be read)
        string lastAttachError;        // logged once per distinct reason, not every retry
        long lastSource;               // address of the object the timer was last read from
        DateTime nextTrace;            // periodic timer trace in the log while armed
        string lastRescanKey;          // rescans are only written to the log when their result changes
        DateTime nextRescanReport;
        float lastGood = float.NaN;    // last value read, kept across gaps so a day rollover during a load still counts

        const float StartWindow = 2f;    // a timer below this counts as freshly started
        const float RolloverDrop = 1f;   // the timer going back by more than this = a new day

        StreamWriter logWriter;
        readonly object logGate = new object();

        // ------------------------------------------------------------------ main thread API

        void Awake()
        {
            dataDir = Application.persistentDataPath;
            settings = LoadSettings();
            try { logWriter = new StreamWriter(Path.Combine(dataDir, "igt_log.txt"), false, Encoding.UTF8) { AutoFlush = true }; }
            catch (Exception) { logWriter = null; }
            Log("IGT reader started. process=\"" + settings.processName + "\" class=\"" + settings.className
                + "\" timerOffset=0x" + settings.timerOffset.ToString("X"));
            if (settings.enabled) StartThread(); else SetStatus("IGT: off");
        }

        void OnDestroy()
        {
            generation++;
            lock (logGate) { if (logWriter != null) { logWriter.Dispose(); logWriter = null; } }
        }

        void Update()
        {
            bool fire;
            lock (gate) { fire = startedPending; startedPending = false; }
            if (fire && Started != null) Started();
        }

        public void SetEnabled(bool value)
        {
            settings.enabled = value;
            SaveSettings();
            if (value) { SetStatus("IGT: starting..."); StartThread(); }
            else { generation++; lock (gate) { active = false; } SetStatus("IGT: off"); }
        }

        /// <summary>Wait for the timer to be at 0 and then start counting (a new run is about to begin).</summary>
        public void Arm() { lock (gate) { armed = true; sawZero = false; prevTimer = float.NaN; } }

        /// <summary>Don't fire Started (a run is already in progress).</summary>
        public void Disarm() { lock (gate) { armed = false; } }

        /// <summary>New run: forget the accumulated days and wait for the next start.</summary>
        public void ResetRun()
        {
            lock (gate) { baseTimer = 0; current = 0; armed = true; sawZero = false; prevTimer = float.NaN; lastGood = float.NaN; lastSource = 0; }
        }

        /// <summary>Search the game's memory again.</summary>
        public void Rescan() { lock (gate) { rescanRequested = true; } }

        // ------------------------------------------------------------------ background thread

        void StartThread()
        {
            int gen = ++generation;
            var t = new Thread(() => Loop(gen)) { IsBackground = true, Name = "IgtReader" };
            t.Start();
        }

        void Loop(int gen)
        {
            var opt = new IgtOptions
            {
                ClassName = settings.className,
                TimerOffset = settings.timerOffset,
                NameOffsets = settings.nameOffsets
            };
            Log("options: room id +0x" + opt.RoomIdOffset.ToString("X") + ", reference +0x" + opt.EventsOffset.ToString("X")
                + ", rescan " + settings.waitRescanSeconds + " s while waiting, start limit " + settings.startLimitSeconds + " s");
            Func<bool> cancelled = () => gen != generation || !settings.enabled;
            var b8 = new byte[8];
            var b4 = new byte[4];

            IProcessMemory mem = null;
            IgtDiscoveryResult disc = null;
            DateTime nextScan = DateTime.MinValue;
            DateTime lastMotion = DateTime.UtcNow;
            float[] last = null;
            DateTime[] changedAt = null;
            int pick = -1;

            try
            {
                while (!cancelled())
                {
                    try
                    {
                        // ---- attach
                        if (mem == null || !mem.IsAlive)
                        {
                            if (mem != null) { Log("game process ended"); mem.Dispose(); mem = null; }
                            disc = null; last = null; changedAt = null; pick = -1;
                            lock (gate) { prevTimer = float.NaN; lastGood = float.NaN; }
                            lock (gate) { active = false; }

                            string err;
                            mem = ProcessMemoryFactory.Open(settings.processName, out err);
                            if (mem == null)
                            {
                                if (err != lastAttachError) { Log("attach: " + err); lastAttachError = err; }
                                SetStatus("IGT: waiting for the game (" + err + ")");
                                Sleep(2000, cancelled);
                                continue;
                            }
                            Log("attached to pid " + mem.Pid);
                            lastAttachError = null;
                            nextScan = DateTime.MinValue;
                        }

                        // ---- (re)discover the StatsLogger object
                        bool manual;
                        lock (gate) { manual = rescanRequested; rescanRequested = false; }
                        bool noChain = disc != null && disc.ChainPointer == 0;
                        bool idle = (DateTime.UtcNow - lastMotion).TotalSeconds > 3;

                        if (manual || disc == null && DateTime.UtcNow >= nextScan)
                        {
                            SetStatus("IGT: searching the game's memory...");
                            Log("--- full scan ---");
                            disc = IgtDiscovery.Discover(mem, opt, Log, cancelled);
                            if (cancelled()) break;

                            if (!disc.ClassFound || disc.ClassStructs.Count == 0)
                            {
                                Log("class not found yet; retrying in " + (settings.rescanSeconds * 2) + " s");
                                SetStatus("IGT: " + settings.className + " not found yet (is the game past the title screen?)");
                                disc = null;
                                nextScan = DateTime.UtcNow.AddSeconds(settings.rescanSeconds * 2);
                                continue;
                            }
                            LogCandidates(mem, disc, opt);
                            ResetCandidates(disc, out last, out changedAt, out pick);
                            nextScan = DateTime.UtcNow.AddSeconds(Mathf.Max(1, settings.waitRescanSeconds));
                        }
                        else if (noChain && idle && DateTime.UtcNow >= nextScan)
                        {
                            // no active StatsLogger yet: its vtable and objects appear when a run starts, so look for
                            // new vtables, then for objects and the static link (only logged when the result changes)
                            var lines = new List<string>();
                            IgtDiscovery.RefreshVTables(mem, disc, lines.Add, cancelled);
                            IgtDiscovery.FindInstances(mem, opt, disc, lines.Add, cancelled);
                            string key = disc.VTables.Count + "/" + disc.Instances.Count + "/" + disc.ChainPointer;
                            if (key != lastRescanKey || DateTime.UtcNow >= nextRescanReport)
                            {
                                Log("--- rescan (vtables " + disc.VTables.Count + ", objects " + disc.Instances.Count + ") ---");
                                foreach (var line in lines) Log(line);
                                lastRescanKey = key;
                                nextRescanReport = DateTime.UtcNow.AddSeconds(60);
                            }
                            if (disc.ChainPointer == 0) ResetCandidates(disc, out last, out changedAt, out pick);
                            else LogActive(mem, disc, opt);
                            nextScan = DateTime.UtcNow.AddSeconds(Mathf.Max(1, settings.waitRescanSeconds));
                        }

                        if (disc == null) { Sleep(200, cancelled); continue; }

                        // ---- read the timer
                        bool have = false;
                        bool objectPresent = true;
                        float cur = 0f;
                        long source = 0;
                        string mode;

                        if (disc.ChainPointer != 0)
                        {
                            mode = "chain";
                            long x = ReadLong(mem, disc.ChainPointer, b8);
                            objectPresent = x != 0;
                            if (x != 0 && mem.Read(x + opt.TimerOffset, b4, 4) == 4)
                            {
                                cur = BitConverter.ToSingle(b4, 0);
                                have = IgtDiscovery.SaneTimer(cur);
                                source = x;
                            }
                        }
                        else
                        {
                            mode = disc.Instances.Count + " candidate(s)";
                            DateTime now = DateTime.UtcNow;
                            for (int i = 0; i < disc.Instances.Count; i++)
                            {
                                if (mem.Read(disc.Instances[i] + opt.TimerOffset, b4, 4) != 4) continue;
                                float v = BitConverter.ToSingle(b4, 0);
                                if (!IgtDiscovery.SaneTimer(v)) continue;
                                if (float.IsNaN(last[i])) { last[i] = v; continue; }   // first sample: nothing to compare with yet
                                if (v != last[i]) { changedAt[i] = now; lastMotion = now; last[i] = v; }
                            }

                            // the candidate that changed most recently is the live one
                            DateTime best = DateTime.MinValue;
                            int bi = -1;
                            for (int i = 0; i < changedAt.Length; i++)
                                if (changedAt[i] > best && (now - changedAt[i]).TotalSeconds < 2) { best = changedAt[i]; bi = i; }
                            if (bi >= 0 && bi != pick)
                            {
                                pick = bi;
                                Log("tracking candidate #" + bi + " at 0x" + disc.Instances[bi].ToString("X") + " (timer is changing)");
                            }
                            if (pick >= 0) { cur = last[pick]; have = true; source = disc.Instances[pick]; }
                            objectPresent = pick >= 0;
                        }

                        Process(have, objectPresent, cur, source);
                        SetStatus(have
                            ? "IGT: reading (" + mode + ")  " + cur.ToString("0.00") + " s"
                            : "IGT: found the game (" + mode + "), waiting for a run to start");

                        Sleep(Mathf.Max(5, settings.pollMs), cancelled);
                    }
                    catch (Exception e)
                    {
                        Log("error: " + e.GetType().Name + ": " + e.Message);
                        SetStatus("IGT: error - " + e.Message);
                        Sleep(1500, cancelled);
                    }
                }
            }
            finally
            {
                if (mem != null) mem.Dispose();
            }
        }

        // ---- timer bookkeeping (same logic as the autosplitter: start on 0 -> counting, accumulate across days)

        void Process(bool have, bool objectPresent, float cur, long source)
        {
            lock (gate)
            {
                if (!have)
                {
                    // menu / loading / object recreated: nothing to read right now
                    if (!objectPresent && armed) sawZero = true;   // no active day: the next counting timer can be a start
                    active = false;
                    prevTimer = float.NaN;                         // lastGood is kept on purpose
                    Trace("no timer (" + (objectPresent ? "object present, value not a timer" : "no active object") + ")");
                    return;
                }

                // a different object than before = a new StatsLogger (new run or new day): don't compare across objects,
                // and while armed it counts as a fresh start even if we first see it a few seconds late
                if (source != lastSource)
                {
                    Log("reading the timer from object 0x" + source.ToString("X") + " (timer " + cur.ToString("0.000") + " s)");
                    lastSource = source;
                    prevTimer = float.NaN;
                    if (armed) sawZero = true;
                }

                // A new day restarts the timer. Exact zero is rarely seen at 60 Hz, so a drop of more than a second counts
                // as a rollover, and the previous day's last value is banked - even across a loading gap.
                if (!armed && !float.IsNaN(lastGood) && cur + RolloverDrop < lastGood)
                {
                    baseTimer += lastGood;
                    Log("day rollover: banked " + lastGood.ToString("0.000") + " s, total before today " + baseTimer.ToString("0.000") + " s");
                }

                if (armed)
                {
                    if (cur < StartWindow) sawZero = true;

                    // start = a fresh timer that is counting up. Seen late (the object can take a few seconds to find)
                    // it still starts, back-dated by the timer's own value; a timer already well into a day never does.
                    bool counting = !float.IsNaN(prevTimer) && cur > prevTimer;
                    if (sawZero && counting && cur < settings.startLimitSeconds)
                    {
                        armed = false;
                        baseTimer = 0;
                        startedPending = true;
                        Log("run start: in-game timer counting " + prevTimer.ToString("0.000") + " -> " + cur.ToString("0.000")
                            + " s (clock back-dated by that much)");
                    }
                    else Trace("armed: timer " + cur.ToString("0.000") + (counting ? " counting" : " not moving")
                               + (sawZero ? "" : ", waiting for a fresh timer"));
                }

                prevTimer = cur;
                lastGood = cur;
                current = cur;
                active = true;
            }
        }

        // at most one trace line every 5 s, so the log shows what the reader saw without flooding
        void Trace(string what)
        {
            if (DateTime.UtcNow < nextTrace) return;
            nextTrace = DateTime.UtcNow.AddSeconds(5);
            Log(what);
        }

        void LogActive(IProcessMemory mem, IgtDiscoveryResult disc, IgtOptions opt)
        {
            var b = new byte[8];
            long x = ReadLong(mem, disc.ChainPointer, b);
            if (x == 0) { Log("static block 0x" + disc.ChainPointer.ToString("X") + " -> no active instance yet"); return; }
            float t;
            IgtDiscovery.TryReadFloat(mem, x + opt.TimerOffset, out t);
            Log("static block 0x" + disc.ChainPointer.ToString("X") + " -> active instance 0x" + x.ToString("X")
                + ", timer " + t.ToString("0.000") + " s, plausible " + IgtDiscovery.PlausibleInstance(mem, opt, x));
        }

        static void ResetCandidates(IgtDiscoveryResult disc, out float[] last, out DateTime[] changedAt, out int pick)
        {
            last = new float[disc.Instances.Count];
            changedAt = new DateTime[disc.Instances.Count];
            for (int i = 0; i < last.Length; i++) last[i] = float.NaN;
            pick = -1;
        }

        static long ReadLong(IProcessMemory mem, long addr, byte[] b8)
        {
            return mem.Read(addr, b8, 8) < 8 ? 0 : BitConverter.ToInt64(b8, 0);
        }

        // what was found, with floats around the timer offset to help correct the offset if 0xB0 is wrong
        void LogCandidates(IProcessMemory mem, IgtDiscoveryResult disc, IgtOptions opt)
        {
            Log("vtables: " + string.Join(", ", disc.VTables.ConvertAll(v => "0x" + v.ToString("X")).ToArray()));
            int shown = 0;
            foreach (long o in disc.Instances)
            {
                if (shown++ >= 8) break;
                var sb = new StringBuilder("instance 0x" + o.ToString("X") + ": ");
                for (int off = opt.TimerOffset - 0x10; off <= opt.TimerOffset + 0x10; off += 4)
                {
                    float f;
                    int iv = 0;
                    var b = new byte[4];
                    if (mem.Read(o + off, b, 4) == 4) iv = BitConverter.ToInt32(b, 0);
                    f = BitConverter.ToSingle(b, 0);
                    sb.Append("+0x" + off.ToString("X") + "=" + f.ToString("0.###") + "/" + iv + "  ");
                }
                Log(sb.ToString());
            }
            if (disc.ChainPointer != 0)
            {
                var b = new byte[8];
                long x = ReadLong(mem, disc.ChainPointer, b);
                Log("static block 0x" + disc.ChainPointer.ToString("X") + " -> active instance 0x" + x.ToString("X"));
            }
        }

        // ------------------------------------------------------------------ helpers

        void SetStatus(string s) { lock (gate) { status = s; } }

        static void Sleep(int ms, Func<bool> cancelled)
        {
            for (int waited = 0; waited < ms && !cancelled(); waited += 50)
                Thread.Sleep(Math.Min(50, ms - waited));
        }

        void Log(string line)
        {
            lock (logGate)
            {
                if (logWriter == null) return;
                try { logWriter.WriteLine(DateTime.Now.ToString("HH:mm:ss.fff") + "  " + line); }
                catch (Exception) { }
            }
        }

        Settings LoadSettings()
        {
            string path = Path.Combine(dataDir, "igt.json");
            var s = new Settings();
            try
            {
                if (File.Exists(path))
                {
                    var loaded = JsonUtility.FromJson<Settings>(File.ReadAllText(path));
                    if (loaded != null)
                    {
                        if (loaded.nameOffsets == null || loaded.nameOffsets.Length == 0) loaded.nameOffsets = s.nameOffsets;
                        return loaded;
                    }
                }
                else File.WriteAllText(path, JsonUtility.ToJson(s, true));
            }
            catch (Exception e) { Debug.LogWarning("[BPChecklist] igt.json: " + e.Message); }
            return s;
        }

        void SaveSettings()
        {
            try { File.WriteAllText(Path.Combine(dataDir, "igt.json"), JsonUtility.ToJson(settings, true)); }
            catch (Exception e) { Debug.LogWarning("[BPChecklist] Could not save igt.json: " + e.Message); }
        }
    }
}
