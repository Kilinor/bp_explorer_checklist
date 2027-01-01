using System;
using System.Collections.Generic;
using System.Text;

namespace BPChecklist
{
    /// <summary>What to look up on speedrun.com. Kept in speedrun_com.json in the data folder.</summary>
    [Serializable]
    public class SrcSettings
    {
        public bool enabled = true;
        public string user = "";                 // your speedrun.com name (empty = only look up the world record)
        public string game = "Blue Prince";      // game name or abbreviation
        public string category = "Explorer%";
        // subcategory choices as "Variable=Value" (e.g. "Version=1.0"); any subcategory not listed uses the
        // leaderboard's default, as the site does
        public List<string> subcategories = new List<string>();
        public string subCategory = RunCategory.DefaultSub; // Explorer% ruleset: "Glitchless" or "NMG", chosen in Settings
        public string runCategory = RunCategory.DefaultCategory; // "Explorer%" or "Jr Explorer", chosen in Settings
        public float refreshMinutes = 30f;

        /// <summary>The game a lookup uses: the one above, or Jr Explorer's own.</summary>
        public string EffectiveGame() { return RunCategory.LookupGame(runCategory, game); }

        /// <summary>The category a lookup uses: the one above, or Jr Explorer.</summary>
        public string EffectiveCategory() { return RunCategory.LookupCategory(runCategory, category); }

        /// <summary>
        /// The subcategory choices a lookup uses: the chosen ruleset, then the others listed above. Jr Explorer has none
        /// (what is listed above belongs to the Explorer% board).
        /// </summary>
        public List<string> EffectiveSubcategories()
        {
            return RunCategory.HasSubCategory(runCategory) ? RunCategory.WithRuleset(subcategories, subCategory) : new List<string>();
        }
    }

    /// <summary>The last lookup, kept in speedrun_com_cache.json so the header has numbers offline.</summary>
    [Serializable]
    public class SrcResult
    {
        public string gameId, categoryId, categoryName, userId;
        public string varQuery = "";             // "&var-x=y..." for the chosen subcategories
        public string subcategoryText = "";      // "Version 1.0" for display
        public double wr;                        // seconds; 0 = none
        public string wrPlayer = "", wrLink = "";
        public double pb;                        // your best on that leaderboard; 0 = none
        public int pbPlace;
        public string pbLink = "";
        public string fetched = "";              // local time of the last successful lookup
        public string forUser = "", forGame = "", forCategory = "", forSubcategories = ""; // settings these ids were resolved for
        public bool exactMatch;                  // the game and user ids were matched by exact name
    }

    /// <summary>
    /// speedrun.com API v1: URLs and response parsing, kept apart from the web requests so it can be tested.
    /// Times are the leaderboard's primary time (real time for Blue Prince), in seconds.
    /// </summary>
    public static class SpeedrunCom
    {
        public const string Api = "https://www.speedrun.com/api/v1";
        public const int MaxNameLength = 40;     // names and labels from the site are cut to this; about what the header line fits

        static string Cap(string s)
        {
            return s == null || s.Length <= MaxNameLength ? s : s.Substring(0, MaxNameLength - 1) + "\u2026";
        }

        public static string GamesUrl(string game) { return Api + "/games?name=" + Uri.EscapeDataString(game) + "&max=50"; }
        public static string GameByAbbreviationUrl(string game) { return Api + "/games?abbreviation=" + Uri.EscapeDataString(game); }
        public static string CategoriesUrl(string gameId) { return Api + "/games/" + gameId + "/categories"; }
        public static string VariablesUrl(string categoryId) { return Api + "/categories/" + categoryId + "/variables"; }
        public static string UserLookupUrl(string name) { return Api + "/users?lookup=" + Uri.EscapeDataString(name); }

        public static string LeaderboardUrl(string gameId, string categoryId, string varQuery)
        {
            return Api + "/leaderboards/" + gameId + "/category/" + categoryId + "?top=1&embed=players" + (varQuery ?? "");
        }

        public static string PersonalBestsUrl(string userId, string gameId)
        {
            return Api + "/users/" + userId + "/personal-bests?game=" + gameId;
        }

        /// <summary>"Explorer%" and "explorer %" are the same category; only letters and digits count.</summary>
        public static string Normalize(string s)
        {
            if (s == null) return "";
            var sb = new StringBuilder();
            foreach (char c in s) if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
            return sb.ToString();
        }

        /// <summary>The game whose name or abbreviation matches (ignoring case, spaces and symbols).</summary>
        public static string PickGame(string json, string game)
        {
            var data = MiniJson.Arr(MiniJson.Parse(json), "data");
            if (data == null || data.Count == 0) return null;
            string want = Normalize(game);
            foreach (var g in data)
            {
                var names = MiniJson.Obj(g, "names");
                if (Normalize(MiniJson.Str(names, "international")) == want || Normalize(MiniJson.Str(g, "abbreviation")) == want)
                    return MiniJson.Str(g, "id");
            }
            return null;
        }

