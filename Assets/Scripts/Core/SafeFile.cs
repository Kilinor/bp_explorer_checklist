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

        public static void WriteAllText(string path, string text)
        {
            string tmp = TempPath(path);
            byte[] bytes = new UTF8Encoding(false).GetBytes(text);
            using (var stream = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            if (File.Exists(path)) File.Replace(tmp, path, BackupPath(path));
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
