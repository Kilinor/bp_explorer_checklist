using System.Collections.Generic;
using NUnit.Framework;

namespace BPChecklist.Tests
{
    // Response shapes follow speedrun.com API v1 (trimmed to the fields that are read).
    public class SpeedrunComTests
    {
        const string Games = @"{""data"":[
            {""id"":""xyz11"",""names"":{""international"":""Blue Prince Category Extensions""},""abbreviation"":""blue_prince_ce""},
            {""id"":""k6qw8z6g"",""names"":{""international"":""Blue Prince""},""abbreviation"":""blue_prince""}],
            ""pagination"":{""offset"":0}}";

        const string Categories = @"{""data"":[
            {""id"":""lvl1"",""name"":""Explorer%"",""type"":""per-level""},
            {""id"":""cat100"",""name"":""Any%"",""type"":""per-game""},
            {""id"":""catExp"",""name"":""Explorer %"",""type"":""per-game""}]}";

        const string Variables = @"{""data"":[
            {""id"":""plat"",""name"":""Platform"",""is-subcategory"":false,""scope"":{""type"":""global""},
             ""values"":{""values"":{""pc"":{""label"":""PC""}},""default"":""pc""}},
            {""id"":""ver"",""name"":""Version"",""is-subcategory"":true,""scope"":{""type"":""full-game""},
             ""values"":{""values"":{""v10"":{""label"":""1.0""},""v11"":{""label"":""1.1+""}},""default"":""v11""}}]}";

        const string Leaderboard = @"{""data"":{""weblink"":""https://www.speedrun.com/blue_prince"",""runs"":[
            {""place"":1,""run"":{""id"":""r1"",""weblink"":""https://www.speedrun.com/run/r1"",
              ""players"":[{""rel"":""user"",""id"":""u1"",""uri"":""x""}],
              ""times"":{""primary"":""PT1H33M19S"",""primary_t"":5599,""realtime_t"":5599}}}],
            ""players"":{""data"":[{""id"":""u1"",""names"":{""international"":""Undeleven""}}]}}}";

        const string Pbs = @"{""data"":[
            {""place"":3,""run"":{""category"":""cat100"",""level"":null,""values"":{""ver"":""v11""},""times"":{""primary_t"":3000.5},""weblink"":""a""}},
            {""place"":9,""run"":{""category"":""catExp"",""level"":null,""values"":{""ver"":""v10""},""times"":{""primary_t"":9000},""weblink"":""b""}},
            {""place"":14,""run"":{""category"":""catExp"",""level"":null,""values"":{""ver"":""v11"",""plat"":""pc""},""times"":{""primary_t"":10248.25},""weblink"":""c""}}]}";

        [Test]
        public void MiniJson_Reads_Nested_Values()
        {
            var o = MiniJson.Parse(@"{""a"":[1,2.5,-3e2],""b"":{""c"":""x\""é\n""},""d"":true,""e"":null}");
            var a = MiniJson.Arr(o, "a");
            Assert.AreEqual(3, a.Count);
            Assert.AreEqual(-300.0, (double)a[2]);
            Assert.AreEqual("x\"é\n", MiniJson.Str(MiniJson.Obj(o, "b"), "c"));
            Assert.IsTrue(MiniJson.Bool(o, "d"));
            Assert.IsNull(MiniJson.Str(o, "e"));
            Assert.AreEqual(7.0, MiniJson.Num(o, "missing", 7));
        }

        [TestCase("[", "]")]
        [TestCase("{\"a\":", "}")]
        public void MiniJson_Limits_Nesting(string open, string close)
        {
            Assert.DoesNotThrow(() => MiniJson.Parse(Nest(open, close, 64)));
            Assert.Throws<System.FormatException>(() => MiniJson.Parse(Nest(open, close, 65)));
        }

        static string Nest(string open, string close, int depth)
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < depth; i++) sb.Append(open);
            sb.Append('1');
            for (int i = 0; i < depth; i++) sb.Append(close);
            return sb.ToString();
        }

        [Test]
        public void MiniJson_Nesting_Limit_Does_Not_Count_Siblings()
        {
            var list = (List<object>)MiniJson.Parse("[" + string.Join(",", System.Linq.Enumerable.Repeat("{\"a\":[]}", 100)) + "]");
            Assert.AreEqual(100, list.Count);
        }

        [Test]
        public void MiniJson_Rejects_Broken_Text()
        {
            Assert.Throws<System.FormatException>(() => MiniJson.Parse(@"{""a"":1"));
            Assert.Throws<System.FormatException>(() => MiniJson.Parse(@"<html>rate limited</html>"));
        }

        [Test]
        public void Picks_The_Game_By_Exact_Name()
        {
            Assert.AreEqual("k6qw8z6g", SpeedrunCom.PickGame(Games, "Blue Prince"));
            Assert.AreEqual("k6qw8z6g", SpeedrunCom.PickGame(Games, "blue_prince"));
            Assert.IsNull(SpeedrunCom.PickGame(Games, "Blue"));
        }

        [Test]
        public void Picks_The_Full_Game_Category_Ignoring_Spaces_And_Case()
        {
            string name;
            Assert.AreEqual("catExp", SpeedrunCom.PickCategory(Categories, "explorer%", out name));
            Assert.AreEqual("Explorer %", name);
            Assert.IsNull(SpeedrunCom.PickCategory(Categories, "Allowance%", out name));
        }

        [Test]
        public void Subcategories_Use_Defaults_Unless_Chosen()
        {
            string text;
            var def = SpeedrunCom.PickSubcategories(Variables, null, out text);
            Assert.AreEqual(1, def.Count);                 // Platform is not a subcategory
            Assert.AreEqual("v11", def["ver"]);
            Assert.AreEqual("1.1+", text);
            Assert.AreEqual("&var-ver=v11", SpeedrunCom.VarQuery(def));

            var chosen = SpeedrunCom.PickSubcategories(Variables, new List<string> { "version = 1.0" }, out text);
            Assert.AreEqual("v10", chosen["ver"]);
            Assert.AreEqual("1.0", text);
        }

        [Test]
        public void World_Record_Time_And_Player()
        {
            double t; string player, link;
            Assert.IsTrue(SpeedrunCom.ParseWorldRecord(Leaderboard, out t, out player, out link));
            Assert.AreEqual(5599.0, t);
            Assert.AreEqual("Undeleven", player);
            Assert.AreEqual("https://www.speedrun.com/run/r1", link);
        }

        [Test]
        public void World_Record_Guest_And_Empty_Board()
        {
            double t; string player, link;
            string guest = @"{""data"":{""runs"":[{""place"":1,""run"":{""players"":[{""rel"":""guest"",""name"":""Someone""}],""times"":{""primary_t"":6000}}}],""players"":{""data"":[]}}}";
            Assert.IsTrue(SpeedrunCom.ParseWorldRecord(guest, out t, out player, out link));
            Assert.AreEqual("Someone", player);
            Assert.IsFalse(SpeedrunCom.ParseWorldRecord(@"{""data"":{""runs"":[]}}", out t, out player, out link));
        }

        // #174: a very long name or label from the site is cut
        [Test]
        public void Names_From_The_Site_Are_Cut()
        {
            string longName = new string('x', 5000);
            double t;
            string player, link, name, display;
            SpeedrunCom.ParseWorldRecord(@"{""data"":{""runs"":[{""place"":1,""run"":{""times"":{""primary_t"":1},""players"":[{""rel"":""guest"",""name"":"""
                                         + longName + @"""}]}}]}}", out t, out player, out link);
            SpeedrunCom.PickCategory(@"{""data"":[{""id"":""c"",""name"":""Any" + new string('%', 5000) + @"""}]}", "any", out name);
            SpeedrunCom.PickSubcategories(@"{""data"":[{""id"":""v"",""is-subcategory"":true,""values"":{""values"":{""a"":{""label"":"""
                                          + longName + @"""}}}}]}", null, out display);
            foreach (string cut in new[] { player, name, display })
            {
                Assert.AreEqual(SpeedrunCom.MaxNameLength, cut.Length);
                StringAssert.EndsWith("\u2026", cut);
            }
        }

        [Test]
        public void Personal_Best_On_The_Same_Leaderboard_Only()
        {
            double t; int place; string link;
            var subs = new Dictionary<string, string> { { "ver", "v11" } };
            Assert.IsTrue(SpeedrunCom.ParsePersonalBest(Pbs, "catExp", subs, out t, out place, out link));
            Assert.AreEqual(10248.25, t);
            Assert.AreEqual(14, place);
            Assert.AreEqual("c", link);
            Assert.IsFalse(SpeedrunCom.ParsePersonalBest(Pbs, "nope", subs, out t, out place, out link));
        }

        [Test]
        public void Users_Match_Exactly()
        {
            string users = @"{""data"":[{""id"":""a1"",""names"":{""international"":""Kilinor2""}},{""id"":""b2"",""names"":{""international"":""Kilinor""}}]}";
            Assert.AreEqual("b2", SpeedrunCom.PickUser(users, "kilinor"));
            Assert.IsNull(SpeedrunCom.PickUser(@"{""data"":[]}", "kilinor"));
        }

        [Test]
        public void A_Single_Result_Must_Still_Match()
        {
            string users = @"{""data"":[{""id"":""a1"",""names"":{""international"":""Kilinor2""}}]}";
            Assert.IsNull(SpeedrunCom.PickUser(users, "kilinor"));
            Assert.AreEqual("a1", SpeedrunCom.PickUser(users, "KILINOR2"));

            string games = @"{""data"":[{""id"":""xyz11"",""names"":{""international"":""Blue Prince Category Extensions""},""abbreviation"":""blue_prince_ce""}]}";
            Assert.IsNull(SpeedrunCom.PickGame(games, "Blue Prince"));
            Assert.AreEqual("xyz11", SpeedrunCom.PickGame(games, "blue_prince_ce"));
        }

        [Test]
        public void A_Cache_From_Before_Exact_Matching_Is_Forgotten()
        {
            var old = new SrcResult
            {
                gameId = "g",
                userId = "u",
                wr = 5599,
                wrPlayer = "A",
                wrLink = "w",
                pb = 6000,
                pbPlace = 3,
                pbLink = "p",
                fetched = "2026-12-01 10:00"
            };
            SpeedrunCom.DropUnverified(old);
            Assert.IsNull(old.gameId);
            Assert.IsNull(old.userId);
            Assert.AreEqual(0.0, old.wr);             // may be another game's
            Assert.AreEqual("", old.wrPlayer);
            Assert.AreEqual("", old.wrLink);
            Assert.AreEqual(0.0, old.pb);             // may be another player's
            Assert.AreEqual(0, old.pbPlace);
            Assert.AreEqual("", old.pbLink);
            Assert.AreEqual("", old.fetched);         // nothing cached is left to date

            var current = new SrcResult { gameId = "g", userId = "u", wr = 5599, pb = 6000, exactMatch = true };
            SpeedrunCom.DropUnverified(current);
            Assert.AreEqual("g", current.gameId);
            Assert.AreEqual("u", current.userId);
            Assert.AreEqual(5599.0, current.wr);
            Assert.AreEqual(6000.0, current.pb);
        }

        static SrcResult CachedFor(string user)
        {
            return new SrcResult { forUser = user, userId = "u", wr = 5599, pb = 6000, pbPlace = 4, pbLink = "p", exactMatch = true };
        }

        [TestCase("NotThere")]
        [TestCase("")]
        public void A_Cache_For_Another_Name_Loses_Its_PB(string user)
        {
            var cached = CachedFor("Old");
            SpeedrunCom.DropOtherUser(cached, user);

            Assert.IsNull(cached.userId);
            Assert.AreEqual(0.0, cached.pb);
            Assert.AreEqual(0, cached.pbPlace);
            Assert.AreEqual("", cached.pbLink);
            Assert.AreEqual(5599.0, cached.wr);   // the world record is not the player's
        }

        [TestCase("Old")]
        [TestCase("oLD")]
        public void A_Cache_For_The_Same_Name_Is_Kept(string user)
        {
            var cached = CachedFor("Old");
            SpeedrunCom.DropOtherUser(cached, user);

            Assert.AreEqual("u", cached.userId);
            Assert.AreEqual(6000.0, cached.pb);
            Assert.AreEqual(4, cached.pbPlace);
            Assert.AreEqual("p", cached.pbLink);
        }

        [Test]
        public void A_Missing_User_Keeps_The_World_Record_In_The_Cache()
        {
            var r = new SrcResult { gameId = "g", categoryId = "c", userId = "old", wr = 5599, wrPlayer = "A", wrLink = "w", pb = 6000, pbPlace = 3, pbLink = "p" };
            SpeedrunCom.MarkUserNotFound(r, "2026-12-07 08:00");
            Assert.AreEqual(5599.0, r.wr);            // kept
            Assert.AreEqual("A", r.wrPlayer);
            Assert.AreEqual("g", r.gameId);
            Assert.IsNull(r.userId);                  // no user, no PB
            Assert.AreEqual(0.0, r.pb);
            Assert.AreEqual(0, r.pbPlace);
            Assert.AreEqual("", r.pbLink);
            Assert.AreEqual("2026-12-07 08:00", r.fetched);

            SpeedrunCom.DropUnverified(r);            // the next launch must not throw it away
            Assert.AreEqual("g", r.gameId);
            Assert.AreEqual(5599.0, r.wr);
            Assert.AreEqual("2026-12-07 08:00", r.fetched);
        }

        static SrcResult CachedBoard()
        {
            return new SrcResult
            {
                forGame = "Blue Prince",
                forCategory = "Explorer%",
                forSubcategories = "Ruleset=Glitchless|Version=1.0", // the ruleset comes first, then the settings file's own
                forUser = "Me",
                gameId = "g",
                categoryId = "c",
                categoryName = "Explorer%",
                varQuery = "&var-v=1",
                subcategoryText = "1.0",
                userId = "u",
                wr = 5599,
                wrPlayer = "A",
                wrLink = "w",
                pb = 6000,
                pbPlace = 4,
                pbLink = "p",
                fetched = "2026-12-07 10:00",
                exactMatch = true
            };
        }

        static SrcSettings Board(string game, string category, string subcategory)
        {
            var settings = new SrcSettings { user = "Me", game = game, category = category };
            settings.subcategories.Add(subcategory);
            return settings;
        }

        [TestCase("Other Game", "Explorer%", "Version=1.0")]
        [TestCase("Blue Prince", "Any%", "Version=1.0")]
        [TestCase("Blue Prince", "Explorer%", "Version=2.0")]
        public void A_Cache_For_Another_Board_Loses_Its_Ids_And_Times(string game, string category, string subcategory)
        {
            var cached = CachedBoard();
            SpeedrunCom.DropOtherBoard(cached, Board(game, category, subcategory));

            Assert.IsNull(cached.gameId);
            Assert.IsNull(cached.categoryId);
            Assert.IsNull(cached.categoryName);
            Assert.AreEqual("", cached.varQuery);
            Assert.AreEqual("", cached.subcategoryText);
            Assert.AreEqual(0.0, cached.wr);
            Assert.AreEqual("", cached.wrPlayer);
            Assert.AreEqual("", cached.wrLink);
            Assert.AreEqual(0.0, cached.pb);
            Assert.AreEqual(0, cached.pbPlace);
            Assert.AreEqual("", cached.pbLink);
            Assert.AreEqual("", cached.fetched);
            Assert.AreEqual("u", cached.userId);   // the player is the same
        }

        [TestCase("Blue Prince", "Explorer%", "Version=1.0")]
        [TestCase("blue prince", "EXPLORER%", "version=1.0")]
        public void A_Cache_For_The_Same_Board_Is_Kept(string game, string category, string subcategory)
        {
            var cached = CachedBoard();
            SpeedrunCom.DropOtherBoard(cached, Board(game, category, subcategory));

            Assert.AreEqual("g", cached.gameId);
            Assert.AreEqual("c", cached.categoryId);
            Assert.AreEqual(5599.0, cached.wr);
            Assert.AreEqual(6000.0, cached.pb);
            Assert.AreEqual("2026-12-07 10:00", cached.fetched);
        }

        [Test]
        public void Local_Run_Only_Wins_When_Faster()
        {
            bool local;
            Assert.AreEqual(10248.0, SpeedrunCom.EffectivePb(10300, 10248, out local)); Assert.IsFalse(local);
            Assert.AreEqual(10100.0, SpeedrunCom.EffectivePb(10100, 10248, out local)); Assert.IsTrue(local);
            Assert.AreEqual(10248.0, SpeedrunCom.EffectivePb(0, 10248, out local));     Assert.IsFalse(local);
            Assert.AreEqual(10100.0, SpeedrunCom.EffectivePb(10100, 0, out local));     Assert.IsTrue(local);
            Assert.AreEqual(0.0, SpeedrunCom.EffectivePb(0, 0, out local));
        }
    }
}