        /// <summary>The full-game category with this name (ignoring case, spaces and symbols).</summary>
        public static string PickCategory(string json, string category, out string name)
        {
            name = null;
            var data = MiniJson.Arr(MiniJson.Parse(json), "data");
            if (data == null) return null;
            string want = Normalize(category);
            foreach (var c in data)
            {
                if (MiniJson.Str(c, "type") == "per-level") continue;
                if (Normalize(MiniJson.Str(c, "name")) != want) continue;
                name = Cap(MiniJson.Str(c, "name"));
                return MiniJson.Str(c, "id");
            }
            return null;
        }

        /// <summary>
        /// The subcategory values that pick one leaderboard: for each subcategory variable, the value named in
        /// <paramref name="choices"/> ("Variable=Value") or else the variable's default.
        /// Returns variable id -> value id; <paramref name="display"/> gets "Label, Label".
        /// </summary>
        public static Dictionary<string, string> PickSubcategories(string json, IList<string> choices, out string display)
        {
            var chosen = new Dictionary<string, string>();
            var labels = new List<string>();
            var data = MiniJson.Arr(MiniJson.Parse(json), "data");
            if (data != null)
                foreach (var v in data)
                {
                    if (!MiniJson.Bool(v, "is-subcategory")) continue;
                    if (MiniJson.Str(MiniJson.Obj(v, "scope"), "type") == "single-level") continue;
                    string varId = MiniJson.Str(v, "id"), varName = MiniJson.Str(v, "name");
                    var valuesObj = MiniJson.Obj(v, "values");
                    var values = MiniJson.Obj(valuesObj, "values") ?? MiniJson.Obj(valuesObj, "choices");
                    if (varId == null || values == null || values.Count == 0) continue;

                    string pick = null;
                    string wanted = Wanted(choices, varName);
                    if (wanted != null)
                        foreach (var kv in values)
                            if (Normalize(Label(kv.Value)) == Normalize(wanted)) { pick = kv.Key; break; }
                    if (pick == null)
                    {
                        string def = MiniJson.Str(valuesObj, "default");
                        pick = def != null && values.ContainsKey(def) ? def : null;
                        if (pick == null) foreach (var kv in values) { pick = kv.Key; break; }
                    }
                    chosen[varId] = pick;
                    labels.Add(Label(values[pick]));
                }
            display = Cap(string.Join(", ", labels.ToArray()));
            return chosen;
        }

        static string Wanted(IList<string> choices, string varName)
        {
            if (choices == null) return null;
            foreach (string c in choices)
            {
                if (string.IsNullOrEmpty(c)) continue;
                int eq = c.IndexOf('=');
                if (eq <= 0) continue;
                if (Normalize(c.Substring(0, eq)) == Normalize(varName)) return c.Substring(eq + 1).Trim();
            }
            return null;
        }

        static string Label(object value)
        {
            return value is string ? (string)value : (MiniJson.Str(value, "label") ?? "");
        }

        public static string VarQuery(Dictionary<string, string> chosen)
        {
            var sb = new StringBuilder();
            foreach (var kv in chosen) sb.Append("&var-").Append(kv.Key).Append('=').Append(kv.Value);
            return sb.ToString();
        }

        /// <summary>First place on a leaderboard (top=1, embed=players): time, player name, run link.</summary>
        public static bool ParseWorldRecord(string json, out double seconds, out string player, out string link)
        {
            seconds = 0; player = ""; link = "";
            var data = MiniJson.Obj(MiniJson.Parse(json), "data");
            var runs = MiniJson.Arr(data, "runs");
            if (runs == null || runs.Count == 0) return false;

            object best = null;
            foreach (var r in runs)
                if (best == null || MiniJson.Num(r, "place", 9999) < MiniJson.Num(best, "place", 9999)) best = r;
            var run = MiniJson.Obj(best, "run");
            seconds = MiniJson.Num(MiniJson.Obj(run, "times"), "primary_t");
            link = MiniJson.Str(run, "weblink") ?? "";

            // players: users by id from the embedded list, guests by name
            var embedded = MiniJson.Arr(MiniJson.Obj(data, "players"), "data");
            var names = new List<string>();
            var players = MiniJson.Arr(run, "players");
            if (players != null)
                foreach (var p in players)
                {
                    string n = null;
                    if (MiniJson.Str(p, "rel") == "guest") n = MiniJson.Str(p, "name");
                    else if (embedded != null)
                    {
                        string id = MiniJson.Str(p, "id");
                        foreach (var e in embedded)
                            if (MiniJson.Str(e, "id") == id) { n = MiniJson.Str(MiniJson.Obj(e, "names"), "international"); break; }
                    }
                    if (!string.IsNullOrEmpty(n)) names.Add(n);
                }
            player = Cap(string.Join(" & ", names.ToArray()));
            return seconds > 0;
        }

