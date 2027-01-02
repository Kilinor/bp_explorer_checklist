using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace BPChecklist
{
    /// <summary>
    /// Looks up the world record and your personal best for the category on speedrun.com, on start-up and then every
    /// refreshMinutes. The last result is cached, so the header still shows numbers when offline.
    /// Settings: speedrun_com.json in the data folder (user name also editable in Settings).
    /// </summary>
    public class SpeedrunComClient : MonoBehaviour
    {
        const string UserAgent = "bp-explorer-checklist/1.0";
        const int MaxReplyBytes = 4 * 1024 * 1024;

        public SrcSettings Settings { get; private set; }
        public SrcResult Result { get; private set; }
        public string Status { get; private set; }
        public bool Busy { get; private set; }

        /// <summary>Raised after every lookup, successful or not.</summary>
        public event Action Updated;

        /// <summary>Why speedrun_com.json was not loaded; null if it was.</summary>
        public string SettingsProblem { get { return settingsFile != null ? settingsFile.Problem : null; } }

        GuardedFile<SrcSettings> settingsFile;
        float nextRefresh;
        float lastStarted = -999f;
        string body, error;   // last request
        string lookupUser;    // the name the lookup in progress started with
        string lookupSub;     // the sub-category it started with
        string lookupCategory; // and the category

        bool NameChanged { get { return Settings.user != lookupUser || Settings.subCategory != lookupSub || Settings.runCategory != lookupCategory; } }

        static string SettingsPath { get { return Path.Combine(Application.persistentDataPath, "speedrun_com.json"); } }
        static string CachePath { get { return Path.Combine(Application.persistentDataPath, "speedrun_com_cache.json"); } }

        void Awake()
        {
            LoadSettings(SettingsPath);
            Result = Load<SrcResult>(CachePath) ?? new SrcResult();
            SpeedrunCom.DropUnverified(Result);
            SpeedrunCom.DropOtherUser(Result, Settings.user);
            SpeedrunCom.DropOtherBoard(Result, Settings);
            Status = Settings.enabled
                ? (string.IsNullOrEmpty(Result.fetched) ? "Not looked up yet" : "Cached from " + Result.fetched)
                : "Off";
            nextRefresh = 1f; // shortly after start-up
        }

        void Update()
        {
            if (!Settings.enabled || Busy || Time.unscaledTime < nextRefresh) return;
            StartCoroutine(Lookup());
        }

        /// <summary>Look up now (ignored within 10 s of the previous lookup, to go easy on the API).</summary>
        public void Refresh()
        {
            if (!Settings.enabled || Busy || Time.unscaledTime - lastStarted < 10f) return;
            StartCoroutine(Lookup());
        }

        public void SetEnabled(bool on)
        {
            Settings.enabled = on;
            SaveSettings();
            Status = on ? "Looking up shortly" : "Off";
            nextRefresh = Time.unscaledTime + 0.5f;
            if (Updated != null) Updated();
        }

        public void SetUser(string user)
        {
            user = (user ?? "").Trim();
            if (user == Settings.user) return;
            Settings.user = user;
            SaveSettings();
            Result.userId = null;
            Result.pb = 0; Result.pbPlace = 0; Result.pbLink = "";
            lastStarted = -999f;
            nextRefresh = Time.unscaledTime + 0.5f; // look up as soon as any lookup in progress is done
            if (Updated != null) Updated();
        }

        /// <summary>Switch to the Glitchless or NMG leaderboard: the other one's times are dropped, and it is looked up at once.</summary>
        public void SetSubCategory(string sub)
        {
            sub = RunCategory.NormalizeSub(sub);
            if (sub == Settings.subCategory) return;
            Settings.subCategory = sub;
            SaveSettings();
            SpeedrunCom.DropOtherBoard(Result, Settings);
            lastStarted = -999f;
            nextRefresh = Time.unscaledTime + 0.5f; // as soon as any lookup in progress is done
            if (Updated != null) Updated();
        }

        /// <summary>Switch between Explorer% and Jr Explorer: the other board's times are dropped, and it is looked up at once.</summary>
        public void SetCategory(string category)
        {
            category = RunCategory.NormalizeCategory(category);
            if (category == Settings.runCategory) return;
            Settings.runCategory = category;
            SaveSettings();
            SpeedrunCom.DropOtherBoard(Result, Settings);
            lastStarted = -999f;
            nextRefresh = Time.unscaledTime + 0.5f; // as soon as any lookup in progress is done
            if (Updated != null) Updated();
        }

        // ------------------------------------------------------------------ the lookup

        IEnumerator Lookup()
        {
            Busy = true;
            lookupUser = Settings.user;
            lookupSub = Settings.subCategory;
            lookupCategory = Settings.runCategory;
            lastStarted = Time.unscaledTime;
            float minutes = Mathf.Max(5f, Settings.refreshMinutes);
            nextRefresh = Time.unscaledTime + minutes * 60f;
            Status = "Looking up...";

            var r = Result;
            string game = Settings.EffectiveGame(), category = Settings.EffectiveCategory();
            var choices = Settings.EffectiveSubcategories();
            string subsKey = SpeedrunCom.SubcategoriesKey(choices);
            bool sameBoard = !string.IsNullOrEmpty(r.gameId) && !string.IsNullOrEmpty(r.categoryId)
                             && r.forGame == game && r.forCategory == category && r.forSubcategories == subsKey;
            Dictionary<string, string> subs = null;

            if (!sameBoard)
            {
                // game: by name, then by abbreviation
                yield return Get(SpeedrunCom.GamesUrl(game));
                string gameId = Parse(() => SpeedrunCom.PickGame(body, game));
                if (gameId == null && error == null)
                {
                    yield return Get(SpeedrunCom.GameByAbbreviationUrl(game));
                    gameId = Parse(() => SpeedrunCom.PickGame(body, game));
                }
                if (gameId == null) { Finish(error ?? "Game \"" + game + "\" not found"); yield break; }

                yield return Get(SpeedrunCom.CategoriesUrl(gameId));
                string catName = null;
                string catId = Parse(() => SpeedrunCom.PickCategory(body, category, out catName));
                if (catId == null) { Finish(error ?? "Category \"" + category + "\" not found"); yield break; }

                yield return Get(SpeedrunCom.VariablesUrl(catId));
                string subText = "";
                subs = Parse(() => SpeedrunCom.PickSubcategories(body, choices, out subText));
                if (subs == null) { Finish(error ?? "Could not read the subcategories"); yield break; }

                r.gameId = gameId;
                r.categoryId = catId;
                r.categoryName = catName ?? category;
                r.varQuery = SpeedrunCom.VarQuery(subs);
                r.subcategoryText = subText;
                r.forGame = game;
                r.forCategory = category;
                r.forSubcategories = subsKey;
                r.wr = 0; r.wrPlayer = ""; r.wrLink = "";
                r.pb = 0; r.pbPlace = 0; r.pbLink = "";
            }
            else subs = SubcategoriesFromQuery(r.varQuery);

            // world record
            yield return Get(SpeedrunCom.LeaderboardUrl(r.gameId, r.categoryId, r.varQuery));
            double wr = 0; string wrPlayer = "", wrLink = "";
            bool gotWr = Parse(() => SpeedrunCom.ParseWorldRecord(body, out wr, out wrPlayer, out wrLink));
            if (error != null || NameChanged) { Finish(error); yield break; }
            if (gotWr) { r.wr = wr; r.wrPlayer = wrPlayer; r.wrLink = wrLink; }
            else { r.wr = 0; r.wrPlayer = ""; r.wrLink = ""; }

            // personal best
            string pbNote = "";
            if (string.IsNullOrEmpty(Settings.user))
            {
                r.userId = null; r.pb = 0; r.pbPlace = 0; r.pbLink = "";
                pbNote = "  (enter your speedrun.com name for your PB)";
            }
            else
            {
                if (string.IsNullOrEmpty(r.userId) || r.forUser != Settings.user)
                {
                    yield return Get(SpeedrunCom.UserLookupUrl(Settings.user));
                    if (NameChanged) { Finish(error); yield break; }
                    string userId = Parse(() => SpeedrunCom.PickUser(body, Settings.user));
                    if (userId == null)
                    {
                        r.userId = null; r.pb = 0; r.pbPlace = 0; r.pbLink = "";
                        if (error == null)
                        {
                            // a real "no such user" (not a failed request): the world record just fetched is worth keeping
                            SpeedrunCom.MarkUserNotFound(r, DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
                            Save(CachePath, r);
                        }
                        Finish(error ?? "User \"" + Settings.user + "\" not found on speedrun.com");
                        yield break;
                    }
                    r.userId = userId;
                    r.forUser = Settings.user;
                }

                yield return Get(SpeedrunCom.PersonalBestsUrl(r.userId, r.gameId));
                double pb = 0; int place = 0; string pbLink = "";
                bool gotPb = Parse(() => SpeedrunCom.ParsePersonalBest(body, r.categoryId, subs, out pb, out place, out pbLink));
                if (error != null || NameChanged) { Finish(error); yield break; }
                r.pb = gotPb ? pb : 0;
                r.pbPlace = gotPb ? place : 0;
                r.pbLink = gotPb ? pbLink : "";
                if (!gotPb) pbNote = "  (no " + r.categoryName + " run on your profile yet)";
            }

            r.fetched = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            r.exactMatch = true;
            Save(CachePath, r);
            Finish("Updated " + DateTime.Now.ToString("HH:mm") + pbNote, true);
        }

        void Finish(string status, bool ok = false)
        {
            if (NameChanged)
            {
                // this outcome is for the old name: drop it and leave the retry SetUser scheduled
                Status = "Looking up shortly";
                Busy = false;
                if (Updated != null) Updated();
                return;
            }

            Status = ok ? status : status + (string.IsNullOrEmpty(Result.fetched) ? "" : "  (showing " + Result.fetched + ")");
            if (!ok) nextRefresh = Time.unscaledTime + 5f * 60f; // try again sooner after a failure
            Busy = false;
            if (Updated != null) Updated();
        }

        IEnumerator Get(string url)
        {
            body = null;
            error = null;
            var reply = new CappedDownload();
            using (var req = new UnityWebRequest(url, UnityWebRequest.kHttpVerbGET, reply, null))
            {
                req.timeout = 20;
                try { req.SetRequestHeader("User-Agent", UserAgent); } catch (Exception) { /* not allowed on some platforms */ }
                yield return req.SendWebRequest();
                if (reply.TooLarge) error = "speedrun.com: reply too large"; // first: the abort also fails the request
                else if (req.result == UnityWebRequest.Result.Success) body = reply.Text;
                else if (req.responseCode == 420 || req.responseCode == 429) error = "speedrun.com is rate limiting; will retry";
                else if (req.responseCode == 404) error = "Not found on speedrun.com (404)";
                else error = "speedrun.com: " + (req.error ?? "request failed") + (req.responseCode > 0 ? " (" + req.responseCode + ")" : "");
            }
        }

        // keeps the reply in memory, and stops the download once it is over MaxReplyBytes
        sealed class CappedDownload : DownloadHandlerScript
        {
            readonly MemoryStream received = new MemoryStream();

            public bool TooLarge { get; private set; }
            public string Text { get { return Encoding.UTF8.GetString(received.ToArray()); } }

            protected override bool ReceiveData(byte[] data, int dataLength)
            {
                if (received.Length + dataLength > MaxReplyBytes) TooLarge = true;
                else received.Write(data, 0, dataLength);
                return !TooLarge; // false aborts the request
            }
        }

        // runs a parse step on the last response; a bad response becomes `error` instead of an exception
        T Parse<T>(Func<T> parse)
        {
            if (error != null || body == null) return default(T);
            try { return parse(); }
            catch (Exception e) { error = "Unexpected reply from speedrun.com: " + e.Message; return default(T); }
        }

        static Dictionary<string, string> SubcategoriesFromQuery(string query)
        {
            var d = new Dictionary<string, string>();
            if (string.IsNullOrEmpty(query)) return d;
            foreach (string part in query.Split('&'))
            {
                if (!part.StartsWith("var-")) continue;
                int eq = part.IndexOf('=');
                if (eq > 4) d[part.Substring(4, eq - 4)] = part.Substring(eq + 1);
            }
            return d;
        }

        void LoadSettings(string path)
        {
            settingsFile = new GuardedFile<SrcSettings>(path, JsonUtility.FromJson<SrcSettings>,
                s => JsonUtility.ToJson(s, true), m => Debug.LogWarning("[BPChecklist] " + Path.GetFileName(path) + ": " + m));
            Settings = settingsFile.LoadOrCreate(new SrcSettings());
            if (Settings.subcategories == null) Settings.subcategories = new List<string>();
            Settings.subCategory = RunCategory.NormalizeSub(Settings.subCategory);
            Settings.runCategory = RunCategory.NormalizeCategory(Settings.runCategory);
        }

        void SaveSettings() { if (settingsFile != null) settingsFile.Write(Settings); }

        static T Load<T>(string path) where T : class
        {
            try { return File.Exists(path) ? JsonUtility.FromJson<T>(File.ReadAllText(path)) : null; }
            catch (Exception e) { Debug.LogWarning("[BPChecklist] " + Path.GetFileName(path) + ": " + e.Message); return null; }
        }

        static void Save(string path, object o)
        {
            try { SafeFile.WriteAllText(path, JsonUtility.ToJson(o, true)); }
            catch (Exception e) { Debug.LogWarning("[BPChecklist] Could not save " + Path.GetFileName(path) + ": " + e.Message); }
        }
    }
}
