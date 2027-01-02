using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace BPChecklist
{
    /// <summary>
    /// Watches Blue Prince's save file and publishes a parsed snapshot whenever it changes.
    /// Reading/decrypting/parsing happens on a worker thread; events fire on the main thread.
    /// NOTE: the game only writes its save at the end of each in-game day, so updates arrive then.
    ///
    /// Files in Application.persistentDataPath:
    ///   autotrack.json       settings (save folder, slot, password override, ...)
    ///   event_aliases.json   your own BPEvent -> save-field mappings
    ///   save_fields.txt      every field / room count found in the last read (use it to find field names)
    ///   event_map.txt        which BPEvent values resolve to a save field, and which are currently true
    ///   events_log.txt       timestamped log of events that flipped to true while the app was running
    /// Debug mode (Settings) also writes a decrypted text copy of the save for each in-game day to the working folder
    /// (empty = save_backups in the data folder); see SaveBackup.
    /// </summary>
    public class BPSaveMonitor : MonoBehaviour
    {
        [Serializable]
        class Settings
        {
            public string saveDirectory = "";   // empty = auto-detect
            public string saveFileName = BPSaveReader.DefaultFileName;
            public int slot = 1;                // 1 = "BluePrint", 2 = "BluePrint2", ...
            public string password = "";        // empty = built-in Steam password
            public bool useLargestFileInFolder = false; // Game Pass-style layouts (untested)
            public float pollSeconds = 1f;
            public bool debugMode = false;      // keep a decrypted text copy of the save for each in-game day
            public string workingDirectory = ""; // where debug files go; empty = save_backups in the data folder
        }

        [Serializable] class AliasEntry { public string eventName; public string spec; }
        [Serializable] class AliasFile { public List<AliasEntry> aliases = new List<AliasEntry>(); }

        public event Action<BPSnapshot> SnapshotUpdated;   // main thread

        public BPSnapshot Latest { get; private set; }
        public string Status { get; private set; }
        /// <summary>Why autotrack.json was not loaded; null if it was.</summary>
        public string SettingsProblem { get { return settingsFile != null ? settingsFile.Problem : null; } }

        public int Slot { get { return settings.slot; } }
        public string SaveDirectoryOverride { get { return settings.saveDirectory ?? ""; } }
        public string SlotKey { get { return settings.slot <= 1 ? "BluePrint" : "BluePrint" + settings.slot; } }

        public bool DebugMode { get { return settings.debugMode; } }
        public string WorkingDirectory { get { return settings.workingDirectory ?? ""; } }
        public string BackupFolder { get { return SaveBackup.Folder(settings.workingDirectory, dataDir); } }
        /// <summary>Debug mode's last backup, or why it failed; empty while it is off.</summary>
        public string DebugStatus { get; private set; }

        static string[] eventNames;

        Settings settings;
        GuardedFile<Settings> settingsFile;
        string dataDir;
        string lastPath;
        DateTime lastWrite;
        long lastLength;
        float nextPoll;
        bool forceReload;
        readonly ReadRetry retry = new ReadRetry();
        readonly SaveFolderCache autoFolder = new SaveFolderCache(BPSaveReader.FindSaveDirectory);

        readonly object gate = new object();
        volatile bool reading;
        BPSnapshot pending;
        string pendingError;
        string pendingBackup;     // debug mode: the last backup's result, from the worker

        // ------------------------------------------------------------------ lifecycle

        void Awake()
        {
            dataDir = Application.persistentDataPath;
            Status = "Autotrack: starting...";

            if (eventNames == null)
            {
                var all = new List<string>(Enum.GetNames(typeof(BPEvent)));
                all.Remove("Null");
                eventNames = all.ToArray();
            }

            LoadSettings();
            var aliasFile = LoadJson("event_aliases.json", new AliasFile());
            foreach (var a in aliasFile.aliases)
                if (a != null && !string.IsNullOrWhiteSpace(a.eventName) && !string.IsNullOrWhiteSpace(a.spec))
                    BPTrigger.Aliases[a.eventName.Trim()] = a.spec.Trim();
        }

        void Update()
        {
            BPSnapshot snap = null;
            string error = null;
            string backup = null;
            lock (gate)
            {
                snap = pending; pending = null;
                error = pendingError; pendingError = null;
                backup = pendingBackup; pendingBackup = null;
            }
            if (backup != null) DebugStatus = backup;

            if (snap != null && !string.Equals(snap.slotKey, SlotKey, StringComparison.OrdinalIgnoreCase)) snap = null;

            if (snap != null)
            {
                retry.Clear();
                Apply(snap);
            }
            else if (error != null)
            {
                retry.Failed(Time.unscaledTime); // the file may not change again before the next in-game day
                Status = "Autotrack: read error - " + Shorten(error);
            }

            if (Time.unscaledTime >= nextPoll)
            {
                nextPoll = Time.unscaledTime + Mathf.Max(0.25f, settings.pollSeconds);
                Poll();
            }
        }

        /// <summary>Switch save slot (1 = "BluePrint", 2 = "BluePrint2", ...). Saved to autotrack.json.</summary>
        public void SetSlot(int slot)
        {
            slot = Mathf.Max(1, slot);
            if (slot == settings.slot) return;
            settings.slot = slot;
            Latest = null; // don't diff events across different slots
            Status = "Autotrack: switching to slot " + slot + "...";
            SaveSettings();
            forceReload = true;
        }

        /// <summary>Override the save folder (empty = auto-detect). Saved to autotrack.json.</summary>
        public void SetSaveDirectory(string directory)
        {
            directory = (directory ?? "").Trim().Trim('"');
            autoFolder.Forget();
            if (directory == (settings.saveDirectory ?? "")) { forceReload = true; return; }
            settings.saveDirectory = directory;
            Latest = null;
            Status = "Autotrack: checking save folder...";
            SaveSettings();
            forceReload = true;
        }

        /// <summary>Debug mode on/off. Turning it on backs up the current save straight away. Saved to autotrack.json.</summary>
        public void SetDebugMode(bool on)
        {
            if (on == settings.debugMode) return;
            settings.debugMode = on;
            DebugStatus = on ? "Debug: backing up the current save..." : "";
            SaveSettings();
            if (on) forceReload = true;
        }

        /// <summary>The folder debug files go to (empty = save_backups in the data folder). Saved to autotrack.json.</summary>
        public void SetWorkingDirectory(string directory)
        {
            directory = (directory ?? "").Trim().Trim('"').Trim();
            if (directory == (settings.workingDirectory ?? "")) return;
            settings.workingDirectory = directory;
            SaveSettings();
            if (settings.debugMode)
            {
                DebugStatus = "Debug: backing up to the new folder...";
                forceReload = true;
            }
        }

        void LoadSettings()
        {
            settingsFile = new GuardedFile<Settings>(Path.Combine(dataDir, "autotrack.json"), JsonUtility.FromJson<Settings>,
                s => JsonUtility.ToJson(s, true), m => Debug.LogWarning("[BPChecklist] autotrack.json: " + m));
            settings = settingsFile.LoadOrCreate(new Settings());
        }

        void SaveSettings() { if (settingsFile != null) settingsFile.Write(settings); }

        /// <summary>Re-read the save on the next poll even if the file looks unchanged.</summary>
        public void ForceReload()
        {
            autoFolder.Forget();
            forceReload = true;
        }

        // ------------------------------------------------------------------ polling / reading

        void Poll()
        {
            if (reading) return;

            string path = ResolveSavePath();
            if (path == null || !File.Exists(path))
            {
                Status = "Autotrack: save not found - set saveDirectory in autotrack.json";
                return;
            }

            var fi = new FileInfo(path);
            DateTime write = fi.LastWriteTimeUtc;
            long length = fi.Length;

            bool changed = forceReload || path != lastPath || write != lastWrite || length != lastLength;
            if (changed) retry.Clear();                      // a new read starts again with a short delay
            else if (!retry.Due(Time.unscaledTime)) return;

            forceReload = false;
            lastPath = path; lastWrite = write; lastLength = length;
            StartRead(path, write);
        }

        string ResolveSavePath()
        {
            string dir = string.IsNullOrWhiteSpace(settings.saveDirectory)
                ? autoFolder.Get(Time.unscaledTime)
                : settings.saveDirectory;
            if (dir == null || !Directory.Exists(dir)) return null;

            if (settings.useLargestFileInFolder)
            {
                FileInfo best = null;
                foreach (var f in new DirectoryInfo(dir).GetFiles())
                    if (best == null || f.Length > best.Length) best = f;
                return best != null ? best.FullName : null;
            }
            return Path.Combine(dir, settings.saveFileName);
        }

        void StartRead(string path, DateTime writeUtc)
        {
            reading = true;
            string password = string.IsNullOrEmpty(settings.password) ? BPSaveReader.DefaultPassword : settings.password;
            string slotKey = SlotKey;
            bool backup = settings.debugMode;
            string backupFolder = BackupFolder;

            Task.Run(() =>
            {
                try
                {
                    Thread.Sleep(300); // let the game finish writing
                    BPSnapshot snap = null;
                    string plain = null;
                    Exception last = null;
                    for (int attempt = 0; attempt < 3 && snap == null; attempt++)
                    {
                        try
                        {
                            byte[] raw = BPSaveReader.ReadAllShared(path);
                            plain = BPSaveReader.Decrypt(raw, password);
                            snap = BPSaveReader.Parse(plain, slotKey, writeUtc);
                        }
                        catch (Exception e)
                        {
                            last = e;
                            Thread.Sleep(300);
                        }
                    }
                    string backupResult = null;
                    if (backup && snap != null)
                    {
                        try
                        {
                            string file = SaveBackup.Write(backupFolder, writeUtc.ToLocalTime(), slotKey, snap.day, plain);
                            backupResult = "Debug: day " + snap.day + " saved to " + file;
                        }
                        catch (Exception e) { backupResult = "Debug: could not write the backup - " + e.Message; }
                    }
                    lock (gate)
                    {
                        if (snap != null) pending = snap;
                        else pendingError = last != null ? last.Message : "unknown error";
                        if (backupResult != null) pendingBackup = backupResult;
                    }
                }
                finally
                {
                    reading = false;
                }
            });
        }

        // ------------------------------------------------------------------ main-thread handling

        void Apply(BPSnapshot snap)
        {
            BPSnapshot prev = Latest;
            Latest = snap;
            EnsureEventNames();

            if (prev != null)
            {
                foreach (var name in eventNames)
                {
                    string trig = "event:" + name;
                    if (!BPTrigger.Evaluate(trig, prev) && BPTrigger.Evaluate(trig, snap))
                    {
                        Debug.Log("[BPChecklist] Event: " + name);
                        LogEvent(name);
                    }
                }
            }

            WriteReports(snap);

            Status = "Autotrack: slot " + settings.slot + "  |  day " + snap.day + "  |  read " + DateTime.Now.ToString("HH:mm:ss")
                     + (snap.slotFound ? "" : "  |  slot empty");

            if (SnapshotUpdated != null) SnapshotUpdated(snap);
        }

        // static, so it can be null when Unity keeps statics across play sessions (domain reload off) - build on demand
        static void EnsureEventNames()
        {
            if (eventNames != null) return;
            var all = new List<string>(Enum.GetNames(typeof(BPEvent)));
            all.Remove("Null");
            eventNames = all.ToArray();
        }

        void LogEvent(string name)
        {
            try
            {
                File.AppendAllText(Path.Combine(dataDir, "events_log.txt"),
                    DateTime.UtcNow.ToString("o") + "\t" + name + "\n");
            }
            catch { /* logging is best-effort */ }
        }

        void WriteReports(BPSnapshot snap)
        {
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine("Slots in file: " + string.Join(", ", snap.slotsInFile));
                sb.AppendLine("Active slot: " + snap.slotKey + (snap.slotFound ? "" : "  (NOT FOUND / empty)"));
                sb.AppendLine("Day: " + snap.day);
                sb.AppendLine();
                sb.AppendLine("== Fields ==");
                var keys = new List<string>(snap.fields.Keys);
                keys.Sort(StringComparer.OrdinalIgnoreCase);
                foreach (var k in keys) sb.AppendLine(k + " = " + snap.fields[k]);
                sb.AppendLine();
                sb.AppendLine("== Arrays (name: count [first values]) ==");
                var arrNames = new List<string>(snap.arrays.Keys);
                arrNames.Sort(StringComparer.OrdinalIgnoreCase);
                foreach (var n in arrNames)
                {
                    var l = snap.arrays[n];
                    int show = Math.Min(l.Count, 30);
                    sb.AppendLine(n + ": " + l.Count + " [" + string.Join(", ", l.GetRange(0, show)) + (l.Count > show ? ", ..." : "") + "]");
                }
                sb.AppendLine();
                sb.AppendLine("== Room records (draft counts) ==");
                var rooms = new List<string>(snap.rooms.Keys);
                rooms.Sort(StringComparer.OrdinalIgnoreCase);
                foreach (var r in rooms) sb.AppendLine(r + " = " + snap.rooms[r]);
                File.WriteAllText(Path.Combine(dataDir, "save_fields.txt"), sb.ToString());

                EnsureEventNames();
                var map = new StringBuilder();
                foreach (var name in eventNames)
                {
                    string spec = BPTrigger.ResolveEvent(name, snap);
                    map.Append(name).Append(" -> ").Append(spec ?? "(no matching save field)");
                    if (spec != null && BPTrigger.Evaluate(spec, snap)) map.Append("   [TRUE]");
                    map.AppendLine();
                }
                File.WriteAllText(Path.Combine(dataDir, "event_map.txt"), map.ToString());
            }
            catch { /* reports are best-effort */ }
        }

        // ------------------------------------------------------------------ helpers

        T LoadJson<T>(string fileName, T defaults) where T : class
        {
            string path = Path.Combine(dataDir, fileName);
            try
            {
                if (File.Exists(path))
                {
                    var loaded = JsonUtility.FromJson<T>(File.ReadAllText(path));
                    if (loaded != null) return loaded;
                }
                else
                {
                    SafeFile.WriteAllText(path, JsonUtility.ToJson(defaults, true));
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[BPChecklist] Could not read " + fileName + ": " + e.Message);
            }
            return defaults;
        }

        static string Shorten(string s)
        {
            return s.Length > 60 ? s.Substring(0, 60) + "..." : s;
        }
    }
}