        /// <summary>The user whose name matches exactly (ignoring case).</summary>
        public static string PickUser(string json, string name)
        {
            var data = MiniJson.Arr(MiniJson.Parse(json), "data");
            if (data == null || data.Count == 0) return null;
            foreach (var u in data)
                if (string.Equals(MiniJson.Str(MiniJson.Obj(u, "names"), "international"), name, StringComparison.OrdinalIgnoreCase))
                    return MiniJson.Str(u, "id");
            return null;
        }

        /// <summary>
        /// A cache written before names had to match exactly may hold another player's or game's ids and times:
        /// forget them all, so that nothing is shown until they are looked up again.
        /// </summary>
        public static void DropUnverified(SrcResult cached)
        {
            if (cached.exactMatch) return;
            cached.gameId = null;
            cached.userId = null;
            cached.wr = 0; cached.wrPlayer = ""; cached.wrLink = "";
            cached.pb = 0; cached.pbPlace = 0; cached.pbLink = "";
            cached.fetched = "";
        }

        /// <summary>
        /// The world record is in `r`, but speedrun.com has no user of that name: keep the record and the verified game ids
        /// for the cache, with no user or PB, so the header can still show the record after a restart without a connection.
        /// </summary>
        public static void MarkUserNotFound(SrcResult r, string fetched)
        {
            r.userId = null;
            r.pb = 0; r.pbPlace = 0; r.pbLink = "";
            r.fetched = fetched;
            r.exactMatch = true; // the game id was matched by exact name; without this the saved cache is dropped at the next launch
        }

        /// <summary>
        /// A cache saved under another name still holds that player's id and PB (the name was changed and the new one
        /// not looked up successfully): forget them. The world record stays. Case doesn't matter in names.
        /// </summary>
        public static void DropOtherUser(SrcResult cached, string user)
        {
            if (string.Equals(cached.forUser, user, StringComparison.OrdinalIgnoreCase)) return;
            cached.userId = null;
            cached.pb = 0; cached.pbPlace = 0; cached.pbLink = "";
        }

        /// <summary>The chosen subcategories as one string, as kept in SrcResult.forSubcategories.</summary>
        public static string SubcategoriesKey(IList<string> subcategories) { return string.Join("|", subcategories); }

        /// <summary>
        /// A cache saved for another game, category or subcategories (the settings file was edited) holds that board's
        /// ids and times: forget them, so none is shown or compared against before the new board has been looked up.
        /// The user id stays. Case doesn't matter in names.
        /// </summary>
        public static void DropOtherBoard(SrcResult cached, SrcSettings settings)
        {
            if (string.Equals(cached.forGame, settings.EffectiveGame(), StringComparison.OrdinalIgnoreCase)
                && string.Equals(cached.forCategory, settings.EffectiveCategory(), StringComparison.OrdinalIgnoreCase)
                && string.Equals(cached.forSubcategories, SubcategoriesKey(settings.EffectiveSubcategories()), StringComparison.OrdinalIgnoreCase))
                return;
            cached.gameId = null; cached.categoryId = null; cached.categoryName = null;
            cached.varQuery = ""; cached.subcategoryText = "";
            cached.wr = 0; cached.wrPlayer = ""; cached.wrLink = "";
            cached.pb = 0; cached.pbPlace = 0; cached.pbLink = "";
            cached.fetched = "";
        }

        /// <summary>The user's personal best on one leaderboard: category, full game, and the chosen subcategories.</summary>
        public static bool ParsePersonalBest(string json, string categoryId, Dictionary<string, string> subcategories,
                                             out double seconds, out int place, out string link)
        {
            seconds = 0; place = 0; link = "";
            var data = MiniJson.Arr(MiniJson.Parse(json), "data");
            if (data == null) return false;
            foreach (var entry in data)
            {
                var run = MiniJson.Obj(entry, "run");
                if (MiniJson.Str(run, "category") != categoryId) continue;
                if (MiniJson.Str(run, "level") != null) continue;
                var values = MiniJson.Obj(run, "values");
                bool match = true;
                if (subcategories != null)
                    foreach (var kv in subcategories)
                    {
                        object v;
                        if (values == null || !values.TryGetValue(kv.Key, out v) || (v as string) != kv.Value) { match = false; break; }
                    }
                if (!match) continue;

                double t = MiniJson.Num(MiniJson.Obj(run, "times"), "primary_t");
                if (t <= 0 || (seconds > 0 && t >= seconds)) continue;
                seconds = t;
                place = (int)MiniJson.Num(entry, "place");
                link = MiniJson.Str(run, "weblink") ?? "";
            }
            return seconds > 0;
        }

        /// <summary>
        /// The PB to show: the speedrun.com one, unless a run finished in this app is faster (or there's none online).
        /// Returns 0 when there's neither.
        /// </summary>
        public static double EffectivePb(double localPb, double onlinePb, out bool isLocal)
        {
            isLocal = localPb > 0 && (onlinePb <= 0 || localPb < onlinePb);
            return isLocal ? localPb : (onlinePb > 0 ? onlinePb : 0);
        }
    }
}
