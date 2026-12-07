using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace BPChecklist
{
    /// <summary>One parsed read of the save file, for a single save slot.</summary>
    public sealed class BPSnapshot
    {
        public string slotKey;
        public bool slotFound;          // false when the slot is empty/deleted (e.g. right after starting a new run)
        public int day;
        public DateTime fileWriteUtc;   // last-write time of the save file that produced this snapshot
        public readonly List<string> slotsInFile = new List<string>();
        public readonly Dictionary<string, string> fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, int> rooms = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, List<string>> arrays = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

        // built lazily by BPTrigger: normalised name -> original key (so name matching isn't redone for every lookup)
        public Dictionary<string, string> fieldIndex;
        public Dictionary<string, string> roomIndex;
    }

    /// <summary>
    /// Reads Blue Prince's Easy Save 3 file (MtHollyBlueprint.es3).
    /// Format (as used by existing community trackers): first 16 bytes = salt/IV, rest = AES-128-CBC ciphertext,
    /// key = PBKDF2-HMAC-SHA1(password, salt, 100 iterations, 16 bytes). The plaintext is parsed with regexes
    /// because it is not strictly regular JSON-by-the-book to the trackers that came before this one.
    /// Approach based on AudioPixie's BPExplorerTracker / BAC0WL's explorer-tracker-addon.
    /// </summary>
    public static class BPSaveReader
    {
        public const string DefaultFileName = "MtHollyBlueprint.es3";

        // listed in RoomRecords next to the rooms, but it is not a room and can't be drafted
        const string PlaceholderRoom = "Slot Zero";

        // Steam release save password. Publicly documented and used by other community tools.
        // Override it in autotrack.json ("password") if the game ever changes it.
        public const string DefaultPassword =
            "D#vnrl%TI_9q0euFPIx+wKRuNx%Aja2-AtuH1jtMSk2k%H1jXjUPor08QaeQE=p5l=" +
            "LAIWaSYms-68SYVS0PPoWxgM1B8?8tirM+UGr=cp!5a3=B5tBsKYEUfqxN!H9DvRVkL" +
            "W?6cMeZWxgov%OOXmfl9zRiqWPsXq95lEc4yax7hqf5m_i5ssn-OGgLA8LJu2ETibBi7" +
            "DwLc-zQ4M9jRGIdV_izS_J_=3FA=rAo0HUiEr-HWYVnuK$OQUyaVMchXxf%EBo3A7Z-PXYm" +
            "$6PPG%fJfWzV7M$L5he#y5cb?kVR67IfGzG$UzBcLhNMDhQFwQSEX59ZG7hP32q?6Pgir" +
            "mvGTd-45+7ZKyG$FrDHoNw7ceUhrxYdzYSHd0yRz0T_RR_R5$GZda%DDfCUPHIaVlIhMq4FE" +
            "Ozo?GL7wyXr9XD7SD_QGpjZh&NDwycjnBeOy2mmFazlOV5eR7jsiwYDde9jCOH&cOxeTody" +
            "=iUEt|l7JCQ8IyX|0g3H&NO6DMveVqC9|OPkOZpO3DpM|||3LJ7PX40rZJXmLILu0UXU" +
            "9hpM5";

        const RegexOptions Opts = RegexOptions.Singleline | RegexOptions.CultureInvariant;

        // A slot: "BluePrint" : { ... "objs" : { <fields> }, "arrays" ...
        static readonly Regex SlotRe = new Regex(
            @"""(BluePrint\d*)"" :.*?""objs"" : \{(.*?)\},\s*""arrays""", Opts);
        // A field: "Some Key":{ "__type" : "System.Boolean" <rest holding the value> }
        static readonly Regex FieldRe = new Regex(
            @"""([^""]+)"":\{\s*""__type"" : ""([^""]+)""(.*?)\s*\}", Opts);
        static readonly Regex ArrayBlockRe = new Regex(@"""([^""]+)"":\[(.*?)\]", Opts);
        static readonly Regex ArrayValueRe = new Regex(@"""__type"" : ""([^""]+)""(.*?)\s*\}", Opts);
        // Accepts both `true` and `, "value" : true` style remainders.
        static readonly Regex ValueRe = new Regex(@"^[,\s]*(?:""value""\s*:\s*)?(.*)$", Opts);

        /// <summary>"BluePrint" = slot 1, "BluePrint2" = slot 2, ...; -1 if the key isn't a slot key.</summary>
        public static int SlotNumber(string key)
        {
            const string prefix = "BluePrint";
            if (key == null || !key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return -1;
            if (key.Length == prefix.Length) return 1;
            int n;
            return int.TryParse(key.Substring(prefix.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && n > 0 ? n : -1;
        }

        public static string FindSaveDirectory()
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string[] candidates =
            {
                Path.Combine(home, "AppData", "LocalLow", "Dogubomb", "BLUE PRINCE", "storage"),                 // Windows
                Path.Combine(home, "Library", "Application Support", "com.Dogubomb.BluePrince", "storage"),      // macOS
                Path.Combine(home, ".config", "unity3d", "Dogubomb", "BLUE PRINCE", "storage"),                  // Linux
            };
            foreach (var c in candidates)
                if (Directory.Exists(c)) return c;

            // Linux with the Windows game under Proton: the save is inside the game's prefix
            foreach (var c in ProtonSaveCandidates(home))
                if (Directory.Exists(c)) return c;
            return null;
        }

        public const string SteamAppId = "1569580";   // Blue Prince

        static IEnumerable<string> ProtonSaveCandidates(string home)
        {
            string[] steamRoots =
            {
                Path.Combine(home, ".steam", "steam"),
                Path.Combine(home, ".steam", "root"),
                Path.Combine(home, ".local", "share", "Steam"),
                Path.Combine(home, ".var", "app", "com.valvesoftware.Steam", ".local", "share", "Steam"),   // Flatpak
                Path.Combine(home, "snap", "steam", "common", ".local", "share", "Steam"),                  // Snap
            };

            var libraries = new List<string>();
            foreach (var root in steamRoots)
            {
                if (!Directory.Exists(root)) continue;
                libraries.Add(root);
                // other library folders: lines like  "path"   "/mnt/games/SteamLibrary"
                string vdf = Path.Combine(Path.Combine(root, "steamapps"), "libraryfolders.vdf");
                try
                {
                    if (File.Exists(vdf))
                        foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s*\"([^\"]+)\""))
                            libraries.Add(m.Groups[1].Value.Replace("\\\\", "\\"));
                }
                catch (Exception) { }
            }

            foreach (var lib in libraries)
                yield return Path.Combine(lib, "steamapps", "compatdata", SteamAppId, "pfx", "drive_c", "users", "steamuser",
                                          "AppData", "LocalLow", "Dogubomb", "BLUE PRINCE", "storage");
        }

        public static byte[] ReadAllShared(string path)
        {
            // The game may still hold the file open while writing.
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var ms = new MemoryStream())
            {
                fs.CopyTo(ms);
                return ms.ToArray();
            }
        }

        public static string Decrypt(byte[] raw, string password)
        {
            if (raw == null || raw.Length < 32) throw new InvalidDataException("Save file is empty or too small.");

            var salt = new byte[16];
            Buffer.BlockCopy(raw, 0, salt, 0, 16);

            byte[] key;
            using (var kdf = new Rfc2898DeriveBytes(password, salt, 100)) // SHA-1, UTF-8 password
                key = kdf.GetBytes(16);

            using (var aes = Aes.Create())
            {
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;
                aes.Key = key;
                aes.IV = salt;
                using (var dec = aes.CreateDecryptor())
                {
                    byte[] plain = dec.TransformFinalBlock(raw, 16, raw.Length - 16);
                    return Encoding.UTF8.GetString(plain);
                }
            }
        }

        public static BPSnapshot Parse(string plain, string slotKey, DateTime fileWriteUtc)
        {
            var snap = new BPSnapshot { slotKey = slotKey, fileWriteUtc = fileWriteUtc };

            foreach (Match sm in SlotRe.Matches(plain))
            {
                string key = sm.Groups[1].Value;
                snap.slotsInFile.Add(key);
                if (!string.Equals(key, slotKey, StringComparison.OrdinalIgnoreCase)) continue;

                snap.slotFound = true;
                foreach (Match fm in FieldRe.Matches(sm.Groups[2].Value))
                    snap.fields[fm.Groups[1].Value] = ExtractValue(fm.Groups[3].Value);
            }

            if (snap.slotFound) ParseArrays(plain, slotKey, snap);

            string dayText; int day;
            if (snap.fields.TryGetValue("DAY", out dayText) && TryInt(dayText, out day)) snap.day = day;
            return snap;
        }

        static void ParseArrays(string plain, string slotKey, BPSnapshot snap)
        {
            var slotRe = new Regex(
                Regex.Escape("\"" + slotKey + "\"") + @".*?""arrays""\s*:\s*\{(.*?)\},\s*""obj""", Opts);
            var m = slotRe.Match(plain);
            if (!m.Success) return;

            foreach (Match am in ArrayBlockRe.Matches(m.Groups[1].Value))
            {
                var list = new List<string>();
                string body = am.Groups[2].Value;
                var typed = ArrayValueRe.Matches(body);
                if (typed.Count > 0)
                {
                    foreach (Match vm in typed) list.Add(ExtractValue(vm.Groups[2].Value));
                }
                else if (body.Trim().Length > 0)
                {
                    foreach (var part in body.Split(',')) list.Add(ExtractValue(part)); // plain [1,2,3] style arrays
                }
                snap.arrays[am.Groups[1].Value] = list;
            }

            List<string> keys, values;
            if (snap.arrays.TryGetValue("RoomRecords Keys", out keys) && snap.arrays.TryGetValue("RoomRecords Values", out values))
            {
                int n = Math.Min(keys.Count, values.Count);
                for (int i = 0; i < n; i++)
                {
                    if (string.Equals(keys[i], PlaceholderRoom, StringComparison.OrdinalIgnoreCase)) continue;
                    int count;
                    snap.rooms[keys[i]] = TryInt(values[i], out count) ? count : 0;
                }
            }
        }

        static string ExtractValue(string rest)
        {
            rest = rest.Trim();
            var m = ValueRe.Match(rest);
            string v = m.Success ? m.Groups[1].Value : rest;
            v = v.Trim().TrimEnd(',').Trim();
            if (v.Length >= 2 && v[0] == '"' && v[v.Length - 1] == '"') v = v.Substring(1, v.Length - 2);
            return v;
        }

        static bool TryInt(string s, out int value)
        {
            return int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
        }
    }
}
