using System;
using System.IO;

namespace BPChecklist
{
    /// <summary>
    /// Debug mode: a decrypted text copy of the save file for each in-game day (the game writes its save at the end of
    /// each day). One file per day and slot, named so they sort by date and day; a re-read of the same day replaces it.
    /// </summary>
    public static class SaveBackup
    {
        public const string DefaultFolderName = "save_backups";

        /// <summary>The working folder set in Settings, or "save_backups" in the app's data folder when it is empty.</summary>
        public static string Folder(string configured, string dataDir)
        {
            string dir = (configured ?? "").Trim().Trim('"').Trim();
            return dir.Length > 0 ? dir : Path.Combine(dataDir ?? "", DefaultFolderName);
        }

        /// <summary>"2026-12-15_BluePrint3_day007.txt": the save's local date, the slot and the in-game day.</summary>
        public static string FileName(DateTime saveWriteLocal, string slotKey, int day)
        {
            string slot = string.IsNullOrEmpty(slotKey) ? "slot" : slotKey;
            foreach (char c in Path.GetInvalidFileNameChars()) slot = slot.Replace(c, '_');
            return saveWriteLocal.ToString("yyyy-MM-dd") + "_" + slot + "_day" + Math.Max(0, day).ToString("000") + ".txt";
        }

        /// <summary>Writes the decrypted save text; returns the file's path. Throws on an I/O error.</summary>
        public static string Write(string folder, DateTime saveWriteLocal, string slotKey, int day, string decrypted)
        {
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, FileName(saveWriteLocal, slotKey, day));
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, decrypted ?? "");
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
            return path;
        }
    }
}
