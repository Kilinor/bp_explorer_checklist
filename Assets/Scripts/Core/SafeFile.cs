using System.IO;
using System.Text;

namespace BPChecklist
{
    /// <summary>
    /// Writes that can't leave a half-written file behind: the text goes to a .tmp file, is flushed to disk and then
    /// replaces the target, whose previous version is kept as .bak.
    /// </summary>
    public static class SafeFile
    {
        public static string BackupPath(string path) { return path + ".bak"; }
        public static string TempPath(string path) { return path + ".tmp"; }

        /// <param name="keepBackup">False for files that are rewritten as a whole and not read back with a .bak (the previous version is then dropped).</param>
        public static void WriteAllText(string path, string text, bool keepBackup = true)
        {
            WriteAllBytes(path, new UTF8Encoding(false).GetBytes(text), keepBackup);
        }

        public static void WriteAllBytes(string path, byte[] bytes, bool keepBackup = true)
        {
            string tmp = TempPath(path);
            File.Delete(tmp);   // left by a crash, or a link put there: only the link goes, its target is not touched
            // CreateNew: a link put back in between makes the write fail instead of being followed
            using (var stream = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            if (File.Exists(path)) File.Replace(tmp, path, keepBackup ? BackupPath(path) : null);
            else File.Move(tmp, path);
        }

        /// <summary>Delete a file together with its backup, so that it can't come back from there.</summary>
        public static void Delete(string path)
        {
            File.Delete(BackupPath(path));   // first: stopping half way must not leave only the older version
            File.Delete(TempPath(path));
            File.Delete(path);
        }
    }
}
