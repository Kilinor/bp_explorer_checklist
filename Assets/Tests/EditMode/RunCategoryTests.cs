using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace BPChecklist.Tests
{
    // The Explorer% sub-category (#121): Glitchless (the default) or NMG.
    public class RunCategoryTests
    {
        // the Explorer% board's variables on speedrun.com (trimmed): "Ruleset", default Glitchless
        const string Variables = @"{""data"":[
            {""id"":""gnxq2d68"",""name"":""Day"",""is-subcategory"":false,""scope"":{""type"":""full-game""},
             ""values"":{""values"":{""lmozvwy1"":{""label"":""01""}},""default"":""lmozvwy1""}},
            {""id"":""ql6m3z78"",""name"":""Ruleset"",""is-subcategory"":true,""scope"":{""type"":""global""},
             ""values"":{""values"":{""10vy8kol"":{""label"":""NMG""},""qj7ork7q"":{""label"":""Glitchless""}},""default"":""qj7ork7q""}}]}";

        // ---- the setting

        [Test]
        public void Glitchless_Is_The_Default()
        {
            Assert.AreEqual("Glitchless", RunCategory.DefaultSub);
            Assert.AreEqual("Glitchless", new SrcSettings().subCategory);
        }

        [TestCase("NMG", "NMG")]
        [TestCase("nmg", "NMG")]
        [TestCase(" Nmg ", "NMG")]
        [TestCase("Glitchless", "Glitchless")]
        [TestCase("glitchless", "Glitchless")]
        [TestCase("", "Glitchless")]
        [TestCase(null, "Glitchless")]
        [TestCase("Glitched", "Glitchless")]
        public void A_Saved_Value_Is_Normalised(string saved, string expected)
        {
            Assert.AreEqual(expected, RunCategory.NormalizeSub(saved));
        }

        [Test]
        public void The_Choice_Round_Trips_Through_The_Settings_File()
        {
            var nmg = JsonUtility.FromJson<SrcSettings>(JsonUtility.ToJson(new SrcSettings { subCategory = RunCategory.Nmg }));
            Assert.AreEqual("NMG", nmg.subCategory);

            var glitchless = JsonUtility.FromJson<SrcSettings>(JsonUtility.ToJson(new SrcSettings()));
            Assert.AreEqual("Glitchless", glitchless.subCategory);
        }

        [Test]
        public void A_Settings_File_Without_The_Choice_Gets_The_Default()
        {
            var old = JsonUtility.FromJson<SrcSettings>(@"{""enabled"":true,""user"":""Me"",""game"":""Blue Prince"",""category"":""Explorer%""}");
            Assert.AreEqual("Glitchless", RunCategory.NormalizeSub(old.subCategory));
            Assert.AreEqual("Me", old.user);
        }

        [Test]
        public void An_Empty_Or_Unknown_Saved_Choice_Means_The_Default()
        {
            var empty = JsonUtility.FromJson<SrcSettings>(@"{""subCategory"":""""}");
            var unknown = JsonUtility.FromJson<SrcSettings>(@"{""subCategory"":""Speedy""}");
            Assert.AreEqual("Glitchless", RunCategory.NormalizeSub(empty.subCategory));
            Assert.AreEqual("Glitchless", RunCategory.NormalizeSub(unknown.subCategory));
        }

        // ---- the speedrun.com lookup

        [Test]
        public void The_Lookup_Uses_The_Ruleset_Leaderboard_That_Was_Chosen()
        {
            string text;
            var glitchless = SpeedrunCom.PickSubcategories(Variables, new SrcSettings().EffectiveSubcategories(), out text);
            Assert.AreEqual("&var-ql6m3z78=qj7ork7q", SpeedrunCom.VarQuery(glitchless));
            Assert.AreEqual("Glitchless", text);

            var nmg = SpeedrunCom.PickSubcategories(Variables, new SrcSettings { subCategory = "NMG" }.EffectiveSubcategories(), out text);
            Assert.AreEqual("&var-ql6m3z78=10vy8kol", SpeedrunCom.VarQuery(nmg));
            Assert.AreEqual("NMG", text);
        }

        [TestCase("NMG", "10vy8kol")]
        [TestCase("Glitchless", "qj7ork7q")]
        public void Each_Option_Builds_The_Right_World_Record_Url(string sub, string valueId)
        {
            string text;
            var chosen = SpeedrunCom.PickSubcategories(Variables, new SrcSettings { subCategory = sub }.EffectiveSubcategories(), out text);

            Assert.AreEqual("https://www.speedrun.com/api/v1/leaderboards/369w253d/category/7kjj6p3k?top=1&embed=players&var-ql6m3z78=" + valueId,
                            SpeedrunCom.LeaderboardUrl("369w253d", "7kjj6p3k", SpeedrunCom.VarQuery(chosen)));
        }

        // the user's runs on the Explorer% category: one per ruleset
        const string Pbs = @"{""data"":[
            {""place"":7,""run"":{""category"":""7kjj6p3k"",""level"":null,""values"":{""ql6m3z78"":""qj7ork7q""},""times"":{""primary_t"":5000},""weblink"":""glitchless""}},
            {""place"":2,""run"":{""category"":""7kjj6p3k"",""level"":null,""values"":{""ql6m3z78"":""10vy8kol""},""times"":{""primary_t"":4000},""weblink"":""nmg""}}]}";

        [TestCase("NMG", 4000.0, 2, "nmg")]
        [TestCase("Glitchless", 5000.0, 7, "glitchless")]
        public void Each_Option_Reads_The_Personal_Best_Of_Its_Own_Leaderboard(string sub, double seconds, int place, string link)
        {
            string text;
            var chosen = SpeedrunCom.PickSubcategories(Variables, new SrcSettings { subCategory = sub }.EffectiveSubcategories(), out text);

            double t; int p; string l;
            Assert.IsTrue(SpeedrunCom.ParsePersonalBest(Pbs, "7kjj6p3k", chosen, out t, out p, out l));
            Assert.AreEqual(seconds, t);
            Assert.AreEqual(place, p);
            Assert.AreEqual(link, l);
        }

        [Test]
        public void The_Chosen_Ruleset_Goes_First_And_Replaces_One_Written_In_The_Settings_File()
        {
            var settings = new SrcSettings { subCategory = "NMG" };
            settings.subcategories.Add("ruleset = Glitchless");
            settings.subcategories.Add("Version=1.0");

            CollectionAssert.AreEqual(new[] { "Ruleset=NMG", "Version=1.0" }, settings.EffectiveSubcategories());
            CollectionAssert.AreEqual(new[] { "ruleset = Glitchless", "Version=1.0" }, settings.subcategories); // the file's own list is not changed
        }

        static SrcResult CachedFor(SrcSettings settings)
        {
            return new SrcResult
            {
                forGame = settings.EffectiveGame(),
                forCategory = settings.EffectiveCategory(),
                forSubcategories = SpeedrunCom.SubcategoriesKey(settings.EffectiveSubcategories()),
                gameId = "g",
                categoryId = "c",
                varQuery = "&var-ql6m3z78=qj7ork7q",
                wr = 5599,
                wrPlayer = "A",
                pb = 6000,
                pbPlace = 4,
                fetched = "2026-12-09 10:00",
                exactMatch = true
            };
        }

        [Test]
        public void Switching_Sub_Category_Drops_The_Other_Boards_Times()
        {
            var cached = CachedFor(new SrcSettings());                      // looked up as Glitchless
            SpeedrunCom.DropOtherBoard(cached, new SrcSettings { subCategory = "NMG" });

            Assert.IsNull(cached.gameId);
            Assert.AreEqual(0.0, cached.wr);
            Assert.AreEqual(0.0, cached.pb);
            Assert.AreEqual("", cached.fetched);
        }

        [Test]
        public void The_Same_Sub_Category_Keeps_Its_Cache()
        {
            var nmg = new SrcSettings { subCategory = "NMG" };
            var cached = CachedFor(nmg);
            SpeedrunCom.DropOtherBoard(cached, nmg);

            Assert.AreEqual("g", cached.gameId);
            Assert.AreEqual(5599.0, cached.wr);
            Assert.AreEqual(6000.0, cached.pb);
        }

        // ---- the best run, kept per sub-category

        [Test]
        public void Each_Sub_Category_Has_Its_Own_Pb_File()
        {
            Assert.AreEqual("pb.json", RunCategory.PbFileName("Glitchless"));   // pb.json from before sub-categories stays the default's
            Assert.AreEqual("pb_nmg.json", RunCategory.PbFileName("NMG"));
            Assert.AreEqual("pb.json", RunCategory.PbFileName(null));
            Assert.AreEqual("pb.json", RunCategory.PbFileName("unknown"));
        }

        [Test]
        public void An_Nmg_Run_Never_Updates_The_Glitchless_Best_And_Vice_Versa()
        {
            string dir = Path.Combine(Path.GetTempPath(), "bp_cat_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                PbFile Open(string sub)
                {
                    var file = new PbFile(Path.Combine(dir, RunCategory.PbFileName(sub)),
                        t => t.Length == 0 ? null : new PersonalBest { rta = double.Parse(t, CultureInfo.InvariantCulture) },
                        b => b.rta.ToString(CultureInfo.InvariantCulture));
                    file.Load();
                    return file;
                }

                var glitchless = Open("Glitchless");
                Assert.IsTrue(glitchless.Record(new PersonalBest { rta = 5000 }));

                var nmg = Open("NMG");
                Assert.IsNull(nmg.Best);                                          // Glitchless' 5000 is not its best
                Assert.IsTrue(nmg.Record(new PersonalBest { rta = 6000 }));       // slower than Glitchless, still its first
                Assert.IsTrue(nmg.Record(new PersonalBest { rta = 4000 }));       // faster than Glitchless' best

                Assert.AreEqual(5000.0, Open("Glitchless").Best.rta);             // untouched by the NMG runs
                Assert.AreEqual(4000.0, Open("NMG").Best.rta);

                Assert.IsTrue(Open("Glitchless").Record(new PersonalBest { rta = 4500 }));          // beats 5000 here
                Assert.AreEqual(4500.0, Open("Glitchless").Best.rta);
                Assert.AreEqual(4000.0, Open("NMG").Best.rta);

                Open("NMG").Clear();                                              // clearing one leaves the other
                Assert.IsNull(Open("NMG").Best);
                Assert.AreEqual(4500.0, Open("Glitchless").Best.rta);
            }
            finally { Directory.Delete(dir, true); }
        }

        // ---- when it can be changed

        [Test]
        public void The_Category_Can_Be_Changed_Only_Before_A_Run_Has_Started()
        {
            Assert.IsTrue(RunCategory.CanChange(false, false, 0f));      // fresh, or after a Reset
            Assert.IsFalse(RunCategory.CanChange(true, false, 120f));    // running
            Assert.IsFalse(RunCategory.CanChange(false, false, 120f));   // paused
            Assert.IsFalse(RunCategory.CanChange(false, true, 5000f));   // finished: Reset first
        }

        // ---- Jr Explorer (#122)

        static ChecklistDefinition DefaultChecklist()
        {
            return JsonUtility.FromJson<ChecklistDefinition>(File.ReadAllText(Path.Combine(Application.dataPath, "Resources/default_checklist.json")));
        }

        static List<string> Titles(ChecklistDefinition def)
        {
            var titles = new List<string>();
            foreach (var sec in def.sections) titles.Add(sec.title);
            return titles;
        }

        [Test]
        public void Explorer_Percent_Is_The_Default_Category()
        {
            Assert.AreEqual("Explorer%", RunCategory.DefaultCategory);
            Assert.AreEqual("Explorer%", new SrcSettings().runCategory);
            CollectionAssert.AreEqual(new[] { "Explorer%", "Jr Explorer" }, RunCategory.Categories);
        }

        [TestCase("Jr Explorer", "Jr Explorer")]
        [TestCase("jr explorer", "Jr Explorer")]
        [TestCase("Jr. Explorer", "Jr Explorer")]
        [TestCase("Explorer%", "Explorer%")]
        [TestCase("explorer", "Explorer%")]
        [TestCase("", "Explorer%")]
        [TestCase(null, "Explorer%")]
        [TestCase("Speedy", "Explorer%")]
        public void A_Saved_Category_Is_Normalised(string saved, string expected)
        {
            Assert.AreEqual(expected, RunCategory.NormalizeCategory(saved));
        }

        [Test]
        public void The_Category_Round_Trips_Through_The_Settings_File_And_Old_Files_Get_Explorer_Percent()
        {
            var jr = JsonUtility.FromJson<SrcSettings>(JsonUtility.ToJson(new SrcSettings { runCategory = RunCategory.JrExplorer }));
            Assert.AreEqual("Jr Explorer", jr.runCategory);

            var old = JsonUtility.FromJson<SrcSettings>(@"{""enabled"":true,""user"":""Me"",""subCategory"":""NMG""}");
            Assert.AreEqual("Explorer%", RunCategory.NormalizeCategory(old.runCategory));
            Assert.AreEqual("NMG", old.subCategory);          // switching away and back keeps the sub-category
        }

        [Test]
        public void Switching_Category_Keeps_The_Chosen_Sub_Category()
        {
            var settings = new SrcSettings { subCategory = "NMG", runCategory = "Jr Explorer" };
            settings.runCategory = "Explorer%";
            Assert.AreEqual("NMG", settings.subCategory);
            CollectionAssert.AreEqual(new[] { "Ruleset=NMG" }, settings.EffectiveSubcategories());
        }

        [Test]
        public void Explorer_Percent_Looks_Up_The_Configured_Board_As_Before()
        {
            var settings = new SrcSettings();
            Assert.AreEqual("Blue Prince", settings.EffectiveGame());
            Assert.AreEqual("Explorer%", settings.EffectiveCategory());
            CollectionAssert.AreEqual(new[] { "Ruleset=Glitchless" }, settings.EffectiveSubcategories());
        }

        [Test]
        public void Jr_Explorer_Looks_Up_The_Category_Extensions_Game_With_No_Subcategories()
        {
            var settings = new SrcSettings { runCategory = "Jr Explorer", subCategory = "NMG" };
            settings.subcategories.Add("Version=1.0");

            Assert.AreEqual("Blue Prince Category Extensions", settings.EffectiveGame());
            Assert.AreEqual("Jr Explorer", settings.EffectiveCategory());
            Assert.IsEmpty(settings.EffectiveSubcategories());
            Assert.AreEqual("", SpeedrunCom.VarQuery(new Dictionary<string, string>()));
        }

        [Test]
        public void Jr_Explorer_Is_Found_On_The_Extensions_Game_By_Name()
        {
            const string categories = @"{""data"":[
                {""id"":""xk9ovgvk"",""name"":""Jr. Explorer"",""type"":""per-game"",""miscellaneous"":false}]}";
            string name;
            Assert.AreEqual("xk9ovgvk", SpeedrunCom.PickCategory(categories, new SrcSettings { runCategory = "Jr Explorer" }.EffectiveCategory(), out name));
            Assert.AreEqual("Jr. Explorer", name);

            Assert.AreEqual("https://www.speedrun.com/api/v1/leaderboards/369yp981/category/xk9ovgvk?top=1&embed=players",
                            SpeedrunCom.LeaderboardUrl("369yp981", "xk9ovgvk", ""));
        }

        [Test]
        public void Switching_Category_Drops_The_Other_Boards_Times()
        {
            var cached = CachedFor(new SrcSettings());                                   // looked up as Explorer%
            SpeedrunCom.DropOtherBoard(cached, new SrcSettings { runCategory = "Jr Explorer" });

            Assert.IsNull(cached.gameId);
            Assert.AreEqual(0.0, cached.wr);
            Assert.AreEqual(0.0, cached.pb);

            var jr = new SrcSettings { runCategory = "Jr Explorer" };
            var cachedJr = CachedFor(jr);
            SpeedrunCom.DropOtherBoard(cachedJr, jr);                                     // same board: kept
            Assert.AreEqual("g", cachedJr.gameId);
            SpeedrunCom.DropOtherBoard(cachedJr, new SrcSettings());                      // and back
            Assert.IsNull(cachedJr.gameId);
        }

        [Test]
        public void Jr_Explorer_Keeps_Its_Own_Best_Run_Whatever_The_Sub_Category()
        {
            Assert.AreEqual("pb_jr_explorer.json", RunCategory.PbFileName("Jr Explorer", "Glitchless"));
            Assert.AreEqual("pb_jr_explorer.json", RunCategory.PbFileName("Jr Explorer", "NMG"));
            Assert.AreEqual("pb.json", RunCategory.PbFileName("Explorer%", "Glitchless"));
            Assert.AreEqual("pb_nmg.json", RunCategory.PbFileName("Explorer%", "NMG"));
            Assert.AreEqual("pb.json", RunCategory.PbFileName(null, null));
        }

        [Test]
        public void Jr_Explorer_Hides_Unlocks_With_The_Studio_Additions_And_The_Floorplans()
        {
            var def = DefaultChecklist();
            var jr = RunCategory.VisibleSections(def, "Jr Explorer");

            CollectionAssert.AreEqual(new[] { "Before the run", "Tasks", "Rooms", "Finish" }, Titles(jr));
            foreach (var sec in jr.sections)
                foreach (var item in sec.items)
                {
                    StringAssert.DoesNotStartWith("fp_", item.id);   // Floorplans
                    StringAssert.DoesNotStartWith("add_", item.id);  // Studio additions
                }
        }

        static List<string> Ids(ChecklistDefinition def)
        {
            var ids = new List<string>();
            foreach (var sec in def.sections)
                foreach (var item in sec.items) ids.Add(item.id);
            return ids;
        }

        static readonly string[] JrHiddenRows =
        {
            "req_perm_grotto", "req_redbox", "req_chip_bridge", "req_chip_vase", "rooms_black", "fin_trophy",
            "info_monk_studio"
        };

        [Test]
        public void Jr_Explorer_Hides_Those_Seven_Rows_And_No_Others_Outside_Unlocks()
        {
            var def = DefaultChecklist();
            var expected = Ids(def);
            expected.RemoveAll(id => id.StartsWith("fp_") || id.StartsWith("add_"));
            foreach (string id in JrHiddenRows) Assert.IsTrue(expected.Remove(id), id + " is in the default checklist");

            CollectionAssert.AreEqual(expected, Ids(RunCategory.VisibleSections(def, "Jr Explorer")));
        }

        [Test]
        public void Explorer_Percent_Shows_Every_Row_And_Jr_Explorer_Does_Not_Edit_The_Definition()
        {
            var def = DefaultChecklist();
            var all = Ids(def);

            RunCategory.VisibleSections(def, "Jr Explorer");

            CollectionAssert.AreEqual(all, Ids(def));
            CollectionAssert.AreEqual(all, Ids(RunCategory.VisibleSections(def, "Explorer%")));
            foreach (string id in JrHiddenRows) Assert.IsFalse(RunCategory.HidesItem("Explorer%", id), id);
        }

        static ChecklistItem StopRow(ChecklistDefinition def)
        {
            foreach (var sec in def.sections)
                foreach (var item in sec.items)
                    if (item.id == "fin_stop") return item;
            return null;
        }

        [Test]
        public void Jr_Explorer_Stop_Timer_Note_Says_To_Finish_By_Hand()
        {
            var def = DefaultChecklist();
            var original = StopRow(def).note;
            StringAssert.Contains("Stops itself", original);                              // the Explorer% note, as it was

            var note = StopRow(RunCategory.VisibleSections(def, "Jr Explorer")).note;

            StringAssert.DoesNotContain("Stops itself", note);
            StringAssert.Contains("by hand", note);
            StringAssert.Contains("tap this twice", note);
        }

        [Test]
        public void Explorer_Percent_Keeps_The_Stop_Timer_Note_And_The_Definition_Is_Not_Changed()
        {
            var def = DefaultChecklist();
            var original = StopRow(def).note;

            Assert.AreEqual(original, StopRow(RunCategory.VisibleSections(def, "Explorer%")).note);
            RunCategory.VisibleSections(def, "Jr Explorer");
            Assert.AreEqual(original, StopRow(def).note);                                 // the row itself was not edited
            Assert.AreEqual(original, StopRow(RunCategory.VisibleSections(def, "Explorer%")).note);
        }

        [Test]
        public void Jr_Explorer_Stop_Timer_Row_Keeps_Everything_But_The_Note()
        {
            var def = DefaultChecklist();
            var before = StopRow(def);
            var after = StopRow(RunCategory.VisibleSections(def, "Jr Explorer"));

            Assert.AreEqual(before.id, after.id);
            Assert.AreEqual(before.text, after.text);
            Assert.AreEqual(before.trigger, after.trigger);
        }

        [Test]
        public void Explorer_Percent_And_Switching_Back_Show_Every_Section()
        {
            var def = DefaultChecklist();
            var all = Titles(def);

            CollectionAssert.AreEqual(all, Titles(RunCategory.VisibleSections(def, "Explorer%")));
            RunCategory.VisibleSections(def, "Jr Explorer");
            CollectionAssert.AreEqual(all, Titles(def));                                  // the definition itself is not cut
            CollectionAssert.Contains(Titles(RunCategory.VisibleSections(def, "Explorer%")), "Unlocks");
        }

        [Test]
        public void Sections_Are_Hidden_By_Title_Whatever_The_Case_Or_Padding()
        {
            Assert.IsTrue(RunCategory.HidesSection("Jr Explorer", " unlocks "));
            Assert.IsTrue(RunCategory.HidesSection("Jr Explorer", "Studio additions"));
            Assert.IsTrue(RunCategory.HidesSection("Jr Explorer", "Floorplans"));
            Assert.IsFalse(RunCategory.HidesSection("Jr Explorer", "Tasks"));
            Assert.IsFalse(RunCategory.HidesSection("Jr Explorer", "Finish"));
            Assert.IsFalse(RunCategory.HidesSection("Explorer%", "Unlocks"));
            Assert.IsFalse(RunCategory.HidesSection("Jr Explorer", null));
        }

        [Test]
        public void The_Stop_Watcher_Is_Allowed_Only_In_Explorer_Percent()
        {
            Assert.IsTrue(RunCategory.AutoStopAllowed("Explorer%"));
            Assert.IsTrue(RunCategory.AutoStopAllowed(null));
            Assert.IsFalse(RunCategory.AutoStopAllowed("Jr Explorer"));
        }

        [Test]
        public void The_Category_Is_Shown_With_Its_Sub_Category_Only_In_Explorer_Percent()
        {
            Assert.AreEqual("Explorer% (Glitchless)", RunCategory.Describe("Explorer%", null));
            Assert.AreEqual("Explorer% (NMG)", RunCategory.Describe("Explorer%", "NMG"));
            Assert.AreEqual("Jr Explorer", RunCategory.Describe("Jr Explorer", "NMG"));
        }
    }
}
