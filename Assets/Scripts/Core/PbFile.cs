using System;

namespace BPChecklist
{
    /// <summary>
    /// pb.json on disk (see GuardedFile): atomic writes with a .bak, and a file that can't be loaded is never simply
    /// written over.
    /// </summary>
    public class PbFile
    {
        readonly GuardedFile<PersonalBest> file;
        readonly Action<string> warn;

        public PbFile(string path, Func<string, PersonalBest> parse, Func<PersonalBest, string> serialize,
                      Action<string> warn = null)
        {
            this.warn = warn;
            file = new GuardedFile<PersonalBest>(path,
                text => { var best = parse(text); return best != null && best.rta > 0 ? best : null; },
                serialize, Warn);
        }

        /// <summary>The stored best run; null if there is none, or if it is unknown.</summary>
        public PersonalBest Best { get { return Unknown ? null : file.Value; } }

        /// <summary>There is a pb.json but it could not be loaded, so the stored best is not known.</summary>
        public bool Unknown { get { return file.State == FileState.Unreadable || file.Lost; } }

        public void Load() { file.Load(); }

        /// <summary>
        /// Store a finished run if it beats the stored best. A failed load is retried first. Returns true if written.
        /// </summary>
        public bool Record(PersonalBest run)
        {
            if (Unknown) Load();
            if (file.State == FileState.Unreadable) { Warn("left untouched, this run was not stored as a PB"); return false; }
            if (Best != null && run.rta >= Best.rta) return false;
            return file.Write(run);
        }

        /// <summary>Delete the stored best and its backup. Does nothing while it is unknown.</summary>
        public void Clear()
        {
            if (!Unknown) file.Delete();
        }

        void Warn(string message)
        {
            if (warn != null) warn("pb.json: " + message);
        }
    }
}
