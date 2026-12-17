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
    /// A background thread attaches to the game, finds StatsLogger through Mono's own structures (see MonoClassReader),
    /// waits until a run creates the active instance (StatsLogger.Active), then polls _recordTimer.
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
            public int timerOffset = 176;                              // 0xB0, used only if the class lists no fields
            public int pollMs = 16;
            public int waitRescanSeconds = 4;                          // while no active StatsLogger is known (menus, loading)
            public float startLimitSeconds = 120f;                     // a newly seen timer below this can still start the run
        }

        // What earlier versions wrote to igt.json on first launch. Finding one of these there does not mean the user chose
        // it, so the built-in value applies. They stay as they are when a built-in value above changes.
        const string OldProcessName = "BLUE PRINCE", OldClassName = "StatsLogger";
        const int OldTimerOffset = 176;

        public event Action Started;   // main thread: the in-game timer began counting from 0

        public bool Enabled { get { return settings != null && settings.enabled; } }
        public bool Active { get { lock (gate) { return active; } } }
        public float TotalSeconds { get { lock (gate) { return (float)(baseTimer + current); } } }
        public string Status { get { lock (gate) { return status; } } }
        public IgtState State { get { lock (gate) { return state; } } }

        Settings settings;
        string dataDir;
        int generation;

        readonly object gate = new object();
        bool active;
        double current, baseTimer;
        string status = "IGT: starting...";
        IgtState state = IgtState.Starting;
        bool armed = true, sawZero, startedPending, rescanRequested;
        float prevTimer = float.NaN;   // previous sample (NaN while the timer can't be read)
        string lastAttachError;        // logged once per distinct reason, not every retry
        long lastSource;               // address of the object the timer was last read from
        DateTime nextTrace;            // periodic timer trace in the log while armed
        float lastGood = float.NaN;    // last value read, kept across gaps (loads, game restarts) so a rollover still counts
        int lastStatusCentis = -1;     // avoids re-formatting the status string every 16 ms when unchanged

        const string TimerField = "_recordTimer";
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
            if (settings.enabled) StartThread(); else SetStatus(IgtState.Off, "IGT: off");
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
            if (value) { SetStatus(IgtState.Starting, "IGT: starting..."); StartThread(); }
            else
            {
                // the generation moves under the lock that guards the status, so the worker, still inside a scan, can no
                // longer write to it once this has run (see SetStatusFor / ProcessFor)
                lock (gate) { generation++; active = false; state = IgtState.Off; status = "IGT: off"; }
            }
        }

        /// <summary>Wait for the timer to be at 0 and then start counting (a new run is about to begin).</summary>
        public void Arm() { lock (gate) { armed = true; sawZero = false; prevTimer = float.NaN; } }

        /// <summary>Don't fire Started (a run is already in progress).</summary>
        public void Disarm() { lock (gate) { armed = false; } }

        /// <summary>New run: forget the accumulated days and wait for the next start.</summary>
        public void ResetRun()
        {
            // lastSource is kept: the timer still running from the abandoned run must not count as a new one
            lock (gate) { baseTimer = 0; current = 0; armed = true; sawZero = false; startedPending = false; prevTimer = float.NaN; lastGood = float.NaN; }
        }

        /// <summary>Search the game's memory again.</summary>
        public void Rescan() { lock (gate) { rescanRequested = true; } }

        // ------------------------------------------------------------------ background thread

        void StartThread()
        {
            int gen;
            lock (gate) { gen = ++generation; }
            var t = new Thread(() => Loop(gen)) { IsBackground = true, Name = "IgtReader" };
            t.Start();
        }

        void Loop(int gen)
        {
            Log("options: start limit " + settings.startLimitSeconds + " s, fallback timer offset 0x" + settings.timerOffset.ToString("X")
                + ", class search every " + settings.waitRescanSeconds + " s until found");
            Func<bool> cancelled = () => gen != generation || !settings.enabled;

            IProcessMemory mem = null;
            List<long> names = null;                       // "StatsLogger\0" in the metadata string heap
            List<MonoClassCandidate> classes = null;       // pointers to the name that look like a MonoClass
            MonoClassCandidate cls = null;                 // the one whose vtable showed up (the game uses it)
            int activeOffset = 0, timerOffset = settings.timerOffset;
            bool offsetsKnown = false;
            long staticUsed = 0;
            DateTime nextScan = DateTime.MinValue, nextResolve = DateTime.MinValue;
            string lastClassKey = null, lastResolveState = null, lastMissingFields = null;
            var plan = new IgtScanPlan();                  // when a repeat full pass over the memory can wait
            int safetyRound = 0;                           // safety-net passes done while a class record is known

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
                            names = null; classes = null; cls = null; offsetsKnown = false; staticUsed = 0;
                            lastClassKey = lastResolveState = lastMissingFields = null;
                            plan.Reset(); safetyRound = 0;
                            ForgetProcess();

                            string err;
                            bool notRunning;
                            mem = ProcessMemoryFactory.Open(settings.processName, out err, out notRunning);
                            if (mem == null)
                            {
                                if (err != lastAttachError) { Log("attach: " + err); lastAttachError = err; }
                                if (notRunning) SetStatusFor(gen, IgtState.WaitingForGame, "IGT: waiting for the game (" + err + ")");
                                else SetStatusFor(gen, IgtState.Error, "IGT: error - " + err);
                                Sleep(2000, cancelled);
                                continue;
                            }
                            Log("attached to pid " + mem.Pid);
                            lastAttachError = null;
                            nextScan = DateTime.MinValue;
                        }

                        bool manual;
                        lock (gate) { manual = rescanRequested; rescanRequested = false; }
                        if (manual)
                        {
                            Log("--- search again (requested) ---");
                            names = null; classes = null; cls = null; offsetsKnown = false; staticUsed = 0;
                            lastClassKey = lastResolveState = lastMissingFields = null;
                            plan.Reset(); safetyRound = 0;
                            nextScan = DateTime.MinValue;
                        }

                        // ---- 1) the class name in the metadata string heap (there for the whole process)
                        if (names == null)
                        {
                            if (DateTime.UtcNow < nextScan) { Sleep(200, cancelled); continue; }
                            // same memory layout as at the last empty pass: wait for the cap instead of reading it all again
                            var layout = IgtScanPlan.Signature(mem);
                            DateTime deferUntil;
                            if (plan.CanDefer(layout, DateTime.UtcNow, out deferUntil)) { nextScan = deferUntil; continue; }

                            SetStatusFor(gen, IgtState.Searching, "IGT: searching the game's memory...");
                            var sw = System.Diagnostics.Stopwatch.StartNew();
                            names = IgtDiscovery.FindBytes(mem, Encoding.ASCII.GetBytes(settings.className + "\0"), cancelled);
                            Log("scan 1: " + names.Count + " occurrence(s) of \"" + settings.className + "\"  (" + sw.ElapsedMilliseconds + " ms)");
                            if (names.Count == 0)
                            {
                                names = null;
                                plan.RecordEmpty(layout, DateTime.UtcNow);
                                SetStatusFor(gen, IgtState.Searching,
                                          "IGT: " + settings.className + " not found yet (is the game past the title screen?)");
                                nextScan = DateTime.UtcNow.AddSeconds(10);
                                continue;
                            }
                            plan.Reset();
                        }

                        // ---- 2) MonoClass candidates: a pointer to the name inside the MonoClass layout
                        bool scan2 = classes == null || (cls == null && DateTime.UtcNow >= nextScan);
                        RegionSignature layout2 = default(RegionSignature);
                        if (scan2 && classes != null && !classes.Exists(c => c.Rejected == null))
                        {
                            DateTime deferUntil2;
                            layout2 = IgtScanPlan.Signature(mem);
                            if (plan.CanDefer(layout2, DateTime.UtcNow, out deferUntil2)) { nextScan = deferUntil2; scan2 = false; }
                        }
                        if (scan2)
                        {
                            if (classes == null) layout2 = IgtScanPlan.Signature(mem);
                            var sw = System.Diagnostics.Stopwatch.StartNew();
                            var found = MonoClassReader.FindClasses(mem, names, cancelled);
                            if (cancelled()) break;

                            // keep what we had (resolved state) for classes already known
                            var oldByPtr = new Dictionary<long, MonoClassCandidate>();
                            if (classes != null)
                                foreach (var o in classes) oldByPtr[o.NamePtrAt] = o;
                            var merged = new List<MonoClassCandidate>(found.Count);
                            foreach (var c in found)
                            {
                                MonoClassCandidate old;
                                merged.Add(oldByPtr.TryGetValue(c.NamePtrAt, out old) && old.Klass == c.Klass ? old : c);
                            }
                            classes = merged;

                            var key = new StringBuilder();
                            foreach (var c in classes) key.Append(c.NamePtrAt).Append(c.Rejected == null ? "+" : "-");
                            if (key.ToString() != lastClassKey)
                            {
                                lastClassKey = key.ToString();
                                Log("scan 2: " + classes.Count + " pointer(s) to the name  (" + sw.ElapsedMilliseconds + " ms)");
                                foreach (var c in classes)
                                    Log("  at 0x" + c.NamePtrAt.ToString("X") + ": " + (c.Rejected == null
                                        ? (c.Il2Cpp
                                            ? "Il2CppClass 0x" + c.Klass.ToString("X") + ", namespace \"" + c.Namespace + "\""
                                            : "MonoClass 0x" + c.Klass.ToString("X") + " (name at +0x" + (c.NamePtrAt - c.Klass).ToString("X")
                                              + "), token 0x" + c.Token.ToString("X8") + ", namespace \"" + c.Namespace + "\", vtable_size " + c.VTableSize)
                                        : "not a class: " + c.Rejected));
                            }
                            // with a MonoClass in hand, waiting is a cheap re-read (step 3); the full search only repeats
                            // occasionally in case another class with this name turns up, and backs off (15, 30, 60 s).
                            // With none, a pass is put off while the memory layout is unchanged, but never past 15 s
                            bool anyClass = classes.Exists(c => c.Rejected == null);
                            if (anyClass)
                            {
                                plan.Reset();
                                nextScan = DateTime.UtcNow.AddSeconds(IgtScanPlan.SafetyNetSeconds(safetyRound++));
                            }
                            else
                            {
                                safetyRound = 0;
                                plan.RecordEmpty(layout2, DateTime.UtcNow);
                                nextScan = DateTime.UtcNow.AddSeconds(Mathf.Max(1, settings.waitRescanSeconds));
                            }
                        }

                        // ---- 3) fields, vtable and static data appear when the game first uses the class (a run starts)
                        if (cls == null)
                        {
                            MonoClassCandidate fallback = null;
                            foreach (var c in classes)
                            {
                                if (c.Rejected != null) continue;
                                MonoClassReader.Resolve(mem, c);
                                if (!c.Ready) continue;
                                var t = c.Field(TimerField);
                                if (t != null && t.IsFloat) { cls = c; break; }             // the real StatsLogger
                                if (fallback == null && c.Fields.Count == 0) fallback = c;  // fields not set up: maybe
                            }
                            if (cls == null) cls = fallback;

                            var st = new StringBuilder();
                            foreach (var c in classes)
                            {
                                if (c.Rejected != null) continue;
                                st.Append(c.Il2Cpp ? "Il2CppClass 0x" : "MonoClass 0x").Append(c.Klass.ToString("X"))
                                  .Append(": fields ").Append(c.Fields.Count);
                                if (!c.Il2Cpp) st.Append(", vtable ").Append(c.VTable == 0 ? "not yet" : "0x" + c.VTable.ToString("X"));
                                st.Append(", static data candidates ").Append(c.StaticCandidates.Count).Append("; ");
                            }
                            string state = st.Length == 0 ? "no MonoClass among the pointers to the name yet" : st.ToString();
                            if (state != lastResolveState) { Log(state); lastResolveState = state; }

                            if (cls == null)
                            {
                                ProcessFor(gen, false, false, 0f, 0);
                                MonoField wrongType = IgtHealth.WrongTypeTimer(classes, TimerField);
                                if (wrongType != null)
                                {
                                    string what = TimerField + " is not a float (type code 0x" + wrongType.TypeCode.ToString("X2") + ")";
                                    if (what != lastMissingFields) Log(lastMissingFields = what);
                                    SetStatusFor(gen, IgtState.Error, "IGT: error - " + settings.className + "." + what
                                                              + " (game update?), see igt_log.txt");
                                }
                                else if (IgtHealth.TimerFieldMissing(classes, TimerField))
                                {
                                    var missing = new StringBuilder();
                                    foreach (var c in classes)
                                        if (c.Rejected == null)
                                            missing.Append("class 0x").Append(c.Klass.ToString("X")).Append(" has no ")
                                                   .Append(TimerField).Append(", fields: ").Append(FieldList(c));
                                    if (missing.ToString() != lastMissingFields) Log(lastMissingFields = missing.ToString());
                                    SetStatusFor(gen, IgtState.Error, "IGT: error - " + settings.className + " has no " + TimerField
                                                              + " field (game update?), see igt_log.txt");
                                }
                                else SetStatusFor(gen, classes.Exists(c => c.Rejected == null) ? IgtState.Standby : IgtState.WaitingForClass,
                                               "IGT: found the game, waiting for " + settings.className + " (start a run)");
                                Sleep(500, cancelled);
                                continue;
                            }
                        }

                        // ---- offsets from the class's own field list (fall back to the autosplitter's values)
                        if (!offsetsKnown)
                        {
                            if (cls.Fields.Count == 0) MonoClassReader.Resolve(mem, cls);
                            // taken on trust while it had no fields; now that it has, it must have the timer, as a float
                            MonoField found = cls.Field(TimerField);
                            if (cls.Fields.Count > 0 && (found == null || !found.IsFloat)) { cls = null; continue; }
                            Log("using " + (cls.Il2Cpp ? "IL2CPP Il2CppClass 0x" + cls.Klass.ToString("X")
                                                       : "Mono MonoClass 0x" + cls.Klass.ToString("X") + ", vtable 0x" + cls.VTable.ToString("X"))
                                + ", fields: " + FieldList(cls));

                            MonoField activeF = cls.StaticStorage("Active");
                            if (activeF == null)
                                foreach (var f in cls.Fields) if (f.IsStatic && !f.IsLiteral) { activeF = f; break; }
                            MonoField timerF = cls.Field(TimerField);

                            activeOffset = activeF != null ? activeF.Offset : 0;
                            timerOffset = timerF != null ? timerF.Offset : settings.timerOffset;
                            Log("static " + (activeF != null ? activeF.Name : "(first, assumed)") + " at +0x" + activeOffset.ToString("X")
                                + ", timer " + (timerF != null ? "_recordTimer" : "(fallback)") + " at +0x" + timerOffset.ToString("X"));
                            offsetsKnown = true;
                        }

                        // ---- 4) read the timer of the active StatsLogger
                        long used;
                        long activeObj = MonoClassReader.ActiveInstance(mem, cls, activeOffset, out used);
                        if (used != 0 && used != staticUsed)
                        {
                            staticUsed = used;
                            Log("static data at 0x" + used.ToString("X") + " holds the active instance");
                        }

                        bool have = false;
                        float cur = 0f;
                        if (activeObj != 0 && IgtDiscovery.TryReadFloat(mem, activeObj + timerOffset, out cur))
                            have = IgtDiscovery.SaneTimer(cur);

                        ProcessFor(gen, have, activeObj != 0, cur, activeObj);
                        if (have)
                        {
                            int centis = (int)(cur * 100f);
                            if (State != IgtState.Reading || centis != lastStatusCentis)
                            {
                                lastStatusCentis = centis;
                                SetStatusFor(gen, IgtState.Reading, "IGT: reading  " + cur.ToString("0.00") + " s");
                            }
                        }
                        else if (State != IgtState.Standby)
                        {
                            lastStatusCentis = -1;
                            SetStatusFor(gen, IgtState.Standby, "IGT: found " + settings.className + ", waiting for a run to start");
                        }

                        if (activeObj == 0)
                        {
                            if (cls.Il2Cpp && DateTime.UtcNow >= nextResolve)
                            {
                                MonoClassReader.Resolve(mem, cls);
                                nextResolve = DateTime.UtcNow.AddSeconds(1);
                            }
                            Sleep(250, cancelled);
                        }
                        else Sleep(Mathf.Max(5, settings.pollMs), cancelled);
                    }
                    catch (Exception e)
                    {
                        Log("error: " + e.GetType().Name + ": " + e.Message);
                        SetStatusFor(gen, IgtState.Error, "IGT: error - " + e.Message);
                        Sleep(1500, cancelled);
                    }
                }
            }
            finally
            {
                if (mem != null) mem.Dispose();
            }
        }

        // The game process is gone (or not attached yet). lastGood is kept: that day is not banked yet, and only a lower
        // timer from the relaunched game banks it. ResetRun clears it for a new run.
        void ForgetProcess()
        {
            lock (gate) { prevTimer = float.NaN; active = false; }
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
                    if (TraceDue()) Trace("no timer (" + (objectPresent ? "object present, value not a timer" : "no active object") + ")");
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
                    else if (TraceDue()) Trace("armed: timer " + cur.ToString("0.000") + (counting ? " counting" : " not moving")
                                               + (sawZero ? "" : ", waiting for a fresh timer"));
                }

                prevTimer = cur;
                lastGood = cur;
                current = cur;
                active = true;
            }
        }

        // at most one trace line every 5 s, so the log shows what the reader saw without flooding
        bool TraceDue() { return DateTime.UtcNow >= nextTrace; }

        void Trace(string what)
        {
            if (DateTime.UtcNow < nextTrace) return;
            nextTrace = DateTime.UtcNow.AddSeconds(5);
            Log(what);
        }

        // ------------------------------------------------------------------ helpers

        void SetStatus(IgtState newState, string text) { lock (gate) { state = newState; status = text; } }

        // From the worker thread: ignored once the reader was switched off or restarted (the worker may only notice after
        // a long scan), so it can not overwrite "IGT: off" or set the timer live again
        void SetStatusFor(int gen, IgtState newState, string text)
        {
            lock (gate) { if (gen == generation && settings.enabled) { state = newState; status = text; } }
        }

        void ProcessFor(int gen, bool have, bool objectPresent, float cur, long source)
        {
            lock (gate) { if (gen == generation && settings.enabled) Process(have, objectPresent, cur, source); }
        }

        static string FieldList(MonoClassCandidate c)
        {
            var list = new StringBuilder();
            foreach (var f in c.Fields)
                list.Append(f.IsStatic ? "static " : "").Append(f.IsLiteral ? "const " : "")
                    .Append(f.Name).Append(" +0x").Append(f.Offset.ToString("X")).Append("; ");
            return list.Length > 0 ? list.ToString() : "(none set up yet)";
        }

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
                    if (loaded != null) return WithBuiltIns(loaded, s);
                }
                else SafeFile.WriteAllText(path, FileText(s));
            }
            catch (Exception e) { Debug.LogWarning("[BPChecklist] igt.json: " + e.Message); }
            return s;
        }

        void SaveSettings()
        {
            try { SafeFile.WriteAllText(Path.Combine(dataDir, "igt.json"), FileText(settings)); }
            catch (Exception e) { Debug.LogWarning("[BPChecklist] Could not save igt.json: " + e.Message); }
        }

        static Settings WithBuiltIns(Settings loaded, Settings builtIn)
        {
            if (string.IsNullOrEmpty(loaded.processName) || loaded.processName == OldProcessName) loaded.processName = builtIn.processName;
            if (string.IsNullOrEmpty(loaded.className) || loaded.className == OldClassName) loaded.className = builtIn.className;
            if (loaded.timerOffset == 0 || loaded.timerOffset == OldTimerOffset) loaded.timerOffset = builtIn.timerOffset;
            return loaded;
        }

        // built-in values are written as "" or 0, so that a rebuild with new ones takes effect
        static string FileText(Settings s)
        {
            var builtIn = new Settings();
            var file = JsonUtility.FromJson<Settings>(JsonUtility.ToJson(s));
            if (file.processName == builtIn.processName) file.processName = "";
            if (file.className == builtIn.className) file.className = "";
            if (file.timerOffset == builtIn.timerOffset) file.timerOffset = 0;
            return JsonUtility.ToJson(file, true);
        }
    }
}
