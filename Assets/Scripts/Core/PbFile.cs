using System;
using System.IO;

namespace BPChecklist
{
    /// <summary>
    /// pb.json on disk. A file that is there but can't be loaded is never simply written over: one that can't be
    /// read at all is left alone, one with bad contents is copied aside (pb.json.corrupt) before the next write.
    /// </summary>
    public class PbFile
    {
        enum State { Ok, Unreadable, Corrupt }   // Ok: loaded, or there is no file

        readonly string path;
        readonly Func<string, PersonalBest> parse;
        readonly Func<PersonalBest, string> serialize;
        readonly Action<string> warn;
        State state;

        public PbFile(string path, Func<string, PersonalBest> parse, Func<PersonalBest, string> serialize,
                      Action<string> warn = null)
        {
            this.path = path;
            this.parse = parse;
            this.serialize = serialize;
            this.warn = warn;
        }

        /// <summary>The stored best run; null if there is none, or if it is unknown.</summary>
        public PersonalBest Best { get; private set; }

        /// <summary>There is a pb.json but it could not be loaded, so the stored best is not known.</summary>
        public bool Unknown { get { return state != State.Ok; } }

        public void Load()
        {
            Best = null;
            state = State.Ok;
            if (!File.Exists(path)) return;

            string text;
            try { text = File.ReadAllText(path); }
            catch (Exception e) { state = State.Unreadable; Warn("could not read it: " + e.Message); return; }

            try { Best = parse(text); }
            catch (Exception e) { Warn("could not parse it: " + e.Message); }
            if (Best != null && Best.rta > 0) return;
            Best = null;
            state = State.Corrupt;
            Warn("it holds no valid best run");
        }

        /// <summary>
        /// Store a finished run if it beats the stored best. A failed load is retried first. Returns true if written.
        /// </summary>
        public bool Record(PersonalBest run)
        {
            if (Unknown) Load();
            if (state == State.Unreadable) { Warn("left untouched, this run was not stored as a PB"); return false; }
            if (state == State.Ok && Best != null && run.rta >= Best.rta) return false;

            try
            {
                if (state == State.Corrupt) SetAside();
                File.WriteAllText(path, serialize(run));
            }
            catch (Exception e) { Warn("could not save: " + e.Message); return false; }

            Best = run;
            state = State.Ok;
            return true;
        }

        /// <summary>Delete the stored best. Does nothing while it is unknown.</summary>
        public void Clear()
        {
            if (Unknown) return;
            try { if (File.Exists(path)) File.Delete(path); }
            catch (Exception e) { Warn("could not delete: " + e.Message); }
            Best = null;
        }

        // keep the bad file; never replace an earlier copy
        void SetAside()
        {
            string copy = path + ".corrupt";
            for (int i = 1; File.Exists(copy); i++) copy = path + ".corrupt" + i;
            File.Copy(path, copy);
            Warn("kept the unreadable contents as " + Path.GetFileName(copy));
        }

        void Warn(string message)
        {
            if (warn != null) warn("pb.json: " + message);
        }
    }
}
