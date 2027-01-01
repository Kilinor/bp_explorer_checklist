using System;
using System.IO;

namespace BPChecklist
{
    public enum FileState { Ok, Unreadable, Corrupt }   // Ok: loaded, or there is no file

    /// <summary>
    /// A user data file that is written atomically and read with its .bak as a fallback. A file that can't be read
    /// (the .bak too, when it is needed) is never written over; one with bad contents is moved aside (.corrupt)
    /// before the next write.
    /// </summary>
    public class GuardedFile<T> where T : class
    {
        readonly string path;
        readonly Func<string, T> parse;           // null or an exception = bad contents
        readonly Func<T, string> serialize;
        readonly Action<string> warn;
        bool backupBad;

        public GuardedFile(string path, Func<string, T> parse, Func<T, string> serialize, Action<string> warn = null)
        {
            this.path = path;
            this.parse = parse;
            this.serialize = serialize;
            this.warn = warn;
        }

        /// <summary>What was loaded or last written, possibly from the backup; null if there is nothing.</summary>
        public T Value { get; private set; }

        /// <summary>State of the main file; also Unreadable if the backup was needed and could not be read.</summary>
        public FileState State { get; private set; }

        /// <summary>There is saved data on disk, but neither the file nor its backup could be loaded.</summary>
        public bool Lost { get { return Value == null && (State != FileState.Ok || backupBad); } }

        /// <summary>What to tell the user about a settings file that did not load; null if it did (see LoadOrCreate).</summary>
        public string Problem { get; private set; }

        /// <summary>
        /// For a settings file: what it holds, or else the defaults, which are written out when there is no file so that
        /// it can be edited by hand. The backup stands in for a file that does not load, not for one deleted to get the
        /// defaults back. A file that does not load is left for the user to repair: only a later Write goes over it,
        /// keeping a copy.
        /// </summary>
        public T LoadOrCreate(T defaults)
        {
            if (File.Exists(path)) Load();
            if (State != FileState.Ok)
            {
                string name = Path.GetFileName(path);
                string used = Value != null ? "its backup is used" : "the defaults are used";
                Problem = State == FileState.Unreadable
                    ? name + " could not be read: " + used + " and changes are not saved."
                    : name + " has an error: " + used + ". A .corrupt copy is kept before it is replaced.";
            }
            else if (Value == null) Write(defaults);
            return Value ?? defaults;
        }

        public void Load()
        {
            Value = null;
            State = FileState.Ok;
            backupBad = false;

            T value;
            if (File.Exists(path))
            {
                State = Read(path, out value);
                Value = value;
            }

            string backup = SafeFile.BackupPath(path);
            if (Value != null || !File.Exists(backup)) return;
            FileState backupState = Read(backup, out value);
            // it may be fine, only held for now: nothing may be written or moved until it has been read
            if (backupState == FileState.Unreadable) State = FileState.Unreadable;
            backupBad = backupState == FileState.Corrupt;
            Value = value;
            if (value != null) Warn("using the backup " + Path.GetFileName(backup));
        }

        /// <summary>Returns true if written.</summary>
        public bool Write(T value)
        {
            if (State == FileState.Unreadable) return false;   // Load has already said why
            try
            {
                if (State == FileState.Corrupt) SetAside(path);
                if (backupBad) SetAside(SafeFile.BackupPath(path));
                SafeFile.WriteAllText(path, serialize(value));
            }
            catch (Exception e) { Warn("could not save: " + e.Message); return false; }

            if (Problem != null && State == FileState.Corrupt)
                Problem = Path.GetFileName(path) + " had an error: it was replaced and the old one kept as .corrupt.";
            Value = value;
            State = FileState.Ok;
            backupBad = false;
            return true;
        }

        public void Delete()
        {
            try
            {
                if (State == FileState.Corrupt) SetAside(path);
                SafeFile.Delete(path);
                State = FileState.Ok;
                backupBad = false;
            }
            catch (Exception e) { Warn("could not delete: " + e.Message); }
            Value = null;
        }

        FileState Read(string file, out T value)
        {
            value = null;
            string name = Path.GetFileName(file);
            string text;
            try { text = File.ReadAllText(file); }
            catch (Exception e) { Warn("could not read " + name + ": " + e.Message); return FileState.Unreadable; }

            try { value = parse(text); }
            catch (Exception e) { Warn("could not parse " + name + ": " + e.Message); return FileState.Corrupt; }

            if (value != null) return FileState.Ok;
            Warn(name + " holds no valid data");
            return FileState.Corrupt;
        }

        // keep the bad file; never replace an earlier copy
        void SetAside(string file)
        {
            if (!File.Exists(file)) return;
            string copy = file + ".corrupt";
            for (int i = 1; File.Exists(copy); i++) copy = file + ".corrupt" + i;
            File.Move(file, copy);
            Warn("kept the unreadable contents as " + Path.GetFileName(copy));
        }

        void Warn(string message)
        {
            if (warn != null) warn(message);
        }
    }
}
