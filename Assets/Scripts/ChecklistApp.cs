using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace BPChecklist
{
    /// <summary>
    /// Drop this on an empty GameObject in an empty scene and press Play.
    /// Builds the whole UI at runtime (no prefabs needed). Requires the Unity UI (uGUI) package.
    ///
    /// Split over three files:
    ///   ChecklistApp.cs           state, lifecycle, run start/stop, refresh
    ///   ChecklistApp.Layout.cs    building the UI
    ///   ChecklistApp.Settings.cs  the settings panel
    /// </summary>
    public partial class ChecklistApp : MonoBehaviour
    {
        const string DefinitionFile = "checklist.json";
        const string ProgressFile = "progress.json";
        const string CompactPref = "bp_compact";
        const string WindowInitPref = "bp_window_init_v2";   // v2: the smaller redesigned window
        const float FontScale = 1f;    // text sizes are in canvas units at the 360-wide reference

        static readonly Color BgColor      = new Color(0.06f, 0.07f, 0.10f);
        static readonly Color PanelColor   = new Color(0.10f, 0.12f, 0.17f);
        static readonly Color RowColor     = new Color(0.14f, 0.16f, 0.22f);
        static readonly Color RowHover     = new Color(0.19f, 0.22f, 0.30f);
        static readonly Color CurrentColor = new Color(0.16f, 0.26f, 0.42f);
        static readonly Color BoxColor     = new Color(0.05f, 0.06f, 0.09f);
        static readonly Color AccentColor  = new Color(0.45f, 0.70f, 1.00f);
        static readonly Color DoneColor    = new Color(0.35f, 0.85f, 0.55f);
        static readonly Color TextColor    = new Color(0.93f, 0.95f, 0.98f);
        static readonly Color MutedColor   = new Color(0.54f, 0.58f, 0.65f);
        static readonly Color HeaderColor  = new Color(0.07f, 0.09f, 0.13f);
        static readonly Color TrackColor   = new Color(0.12f, 0.15f, 0.21f);
        static readonly Color WarnColor    = new Color(1.00f, 0.75f, 0.41f);
        static readonly Color BadColor     = new Color(1.00f, 0.48f, 0.48f);
        static readonly Color ButtonColor  = new Color(0.17f, 0.20f, 0.27f);   // secondary buttons
        static readonly Color GoColor      = new Color(0.20f, 0.56f, 0.38f);   // Start / Resume
        static readonly Color PauseColor   = new Color(0.95f, 0.72f, 0.36f);   // Pause
        static readonly Color DangerColor  = new Color(0.78f, 0.27f, 0.30f);   // armed Reset
        static readonly Color AccentFillColor = new Color(0.24f, 0.43f, 0.75f); // selected / primary in Settings
        static readonly Color DoneRowColor = new Color(0.09f, 0.11f, 0.15f);   // finished rows recede
        static readonly Color InkOnLight   = new Color(0.10f, 0.08f, 0.04f);   // text on the amber Pause button

        class RowView
        {
            public Toggle toggle;
            public Text label;
            public Text split;
            public RectTransform rect;
            public Image edge;
            public string baseText;
            public string name;      // plain step name for the "last split" line
            public bool grouped;     // lives inside a group line, so the group controls its visibility
            public int counterMax;   // > 0: counter item ("Outer 3/8")
        }

        class SectionView
        {
            public GameObject headerGo;
            public Text headerTitle, headerRight;
            public Image chevron;
            public Text summary;
            public string title;
            public bool collapsed;
            public bool collapseOnStart;
            public List<string> ids = new List<string>();
            public List<GameObject> blocks = new List<GameObject>(); // rows / group lines belonging to this section
        }

        class GroupView
        {
            public RectTransform rect;
            public List<string> ids = new List<string>();
        }

        ChecklistDefinition def;
        bool badChecklist;         // checklist.json gave no items: progress.json is left alone and nothing is saved
        ProgressData progress;
        string progressPath;
        GuardedFile<ProgressData> progressFile;
        bool saveLocked;           // progress.json can't be read: it is left alone and nothing is saved
        bool saveLost;             // neither progress.json nor its backup could be loaded: started empty

        readonly List<string> order = new List<string>();
        readonly HashSet<string> hiddenIds = new HashSet<string>(); // rows hidden by RowVisibility; set by RefreshAll
        readonly Dictionary<string, ItemState> states = new Dictionary<string, ItemState>();
        readonly Dictionary<string, RowView> rows = new Dictionary<string, RowView>();
        readonly List<SectionView> sections = new List<SectionView>();
        readonly List<GroupView> groups = new List<GroupView>();

        // layout
        bool compact;
        GameObject canvasGo;
        int HeaderH { get { return 123; } }   // same compact header in both views
        int FooterH { get { return 50; } }

        Font font;
        RectTransform content, viewport, barFill;
        ScrollRect scroll;
        Text timerText, igtText, progressText, statusText, lastSplitName, lastSplitTime;
        Image statusDot;
        ButtonUi startBtn, resetBtn, viewBtn;
        string currentId;          // first unfinished step; its split column counts the segment live
        float segmentStart;        // run time of the latest split
        readonly FrameRatePolicy frameRate = new FrameRatePolicy();
        float nextMinimisedPoll;
        const float MinimisedPollSeconds = 0.5f;
        readonly LiveSegmentText liveSegment = new LiveSegmentText();
        System.Diagnostics.Stopwatch rtaClock;   // running segment of the real-time clock (null while stopped/paused)
        PbFile pbFile;             // pb.json
        PersonalBest pb { get { return pbFile.Best; } }   // best finished run (null = none yet, or unknown)
        Text pbText, wrText;
        long pbTextSecond;         // SecondsPast the PB when the PB and WR lines were last written
        SpeedrunComClient src;     // world record and your PB from speedrun.com

        // run state
        bool running;
        System.Diagnostics.Stopwatch sincePause; // time since the Pause button was last used to stop the clock
        bool resetArmed;
        float resetArmedUntil;
        bool pauseArmed;           // an early Pause was tapped once; a second tap within 3 s pauses (#180)
        float pauseArmedUntil;
        bool stopArmed;
        float stopArmedUntil;
        float nextSave;
        Text breaksText, pauseHintText;
        const string PauseHint = "Save and Quit to the main title first, then pause.";
        const string StopConfirmHint = "Tap Stop timer again to finish the run.";
        const string EarlyPauseWarning = "Under 2 h: pausing now makes the run unofficial.\n" + PauseHint;

        // save-file autotracking
        BPSaveMonitor monitor;
        readonly Dictionary<string, string> triggers = new Dictionary<string, string>();
        List<string> autoSuppressed { get { return progress.unticked; } } // items the user manually unchecked
        System.DateTime ignoreSavesBeforeUtc = System.DateTime.MinValue;

        BPSnapshot lastRead; // the save read last: what it shows of a row is kept when the row is unticked by hand (#169)
        string lastTicked;   // step ticked last by hand or by the app (click, Next, trophy): stream view keeps its row until the next save read (#169)

        // timer start/stop
        RegionWatcher stopWatcher;    // Explorer's Trophy title card settles -> stop, back-dated to the trophy vanishing
        IgtReader igt;                // the game's own timer, read from its memory
        bool igtDriven;               // IGT started this run, so progress.elapsed follows the game's timer

        // ------------------------------------------------------------------ lifecycle

        InstanceLock instanceLock;    // held for the life of the process: one tracker per data folder (#149)

        void Awake()
        {
            // a second copy would load the same progress.json and overwrite the first one's ticks: give way instead
            if (InstanceLock.TryAcquire(Application.persistentDataPath, out instanceLock) == LockResult.AlreadyRunning)
            {
                gameObject.AddComponent<AlreadyRunningNotice>();
                enabled = false;    // no Start, no Update; nothing of the app is built or written
                return;
            }

            Application.runInBackground = true; // keep timing while the game has focus
            InitWindow();
            src = gameObject.AddComponent<SpeedrunComClient>();
            src.Updated += UpdateTimerText;
            LoadPb(); // after src: the best run kept depends on the sub-category chosen in its settings
            LoadData();
            compact = PlayerPrefs.GetInt(CompactPref, 1) == 1; // small stream layout by default
            BuildUI();
            RefreshAll();
            UpdateTimerText();
            UpdateStartLabel();

            monitor = gameObject.AddComponent<BPSaveMonitor>();
            monitor.SnapshotUpdated += OnSnapshot;

            // Timing stops the frame the Explorer's Trophy disappears from the table after being clicked. That moment
            // can't be watched (the trophy sits in whichever room was drafted last), so the watcher waits for the award
            // title card, which always comes up the same way, and the stop is back-dated by the fixed gap between them:
            // trophy gone -> "THE EXPLORER'S TROPHY" title settled, measured frame by frame on three run videos (30 fps):
            // 71 frames (Morning Room), 74 (Throne Room), 73 (Vestibule); 2.42 s is the average, all within 0.05 s.
            stopWatcher = gameObject.AddComponent<RegionWatcher>();
            stopWatcher.Initialize("stop", WatchMode.Appear, -150, -150, 300, 300, true, 0.033f, 3);
            // watch only the letters of the title (the room behind changes every run);
            // until calibrated, compare with a reference that ships with the app
            stopWatcher.UseRelativeRegionIfUnchanged(-150, -150, 300, 300, 0.477f, 0.329f, 0.288f, 0.232f, 0.85f, 225);
            // 3 samples in a row: the title bounces in and passes through its resting place for a single frame first
            stopWatcher.UpgradeDefaults(3, 0.85f, 3, 50, 2.42f);
            stopWatcher.UseBuiltInReferenceIfNone("stop_ref_default");
            stopWatcher.Triggered += OnTrophyTitleShown;
            stopWatcher.Disarm(); // armed once a run starts

            // True in-game time: when the game's timer starts counting, our timer starts and then follows it.
            igt = gameObject.AddComponent<IgtReader>();
            igt.Started += OnIgtStarted;
            if (progress.elapsed > 0.01f) igt.Disarm(); // resuming a run that already has time on the clock
        }

        void Start()
        {
            if (EventSystem.current == null)
            {
                var es = new GameObject("EventSystem", typeof(EventSystem));
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
                es.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
#else
                es.AddComponent<StandaloneInputModule>();
#endif
            }
        }

        void Update()
        {
            if (QuitPressed()) { QuitApp(); return; }
#if !UNITY_EDITOR
            if (Time.unscaledTime >= nextMinimisedPoll)
            {
                nextMinimisedPoll = Time.unscaledTime + MinimisedPollSeconds;
                UpdateFrameRate(MinimisedWindow.IsMinimised(Time.unscaledTime));
            }
#endif
            if (settingsGo != null && EscapePressed()) CloseSettings();

            if (running)
            {
                if (igtDriven && igt != null)
                {
                    // the game's own clock; while it can't be read (loading, between days) the time holds, like IGT does
                    if (igt.Enabled && igt.Active) progress.elapsed = igt.TotalSeconds;
                }
                else progress.elapsed += Time.unscaledDeltaTime;
                RememberElapsed();
                TickTimerText();
                UpdateLiveSegment();
                if (Time.unscaledTime > nextSave)
                {
                    Save();
                    nextSave = Time.unscaledTime + 10f;
                }
            }

            RefreshSettingsLive();

            if (resetArmed && Time.unscaledTime > resetArmedUntil)
            {
                resetArmed = false;
                SetResetArmed(false);
            }
            if (pauseArmed && Time.unscaledTime > pauseArmedUntil) SetPauseArmed(false);
            if (stopArmed && Time.unscaledTime > stopArmedUntil) SetStopArmed(false);

            UpdatePauseHint();
            UpdateStatusLine();
        }

        // a minimised window needs no 60 fps; being unfocused is not minimised (it can still be seen next to the game).
        // The stop watcher samples once per frame, so while it is watching the frames are kept (#148)
        void UpdateFrameRate(bool minimised)
        {
            int rate;
            bool needsFrames = stopWatcher != null && stopWatcher.Watching;
            if (frameRate.Update(minimised, needsFrames, out rate)) Application.targetFrameRate = rate;
        }

        void OnApplicationPause(bool paused) { if (paused) Save(); }
        void OnApplicationFocus(bool focus) { if (!focus) Save(); }
        void OnApplicationQuit()
        {
            Save();
            if (instanceLock != null) { instanceLock.Dispose(); instanceLock = null; }
        }

        // ---- window + exit

        void InitWindow()
        {
#if !UNITY_EDITOR
            // cap frame rate so broken vsync (e.g. Wine) doesn't spin the UI loop uncapped
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 60;
            // small windowed area by default (the user can still resize it)
            if (Screen.fullScreenMode != FullScreenMode.Windowed) Screen.fullScreenMode = FullScreenMode.Windowed;
            if (!PlayerPrefs.HasKey(WindowInitPref))
            {
                PlayerPrefs.SetInt(WindowInitPref, 1);
                Screen.SetResolution(340, 580, FullScreenMode.Windowed);
            }
#endif
        }

        static bool QuitPressed()
        {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
            var kb = UnityEngine.InputSystem.Keyboard.current;
            return kb != null && kb.qKey.wasPressedThisFrame && (kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed);
#else
            return Input.GetKeyDown(KeyCode.Q) && (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl));
#endif
        }

        static bool EscapePressed()
        {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
            var kb = UnityEngine.InputSystem.Keyboard.current;
            return kb != null && kb.escapeKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.Escape);
#endif
        }

        void QuitApp()
        {
            Save();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // ------------------------------------------------------------------ data

        void LoadData()
        {
            string dir = Application.persistentDataPath;
            string defPath = Path.Combine(dir, DefinitionFile);
            progressPath = Path.Combine(dir, ProgressFile);
            Debug.Log("[BPChecklist] Data folder: " + dir);

            def = null;
            string json = null;
            try
            {
                // the editable copy; a missing or empty one (a torn write) is made again from the built-in checklist
                json = DefinitionStore.ReadOrCreate(defPath, () =>
                {
                    var asset = Resources.Load<TextAsset>("default_checklist");
                    return asset != null ? asset.text : null;
                });
                if (!string.IsNullOrEmpty(json)) def = JsonUtility.FromJson<ChecklistDefinition>(json);
            }
            catch (System.Exception e)
            {
                Debug.LogError("[BPChecklist] Could not read checklist: " + e.Message);
            }

            badChecklist = !ChecklistDefinition.IsUsable(def);
            if (badChecklist) Debug.LogError("[BPChecklist] No items in " + defPath + ": progress will not be saved");
            if (def == null || def.sections == null)
            {
                def = new ChecklistDefinition { title = "Checklist not found / invalid JSON" };
            }
            def.MakeIdsUnique();
            FillRoomTriggers();
            def = RunCategory.VisibleSections(def, src.Settings.runCategory); // Jr Explorer leaves some sections and rows out; checklist.json is not touched

            // load saved progress (a damaged file falls back to progress.json.bak)
            progressFile = new GuardedFile<ProgressData>(progressPath,
                text => JsonUtility.FromJson<ProgressData>(text),
                data => JsonUtility.ToJson(data, true),
                message => Debug.LogWarning("[BPChecklist] " + ProgressFile + ": " + message));
            progressFile.Load();
            saveLocked = progressFile.State == FileState.Unreadable;
            saveLost = progressFile.Lost;
            progress = progressFile.Value ?? new ProgressData();
            if (progress.collapsed == null) progress.collapsed = new List<string>();
            if (progress.unticked == null) progress.unticked = new List<string>();
            if (progress.untickedFacts == null) progress.untickedFacts = new List<UntickedFacts>(); // an older progress.json has none

            var saved = new Dictionary<string, ItemState>();
            if (progress.items != null)
                foreach (var s in progress.items)
                    if (s != null && !string.IsNullOrEmpty(s.id)) saved[s.id] = s;

            // build state table in checklist order
            for (int si = 0; si < def.sections.Count; si++)
            {
                var sec = def.sections[si];
                if (sec == null || sec.items == null) continue;
                for (int ii = 0; ii < sec.items.Count; ii++)
                {
                    var item = sec.items[ii];
                    if (item == null) continue;
                    ItemState st;
                    if (!saved.TryGetValue(item.id, out st)) st = new ItemState { id = item.id };
                    states[item.id] = st;
                    order.Add(item.id);
                    if (!string.IsNullOrWhiteSpace(item.trigger)) triggers[item.id] = item.trigger;
                }
            }

            progress.ListItems(order, states);
        }

        // in memory only: the player's checklist.json is not rewritten
        void FillRoomTriggers()
        {
            var asset = Resources.Load<TextAsset>("default_checklist");
            if (asset != null) def.FillRoomTriggers(JsonUtility.FromJson<ChecklistDefinition>(asset.text));
        }

        void Save()
        {
            if (progress == null || badChecklist) return;
            progress.PruneFacts();
            if (rtaClock != null) { progress.rta += rtaClock.Elapsed.TotalSeconds; rtaClock.Restart(); }
            progressFile.Write(progress);
        }

        // ------------------------------------------------------------------ run start / stop

        // Timing starts when the step counter appears on Day 1. Only a fresh run (clock at zero) can start.
        void StartRun(float alreadyElapsed)
        {
            if (running || progress.elapsed > 0.01f) return;
            progress.elapsed = Mathf.Max(0f, alreadyElapsed);
            progress.rta = progress.elapsed;          // real time since the game's timer started = the detection lag
            rtaClock = System.Diagnostics.Stopwatch.StartNew();
            running = true;
            RunStop.NewRun(progress);
            nextSave = Time.unscaledTime + 10f;
            elapsedHistory.Clear();

            ArmStopWatcher();
            CollapseStartSections();

            UpdateTimerText();
            UpdateStartLabel();
            Save();
        }

        // recent (real time, run clock) pairs, so a back-dated stop can find what the game's clock read back then
        // (it may have paused in the meantime, e.g. during the award screen)
        readonly Queue<KeyValuePair<double, float>> elapsedHistory = new Queue<KeyValuePair<double, float>>();

        void RememberElapsed()
        {
            double now = RtaSeconds;
            elapsedHistory.Enqueue(new KeyValuePair<double, float>(now, progress.elapsed));
            while (elapsedHistory.Count > 0 && elapsedHistory.Peek().Key < now - 15.0) elapsedHistory.Dequeue();
        }

        // the run clock as it read at real time `rta` (latest sample at or before it), or -1 if that's not in the history
        float ElapsedAt(double rta)
        {
            float found = -1f;
            foreach (var kv in elapsedHistory) { if (kv.Key <= rta) found = kv.Value; else break; }
            return found;
        }

        // Timing stops the frame the Explorer Trophy disappears after being clicked.
        void StopRun(float backdateSeconds)
        {
            if (!RunStop.Accepts(running, progress.finished, progress.elapsed)) return;
            bool paused = !running;
            running = false;
            pauseArmed = false;
            SetStopArmed(false);
            if (igtDriven && igt != null && igt.Enabled && igt.Active) progress.elapsed = igt.TotalSeconds;
            RtaPause();
            // paused: the clock has been standing still, so only take off what it ran after the trophy
            double clockBack = !paused ? backdateSeconds
                : RunStop.ClockBackdate(backdateSeconds, sincePause != null ? sincePause.Elapsed.TotalSeconds : double.MaxValue);
            double stopAt = System.Math.Max(0.0, progress.rta - clockBack);
            float then = !paused && backdateSeconds > 0f ? ElapsedAt(stopAt) : -1f;
            // the game's own timer does not stop for our pause
            float elapsedBack = paused && !(igtDriven && igt != null && igt.Enabled && igt.Active) ? (float)clockBack : backdateSeconds;
            progress.elapsed = then >= 0f ? then : Mathf.Max(0f, progress.elapsed - elapsedBack);
            progress.rta = stopAt;
            elapsedHistory.Clear();
            stopWatcher.Disarm();
            if (RunStop.Finish(progress, paused)) RecordFinish(); // an unofficial run leaves the PB alone

            CheckItem(StopItemId);
            UpdateTimerText();
            UpdateStartLabel();
            Save();
        }

        void OnIgtStarted()
        {
            if (running || progress.elapsed > 0.01f) return; // only a fresh run can start
            igtDriven = true;
            StartRun(igt.TotalSeconds);
        }

        // Jr Explorer is finished by hand: the watcher stays disarmed there, and its Enabled setting is left as the player had it
        bool AutoStop { get { return RunCategory.AutoStopAllowed(src.Settings.runCategory); } }

        void ArmStopWatcher()
        {
            if (AutoStop) stopWatcher.Arm(); else stopWatcher.Disarm();
        }

        void OnTrophyTitleShown() { StopRun(stopWatcher.LeadSeconds + stopWatcher.BackdateSeconds); }

        void OnStartPauseClicked()
        {
            if (!StartButton.Enabled(progress)) return; // resuming a finished run would lose its finish
            if (!running && progress.elapsed <= 0.01f) { StartRun(0f); return; }
            if (running && !pauseArmed && RunStop.NeedsConfirm(progress, RtaSeconds)) { SetPauseArmed(true); return; }
            pauseArmed = false;
            if (!running && !progress.finished) ArmStopWatcher(); // resumed, maybe after a relaunch: StartRun never ran
            running = !running;
            if (running) { RunStop.Resume(progress); RtaResume(); progress.finished = false; }
            else { RtaPause(); RunStop.Pause(progress); sincePause = System.Diagnostics.Stopwatch.StartNew(); }
            nextSave = Time.unscaledTime + 10f;
            UpdateTimerText();
            UpdateStartLabel();
            Save();
        }

        void SetPauseArmed(bool armed)
        {
            if (armed) SetStopArmed(false); // one question at a time
            pauseArmed = armed;
            pauseArmedUntil = Time.unscaledTime + 3f;
            UpdateStartLabel();
        }

        void SetStopArmed(bool armed)
        {
            if (armed) SetPauseArmed(false);
            stopArmed = armed;
            stopArmedUntil = Time.unscaledTime + 3f;
            UpdatePauseHint();
        }

        // #180: shown where the player pauses: while a pause would count as a break, and on the first tap of an early one.
        // The list gives up the room for it, so nothing is covered
        void UpdatePauseHint()
        {
            if (pauseHintText == null) return;
            string hint = stopArmed ? StopConfirmHint
                : pauseArmed ? EarlyPauseWarning
                : running && !progress.wasPaused && RunStop.CanBreak(progress, RtaSeconds) ? PauseHint : "";
            if (hint == pauseHintText.text) return;
            pauseHintText.text = hint;
            float height = hint.Length == 0 ? 0f : pauseArmed && !stopArmed ? 32f : 18f;
            pauseHintText.rectTransform.sizeDelta = new Vector2(-16f, height);
            if (scroll != null) ((RectTransform)scroll.transform).offsetMin = new Vector2(0, FooterH + height);
        }

        void OnResetClicked()
        {
            if (!resetArmed)
            {
                resetArmed = true;
                resetArmedUntil = Time.unscaledTime + 3f;
                SetResetArmed(true);
                return;
            }

            resetArmed = false;
            SetResetArmed(false);
            pauseArmed = false;
            SetStopArmed(false);
            progress.resetUtcTicks = System.DateTime.UtcNow.Ticks; // don't re-apply the previous run's save
            lastRead = new BPSnapshot(); // the new run shows nothing yet: an untick before its first read records no facts, so a fact the first read shows is new (#169)
            autoSuppressed.Clear();
            stopWatcher.Disarm();
            igtDriven = false;
            igt.ResetRun();                                 // forget the accumulated days; wait for the next IGT start
            running = false;
            progress.elapsed = 0f;
            rtaClock = null;
            progress.rta = 0;
            progress.finished = false;
            progress.pbBefore = 0;
            RunStop.NewRun(progress);
            progress.DropUnlisted(states);
            foreach (var kv in states) { kv.Value.done = false; kv.Value.time = 0f; kv.Value.count = 0; }
            foreach (var kv in rows) kv.Value.toggle.SetIsOnWithoutNotify(false);

            // show every section again for the new run
            progress.collapsed.Clear();
            foreach (var sv in sections) sv.collapsed = false;

            content.anchoredPosition = Vector2.zero;
            RefreshAll();
            UpdateTimerText();
            UpdateStartLabel();
            Save();
        }

        void OnNextClicked()
        {
            string id = FirstUndone();
            if (id == null) return;
            rows[id].toggle.isOn = true;      // fires OnToggled
            ScrollTo(FirstUndone());
        }

        // ------------------------------------------------------------------ items, sections

        const string StopItemId = RunCategory.StopItemId;

        void OnToggled(string id, bool value)
        {
            var s = states[id];
            var rv = rows[id];

            if (rv.counterMax > 0)
            {
                // counter: each click adds one; clicking a finished counter steps it back by one
                SetCount(id, value ? Mathf.Min(rv.counterMax, s.count + 1) : Mathf.Max(0, rv.counterMax - 1));
                return;
            }

            // A run is ended by two taps on Stop timer: one stray tap (or Next) must not finish it (#182).
            bool finishing = value && id == StopItemId && RunStop.Accepts(running, progress.finished, progress.elapsed);
            if (finishing && !stopArmed)
            {
                rows[id].toggle.SetIsOnWithoutNotify(false);
                SetStopArmed(true);
                return;
            }

            if (value) autoSuppressed.Remove(id); else Untick(id);
            if (value) lastTicked = id;
            s.done = value;
            s.time = value ? RunTime : 0f;
            RefreshAll();
            Save();
            if (finishing) StopRun(0f); // also with Auto stop on: the watcher may have missed the trophy
        }

        // an untick by hand: the save must not tick the row again while it shows what it shows now (#169). A row the save has not
        // shown yet has nothing recorded: the first read after this notes what it shows and ticks nothing
        void Untick(string id)
        {
            autoSuppressed.Add(id);
            string trig;
            if (lastRead != null && triggers.TryGetValue(id, out trig)) progress.SetFacts(id, BPTrigger.TrueParts(trig, lastRead));
            else progress.DropFacts(id);
        }

        // right-click on a counter: one less, whether or not it is finished
        void OnCounterRightClicked(string id)
        {
            var s = states[id];
            int count = (s.done ? rows[id].counterMax : s.count) - 1;
            if (count >= 0) SetCount(id, count);
        }

        void SetCount(string id, int count)
        {
            var s = states[id];
            var rv = rows[id];
            s.count = count;
            bool complete = count >= rv.counterMax;
            // taking one off a full counter is an untick: the save file must not fill it again
            if (complete) autoSuppressed.Remove(id); else if (s.done) Untick(id);
            if (complete) lastTicked = id;
            s.done = complete;
            s.time = complete ? RunTime : 0f;
            rv.toggle.SetIsOnWithoutNotify(complete);
            RefreshAll();
            Save();
        }

        void CheckItem(string id)
        {
            ItemState st;
            RowView rv;
            if (!states.TryGetValue(id, out st) || st.done || !rows.TryGetValue(id, out rv)) return;
            lastTicked = id;
            st.done = true;
            st.time = RunTime;
            rv.toggle.SetIsOnWithoutNotify(true);
            RefreshAll();
        }

        void ToggleSection(SectionView sv)
        {
            sv.collapsed = !sv.collapsed;
            if (sv.collapsed) { if (!progress.collapsed.Contains(sv.title)) progress.collapsed.Add(sv.title); }
            else progress.collapsed.Remove(sv.title);
            Save();
            RefreshAll();
        }

        void CollapseStartSections()
        {
            bool changed = false;
            foreach (var sv in sections)
            {
                if (!sv.collapseOnStart || sv.collapsed) continue;
                sv.collapsed = true;
                if (!progress.collapsed.Contains(sv.title)) progress.collapsed.Add(sv.title);
                changed = true;
            }
            if (changed) RefreshAll();
        }

        // the first unfinished step the player can see: a collapsed section and a hidden row are passed over
        string FirstUndone()
        {
            foreach (var sv in sections)
            {
                if (sv.collapsed) continue;
                foreach (var id in sv.ids) if (!states[id].done && Counts(id)) return id;
            }
            return null;
        }

        // the Monk Drafting Studio note: its name is a title like the group titles (bold, accent colour, 12 pt, #166), then the
        // days and cost on the same line in the muted note style (the way a groupNote is drawn)
        string MonkLabel(string name, string detail)
        {
            return "<b><size=12><color=#" + ColorUtility.ToHtmlStringRGB(AccentColor) + ">" + name + "</color></size></b>  "
                + "<size=11><color=#" + ColorUtility.ToHtmlStringRGB(MutedColor) + ">" + detail + "</color></size>";
        }

        // a hidden row and the Monk Drafting Studio note (#154) are not steps: left out of the counts, never the step to do next
        bool Counts(string id)
        {
            return id != MonkStudio.RowId && !hiddenIds.Contains(id);
        }

        bool IsDone(string id)
        {
            ItemState st;
            return states.TryGetValue(id, out st) && st.done;
        }

        void ScrollTo(string id)
        {
            if (id == null) return;
            if (compact) { content.anchoredPosition = Vector2.zero; return; }
            LayoutRebuilder.ForceRebuildLayoutImmediate(content);
            float distFromTop = -content.InverseTransformPoint(rows[id].rect.position).y;
            float max = Mathf.Max(0f, content.rect.height - viewport.rect.height);
            content.anchoredPosition = new Vector2(0f, Mathf.Clamp(distFromTop - 140f, 0f, max));
        }

        // #118: "Cart pulled" follows its rule only when the MineCart number changes: it ticks or unticks to match, and
        // until then the box stays as it is, a hand tick or untick included. Returns true when progress needs saving.
        bool FollowMineCart(BPSnapshot snap)
        {
            const string id = "req_tomb_cart", rule = "field:MineCart>=0.45";
            string trig, raw;
            ItemState st;
            if (!triggers.TryGetValue(id, out trig) || trig != rule || !states.TryGetValue(id, out st)
                || !snap.fields.TryGetValue("MineCart", out raw)) return false;

            string before = progress.mineCart;
            if (progress.MineCartMoved(raw))
            {
                autoSuppressed.Remove(id); // the number moved: an earlier hand untick no longer holds the box back
                if (st.done && !BPTrigger.Evaluate(rule, snap))
                {
                    st.done = false;
                    st.time = 0f;
                    rows[id].toggle.SetIsOnWithoutNotify(false);
                }
                return true;
            }
            return before != progress.mineCart;
        }

        // Called on the main thread whenever the save file has been re-read.
        void OnSnapshot(BPSnapshot snap)
        {
            if (snap.fileWriteUtc.Ticks <= progress.resetUtcTicks) return; // save is older than the last Reset: nothing of it counts as a read

            // #169: a step ticked by hand stays on screen only until the next save read, then the stream view hides it
            bool released = lastTicked != null;
            lastTicked = null;
            lastRead = snap;
            ApplySnapshot(snap, true, released);
        }

        // the save's state applied to the checklist; newRead is false when this only shows again what the save already says.
        // The save overrides a hand tick (#169): a row unticked by hand stays unticked while the save shows what it showed
        // then (kept in progress.json, so also when the fact came while the checklist was closed), but a new fact for the
        // row ticks it again as if it had never been unticked
        void ApplySnapshot(BPSnapshot snap, bool newRead, bool changed)
        {
            if (snap.fileWriteUtc.Ticks <= progress.resetUtcTicks) return; // save is older than the last Reset: also when it is only shown again
            changed |= FollowMineCart(snap);
            bool factsChanged = false;
            foreach (var id in order)
            {
                ItemState st = states[id];
                string trig;
                if (st.done || !triggers.TryGetValue(id, out trig)) continue;
                if (autoSuppressed.Contains(id))
                {
                    if (!newRead) continue;
                    List<string> now = BPTrigger.TrueParts(trig, snap), known = progress.FactsFor(id);
                    if (known == null || !BPTrigger.HasNewPart(now, known) || !BPTrigger.Evaluate(trig, snap))
                    {
                        factsChanged |= progress.SetFacts(id, now);
                        continue;
                    }
                    autoSuppressed.RemoveAll(x => x == id); // as if it had never been unticked: the save ticks it, and the view hides it
                    progress.DropFacts(id);
                }
                else if (!BPTrigger.Evaluate(trig, snap)) continue;

                st.done = true;
                // the save is written at end of day, so this is when we noticed. With the clock stopped there is no split:
                // a negative time is never shown, but records how far the clock had run (0 = before the run)
                st.time = running ? RunTime : -RunTime;
                rows[id].toggle.SetIsOnWithoutNotify(true);
                changed = true;
            }

            if (changed) { RefreshAll(); Save(); }
            else if (factsChanged) Save();
        }

        // ------------------------------------------------------------------ refresh

        void RefreshAll()
        {
            hiddenIds.Clear();
            foreach (var id in order)
                if (RowVisibility.IsHidden(id, IsDone)) hiddenIds.Add(id);
            int monkRemaining = MonkStudio.Remaining(MonkStudio.StudioIds(def), IsDone);
            if (states.ContainsKey(MonkStudio.RowId) && !MonkStudio.IsShown(monkRemaining)) hiddenIds.Add(MonkStudio.RowId);
            currentId = FirstUndone();

            // latest split = the finished step with the highest time; the one before it gives the segment length
            string lastDone = null, lastSplitId = null;  // lastDone: the row the stream view keeps (the last one ticked by hand), else none
            float lastT = -1f, prevT = 0f;
            int done = 0;
            foreach (var id in order)
            {
                var st = states[id];
                if (!st.done || !Counts(id)) continue;
                done++;
                if (st.time > 0f && st.time >= lastT) { prevT = lastT < 0f ? 0f : lastT; lastT = st.time; lastSplitId = id; }
                else if (st.time > prevT) prevT = st.time;
            }
            segmentStart = lastT < 0f ? 0f : lastT;
            liveSegment.Reset();   // the loop below rewrites every split text

            // stream view keeps the step ticked by hand or by the app last, until the next save read (or it is unticked or reset).
            // A step the save ticked is hidden at once: it is not kept (#169)
            ItemState ticked;
            if (lastTicked != null && states.TryGetValue(lastTicked, out ticked) && ticked.done) lastDone = lastTicked;
            else lastTicked = null;

            foreach (var id in order)
            {
                var rv = rows[id];
                var st = states[id];
                bool isCurrent = id == currentId;

                // stream view: hide finished rows, but keep the most recent one so it can still be unchecked
                if (!rv.grouped) rv.rect.gameObject.SetActive(!hiddenIds.Contains(id) && (!compact || !st.done || id == lastDone));

                // a counter the save file ticked has no clicks counted, but is full
                int count = st.done ? rv.counterMax : st.count;
                string label = rv.counterMax > 0 ? rv.baseText + "  " + count + "/" + rv.counterMax : rv.baseText;
                if (rv.grouped && st.done && st.time > 0f)
                    label += " <size=10><color=#8A93A6>" + FormatTime(st.time, false) + "</color></size>";
                if (id == MonkStudio.RowId) label = MonkLabel(rv.name, MonkStudio.Detail(monkRemaining));
                rv.label.text = label;
                rv.label.color = st.done ? MutedColor : TextColor;

                if (rv.split != null)
                {
                    rv.split.text = st.done && st.time > 0f ? FormatTime(st.time, false) : ""; // current row: filled live
                    rv.split.color = st.done ? MutedColor : AccentColor;
                }
                if (rv.edge != null) rv.edge.gameObject.SetActive(isCurrent && !st.done);

                var c = rv.toggle.colors;
                Color baseCol = isCurrent ? CurrentColor : (st.done ? DoneRowColor : RowColor);
                c.normalColor = baseCol;
                c.selectedColor = baseCol;
                c.disabledColor = baseCol;
                c.highlightedColor = isCurrent ? CurrentColor : RowHover;
                c.pressedColor = RowHover;
                c.fadeDuration = 0.05f;
                rv.toggle.colors = c;
            }

            // stream view: a group line disappears once everything in it is done (except the most recent step)
            foreach (var g in groups)
            {
                bool show = !compact;
                foreach (var gid in g.ids)
                    if (!states[gid].done || gid == lastDone) { show = true; break; }
                bool allHidden = true;
                foreach (var gid in g.ids)
                    if (!hiddenIds.Contains(gid)) { allHidden = false; break; }
                g.rect.gameObject.SetActive(show && !allHidden);
            }

            foreach (var sv in sections)
            {
                int d = 0, visibleDone = 0, shown = 0;
                float sectionEnd = 0f, unsplitEnd = 0f;
                bool anyVisible = false;
                foreach (var id in sv.ids)
                {
                    if (hiddenIds.Contains(id)) continue;
                    var st = states[id];
                    if (Counts(id))
                    {
                        shown++;
                        if (st.done) { d++; sectionEnd = Mathf.Max(sectionEnd, st.time); unsplitEnd = Mathf.Max(unsplitEnd, -st.time); }
                    }
                    if (rows[id].rect.gameObject.activeInHierarchy)
                    {
                        anyVisible = true;
                        if (st.done) visibleDone++;
                    }
                }
                int hiddenDone = d - visibleDone;
                bool complete = shown > 0 && d == shown;

                sv.chevron.sprite = UiSprites.Get(sv.collapsed ? UiSprites.Icon.ChevronRight : UiSprites.Icon.ChevronDown);
                // finished: when, unless no step has a split or one without was noticed with the clock past the last split
                sv.headerRight.text = complete && sectionEnd > 0f && sectionEnd >= unsplitEnd ? FormatTime(sectionEnd, false) : d + "/" + shown;
                sv.headerRight.color = complete ? DoneColor : MutedColor;
                sv.headerGo.SetActive(!compact || anyVisible || hiddenDone > 0);

                if (sv.summary != null)
                {
                    sv.summary.text = hiddenDone + " completed";
                    sv.summary.gameObject.SetActive(compact && !sv.collapsed && hiddenDone > 0);
                }

                if (sv.collapsed)
                    foreach (var blk in sv.blocks) blk.SetActive(false);
            }

            // header: progress and the last split
            int total = 0;
            foreach (var id in order) if (Counts(id)) total++;
            float frac = total > 0 ? (float)done / total : 0f;
            progressText.text = done + "/" + total + "  \u00b7  " + Mathf.RoundToInt(frac * 100f) + "%";
            barFill.anchorMax = new Vector2(frac, 1);

            if (lastSplitId != null)
            {
                lastSplitName.text = "<color=#8A93A6>LAST</color>  " + rows[lastSplitId].name;
                lastSplitTime.text = "<color=#8A93A6>+" + FormatTime(lastT - prevT, false) + "</color>  " + FormatTime(lastT, false);
            }
            else
            {
                lastSplitName.text = currentId != null ? "<color=#8A93A6>NEXT</color>  " + rows[currentId].name : "";
                lastSplitTime.text = "";
            }

            UpdateLiveSegment();
            if (compact && content != null) content.anchoredPosition = Vector2.zero;
        }

        // the current step's split column shows how long it has been going ("+1:23")
        void UpdateLiveSegment()
        {
            RowView rv;
            if (currentId == null || !rows.TryGetValue(currentId, out rv) || rv.split == null) return;
            bool show = running || RunTime > 0.01f;
            // whole seconds only: rebuild the text when the second (or the row) changes, not every frame
            string text = liveSegment.Next(rv, show, Mathf.Max(0f, RunTime - segmentStart), t => FormatTime(t, false));
            if (text != null) rv.split.text = text;
        }

        // speedrun.com times Blue Prince in real time (RTA), so the big timer and the splits are RTA.
        // The in-game time (IGT) is shown underneath for reference.
        void UpdateTimerText()
        {
            UpdateClockText();
            UpdatePbText();
        }

        /// <summary>Every frame of a run: the clocks always, the PB and WR lines only once a second.</summary>
        void TickTimerText()
        {
            UpdateClockText();
            bool unused;
            if (SecondsPast(CurrentPb(out unused)) != pbTextSecond) UpdatePbText();
        }

        // counted from the PB, not from the start, so "PB +0:12" changes on time
        long SecondsPast(double best) { return (long)System.Math.Floor(RtaSeconds - best); }

        void UpdateClockText()
        {
            timerText.text = FormatTime(RunTime, true);
            timerText.color = running ? TextColor : MutedColor;

            if (igtText != null)
            {
                bool igtLive = igt != null && igt.Enabled && igt.Active;
                // progress.elapsed is the game's time only when IGT started this run; otherwise it is the app's own clock
                string igtLabel = IgtLine.Text(igtDriven, igtDriven ? FormatTime(progress.elapsed, true) : "");
                if (igtText.text != igtLabel) igtText.text = igtLabel;
                igtText.color = igtDriven && igtLive ? AccentColor : MutedColor;
            }
        }

        // ---- personal best (RTA at the Explorer Trophy)

        // one file per category and Explorer% sub-category, so an NMG run never touches the Glitchless best and vice versa
        string PbPath { get { return System.IO.Path.Combine(Application.persistentDataPath, RunCategory.PbFileName(src.Settings.runCategory, src.Settings.subCategory)); } }

        void LoadPb()
        {
            pbFile = new PbFile(PbPath,
                json => JsonUtility.FromJson<PersonalBest>(json),
                best => JsonUtility.ToJson(best, true),
                message => Debug.LogWarning("[BPChecklist] " + message));
            pbFile.Load();
        }

        void RecordFinish()
        {
            progress.finished = true;
            if (pbFile.Unknown) pbFile.Load();         // it may be readable by now
            bool unused;
            progress.pbBefore = CurrentPb(out unused); // what the header showed as PB: speedrun.com or a faster local run
            // with pb.json unknown, only a run no faster than the speedrun.com PB can be judged
            if (pbFile.Unknown && (progress.pbBefore <= 0 || progress.rta < progress.pbBefore)) progress.pbBefore = -1;
            pbFile.Record(new PersonalBest
            {
                rta = progress.rta,
                igt = igtDriven ? progress.elapsed : 0,
                date = System.DateTime.Now.ToString("yyyy-MM-dd HH:mm")
            });
        }

        void ClearPb()
        {
            pbFile.Clear(); // a finished run keeps its result: pbBefore = 0 would call it a NEW PB
            UpdateTimerText();
        }

        /// <summary>
        /// The PB to beat: your speedrun.com PB, unless a run finished in this app was faster (isLocal). 0 = none.
        /// </summary>
        double CurrentPb(out bool isLocal)
        {
            double online = src != null && src.Settings.enabled && src.Result != null ? src.Result.pb : 0;
            return SpeedrunCom.EffectivePb(pb != null ? pb.rta : 0, online, out isLocal);
        }

        // header, under the status: "PB 1:45:12", red "PB +0:12" once this run is already slower,
        // and after the trophy "NEW PB", "+0:42 vs PB" or "Unofficial (paused)"; then the world record
        void UpdatePbText()
        {
            if (pbText == null) return;
            string text;
            Color color = MutedColor;
            double now = RtaSeconds;
            bool isLocal;
            double best = CurrentPb(out isLocal);
            pbTextSecond = SecondsPast(best);

            if (progress.finished)
            {
                if (progress.pbBefore < 0) text = "PB  --";   // pb.json could not be loaded: no verdict
                else if (progress.pbBefore <= 0 || progress.rta < progress.pbBefore) { text = "NEW PB"; color = DoneColor; }
                else { text = "+" + FormatTime((float)(progress.rta - progress.pbBefore), false) + " vs PB"; color = BadColor; }
            }
            else if (best > 0)
            {
                if (now > best) { text = "PB +" + FormatTime((float)(now - best), false); color = BadColor; }
                else text = "PB " + FormatTime((float)best, false);
            }
            else text = "PB  --";
            if (progress.finished && progress.wasPaused) { text = "Unofficial (paused)"; color = WarnColor; }

            if (pbText.text != text) pbText.text = text;
            pbText.color = color;
            if (breaksText != null) breaksText.text = RunStop.SegmentedLabel(progress);

            if (wrText == null) return;
            string wr = "";
            if (src != null && src.Settings.enabled)
            {
                var r = src.Result;
                wr = r != null && r.wr > 0 ? "WR " + FormatTime((float)r.wr, false) + " " + r.wrPlayer : "WR  --";
            }
            if (wrText.text != wr) wrText.text = wr;
        }

        /// <summary>The official run time: real time since the step counter appeared on Day 1.</summary>
        float RunTime { get { return (float)RtaSeconds; } }

        // ---- real-time clock: wall time, so frame hitches or IGT pauses (loading, between days) don't affect it

        double RtaSeconds { get { return progress.rta + (rtaClock != null ? rtaClock.Elapsed.TotalSeconds : 0.0); } }

        void RtaResume() { if (rtaClock == null) rtaClock = System.Diagnostics.Stopwatch.StartNew(); }

        void RtaPause()
        {
            if (rtaClock == null) return;
            progress.rta += rtaClock.Elapsed.TotalSeconds;
            rtaClock = null;
        }

        float noClassSince = -1f;

        // One short dot + label in the stream header; full IGT messages stay in Settings.
        void UpdateStatusLine()
        {
            if (statusText == null) return;

            // how long a run has been timed without the IGT reader finding the game's timer class
            if (!running || igt == null || !IgtHealth.ClassMissing(igt.State)) noClassSince = -1f;
            else if (noClassSince < 0f) noClassSince = Time.unscaledTime;

            string label;
            Color color = MutedColor;
            if (resetArmed) { label = "Confirm reset"; color = WarnColor; }
            else if (stopArmed) { label = "Confirm stop"; color = WarnColor; }
            else if (pauseArmed) { label = "Confirm pause"; color = WarnColor; }
            else if (saveLocked) { label = "Not saving!"; color = BadColor; }
            else if (saveLost && !running && progress.elapsed <= 0.01f) { label = "Save damaged"; color = BadColor; }
            else if (!running && progress.finished) { label = "Finished"; }
            else if (!running && progress.elapsed > 0.01f) { label = "Paused"; color = WarnColor; }
            else if (igt != null && igt.Enabled)
            {
                IgtState state = IgtHealth.Shown(igt.State, noClassSince < 0f ? 0f : Time.unscaledTime - noClassSince);
                label = IgtHealth.Label(state);
                if (state == IgtState.Error) color = BadColor;
                else if (state == IgtState.Searching) color = WarnColor;
                else if (state == IgtState.Reading) color = DoneColor;
            }
            else if (running) { label = "Timer running"; color = DoneColor; }
            else { label = "Waiting to start"; }
            if (badChecklist && !resetArmed && !stopArmed && !pauseArmed) { label = "Bad checklist"; color = BadColor; }

            if (label != statusText.text) statusText.text = label;
            if (statusDot != null) statusDot.color = color;
        }

        static string FormatTime(float t, bool centis)
        {
            int total = Mathf.FloorToInt(t);
            int h = total / 3600, m = (total % 3600) / 60, s = total % 60;
            string core = h > 0 ? h + ":" + m.ToString("00") + ":" + s.ToString("00") : m + ":" + s.ToString("00");
            return centis ? core + "." + Mathf.FloorToInt((t - total) * 100f).ToString("00") : core;
        }
    }
}
