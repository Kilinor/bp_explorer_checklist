using NUnit.Framework;

namespace BPChecklist.Tests
{
    public class BPTriggerTests
    {
        static BPSnapshot Snap()
        {
            return new BPSnapshot { slotKey = "BluePrint", slotFound = true };
        }

        [Test]
        public void Field_True_And_False()
        {
            var s = Snap();
            s.fields["Room 46 Reached"] = "true";
            s.fields["Casino Added"] = "false";
            Assert.IsTrue(BPTrigger.Evaluate("field:Room 46 Reached", s));
            Assert.IsFalse(BPTrigger.Evaluate("field:Casino Added", s));
        }

        [Test]
        public void Field_Keys_Are_Case_Insensitive()
        {
            var s = Snap();
            s.fields["Room 46 Reached"] = "true";
            Assert.IsTrue(BPTrigger.Evaluate("field:room 46 reached", s));
        }

        [Test]
        public void Field_Missing_Is_False()
        {
            Assert.IsFalse(BPTrigger.Evaluate("field:Nope", Snap()));
        }

        [Test]
        public void Field_Integer_Threshold()
        {
            var s = Snap();
            s.fields["Chess Power"] = "2";
            Assert.IsTrue(BPTrigger.Evaluate("field:Chess Power", s));          // default: >= 1
            Assert.IsTrue(BPTrigger.Evaluate("field:Chess Power>=2", s));
            Assert.IsFalse(BPTrigger.Evaluate("field:Chess Power>=3", s));
            Assert.IsTrue(BPTrigger.Evaluate("field:Chess Power >= 2", s));     // spaces allowed
        }

        [Test]
        public void Field_Zero_Is_False()
        {
            var s = Snap();
            s.fields["Chess Power"] = "0";
            Assert.IsFalse(BPTrigger.Evaluate("field:Chess Power", s));
        }

        [Test]
        public void Event_Uses_Alias()
        {
            var s = Snap();
            s.fields["The Kennel Added"] = "true";
            Assert.IsTrue(BPTrigger.Evaluate("event:Kennel_Added", s));
        }

        [Test]
        public void Event_Falls_Back_To_Name_Matching()
        {
            var s = Snap();
            s.fields["Boiler Solved"] = "true";
            Assert.IsTrue(BPTrigger.Evaluate("event:Boiler_Solved", s));
        }

        [Test]
        public void Event_Without_Matching_Field_Is_False()
        {
            Assert.IsFalse(BPTrigger.Evaluate("event:Boiler_Solved", Snap()));
            Assert.IsNull(BPTrigger.ResolveEvent("Boiler_Solved", Snap()));
        }

        [Test]
        public void Room_Exact_And_Threshold()
        {
            var s = Snap();
            s.rooms["TOMB"] = 2;
            Assert.IsTrue(BPTrigger.Evaluate("room:TOMB", s));
            Assert.IsTrue(BPTrigger.Evaluate("room:TOMB>=2", s));
            Assert.IsFalse(BPTrigger.Evaluate("room:TOMB>=3", s));
        }

        [Test]
        public void Room_Name_Matching_Ignores_Spacing_And_Case()
        {
            var s = Snap();
            s.rooms["ROOT CELLAR"] = 1;
            Assert.IsTrue(BPTrigger.Evaluate("room:Root Cellar", s));
            Assert.IsTrue(BPTrigger.Evaluate("room:rootcellar", s));
            Assert.IsFalse(BPTrigger.Evaluate("room:Hovel", s));
        }

        [Test]
        public void Room_With_Zero_Count_Is_False()
        {
            var s = Snap();
            s.rooms["HOVEL"] = 0;
            Assert.IsFalse(BPTrigger.Evaluate("room:Hovel", s));
        }

        [Test]
        public void Invalid_Input_Is_False()
        {
            var s = Snap();
            Assert.IsFalse(BPTrigger.Evaluate(null, s));
            Assert.IsFalse(BPTrigger.Evaluate("", s));
            Assert.IsFalse(BPTrigger.Evaluate("garbage", s));
            Assert.IsFalse(BPTrigger.Evaluate("field:X", null));
        }

        // ---- names taken from a real save file

        [Test]
        public void Prerequisite_Events_Resolve_To_Real_Field_Names()
        {
            var s = Snap();
            s.fields["Gas Flame - Orchard"] = "true";
            s.fields["Gemstone Cavern Open"] = "true";
            s.fields["Apple Orchard Open"] = "false";
            s.fields["Foundation Elevator Down"] = "true";
            s.fields["BrickWall-Basement"] = "true";

            Assert.IsTrue(BPTrigger.Evaluate("event:Gas_Orchard", s));
            Assert.IsFalse(BPTrigger.Evaluate("event:Gas_Hovel", s));          // field absent
            Assert.IsTrue(BPTrigger.Evaluate("event:Gemstone_Cavern_Unlocked", s));
            Assert.IsFalse(BPTrigger.Evaluate("event:Orchard_Unlocked", s));
            Assert.IsTrue(BPTrigger.Evaluate("event:Foundation_Elevator_Lowered", s));
            Assert.IsTrue(BPTrigger.Evaluate("event:Basement_Wall_Knocked", s));
        }

        [Test]
        public void Foundation_Drafted_Uses_The_Room_Records()
        {
            var s = Snap();
            s.rooms["THE FOUNDATION"] = 1;
            Assert.IsTrue(BPTrigger.Evaluate("event:Foundation_Drafted", s));
            s.rooms["THE FOUNDATION"] = 0;
            s.roomIndex = null;
            Assert.IsFalse(BPTrigger.Evaluate("event:Foundation_Drafted", s));
        }

        [Test]
        public void Outer_Rooms_Match_Their_Record_Names()
        {
            var s = Snap();
            s.rooms["TOOLSHED"] = 1;
            s.rooms["ROOT CELLAR"] = 2;
            s.rooms["BOMB SHELTER"] = 1;
            Assert.IsTrue(BPTrigger.Evaluate("room:Toolshed", s));
            Assert.IsTrue(BPTrigger.Evaluate("room:Root Cellar", s));
            Assert.IsTrue(BPTrigger.Evaluate("room:Bomb Shelter", s));
            Assert.IsFalse(BPTrigger.Evaluate("room:Shelter", s));              // the record is called BOMB SHELTER
        }

        [Test]
        public void Reservoir_Drained_Once_Level_Drops_From_14_To_13()
        {
            var s = Snap();
            s.fields["Reservoir Level"] = "14";                                   // starting level
            Assert.IsFalse(BPTrigger.Evaluate("event:Reservoir_Drained", s));
            s.fields["Reservoir Level"] = "13";
            Assert.IsTrue(BPTrigger.Evaluate("event:Reservoir_Drained", s));
            s.fields["Reservoir Level"] = "6";                                    // stays drained if it goes lower
            Assert.IsTrue(BPTrigger.Evaluate("event:Reservoir_Drained", s));
        }

        [Test]
        public void All_Parts_Of_An_And_Trigger_Must_Hold()
        {
            var s = Snap();
            s.rooms["TOOLSHED"] = 1;
            s.rooms["SHRINE"] = 1;
            const string both = "room:Toolshed && room:Shrine";
            Assert.IsTrue(BPTrigger.Evaluate(both, s));

            s.rooms["SHRINE"] = 0;
            Assert.IsFalse(BPTrigger.Evaluate(both, s));
            Assert.IsFalse(BPTrigger.Evaluate("room:Toolshed && room:Hovel", s));   // second room never visited
        }

        [TestCase(false, false, false, false)]
        [TestCase(true, false, false, true)]
        [TestCase(false, true, false, false)]
        [TestCase(false, false, true, false)]
        [TestCase(false, true, true, true)]
        public void An_Or_Trigger_Needs_One_Side_And_Binds_Looser_Than_And(bool added, bool shed, bool shrine, bool ticks)
        {
            var s = Snap();
            s.fields["Classroom Added"] = added ? "true" : "false";
            s.rooms["TOOLSHED"] = shed ? 1 : 0;
            s.rooms["SHRINE"] = shrine ? 1 : 0;

            Assert.AreEqual(ticks, BPTrigger.Evaluate("field:Classroom Added || room:Toolshed && room:Shrine", s));
            Assert.AreEqual(ticks, BPTrigger.Evaluate("room:Toolshed && room:Shrine || event:Classroom_Added", s));
        }

        [Test]
        public void West_Gate_And_Room_8_Resolve()
        {
            var s = Snap();
            s.fields["West Gate Open"] = "true";
            s.rooms["ROOM 8"] = 5;
            Assert.IsTrue(BPTrigger.Evaluate("event:West_Path_Gate_Unlocked", s));
            Assert.IsTrue(BPTrigger.Evaluate("event:Room_8_reached", s));
        }

        [Test]
        public void Chess_Selection_Matches_Only_The_Chosen_Piece()
        {
            for (int power = 0; power <= 6; power++)
            {
                var s = Snap();
                s.fields["Chess Power"] = power.ToString();
                Assert.AreEqual(power == 2, BPTrigger.Evaluate("event:Chess_Selection_Knight", s), "knight, power " + power);
                Assert.AreEqual(power == 6, BPTrigger.Evaluate("event:Chess_Selection_King", s), "king, power " + power);
            }
            Assert.IsFalse(BPTrigger.Evaluate("event:Chess_Selection_Knight", Snap()));   // field absent
            Assert.IsFalse(BPTrigger.Evaluate("event:Chess_Selection_King", Snap()));
        }

        [TestCase("0.5561134", true)]
        [TestCase("1E-05", true)]
        [TestCase("1", true)]
        [TestCase("true", true)]
        [TestCase("0", false)]
        [TestCase("-0.5", false)]
        [TestCase("false", false)]
        [TestCase("NaN", false)]
        [TestCase("", false)]
        public void Field_Above_Zero_Counts_Decimals(string raw, bool ticks)
        {
            var s = Snap();
            s.fields["MineCart"] = raw;
            Assert.AreEqual(ticks, BPTrigger.Evaluate("field:MineCart>0", s));
            Assert.AreEqual(ticks, BPTrigger.Evaluate("field:MineCart > 0", s));
        }

        // #118: the cart is pulled only above 0.34; slot 3 of the owner's save sat at 0.3325 with the cart still in place
        [TestCase("0", false)]
        [TestCase("0.3325113", false)]
        [TestCase("0.34", false)]
        [TestCase("0.3400001", true)]
        [TestCase("0.5561134", true)]
        [TestCase("1", true)]
        [TestCase("true", true)]
        [TestCase("false", false)]
        [TestCase("", false)]
        public void Field_Above_A_Decimal_Limit(string raw, bool ticks)
        {
            var s = Snap();
            s.fields["MineCart"] = raw;
            Assert.AreEqual(ticks, BPTrigger.Evaluate("field:MineCart>0.34", s));
            Assert.AreEqual(ticks, BPTrigger.Evaluate("field:MineCart > 0.34", s));
        }

        // #130: the cart is pulled from 0.45 up; the owner's save holds just over 0.5 once the doorway is clear
        [TestCase("0", false)]
        [TestCase("0.3325113", false)]
        [TestCase("0.34", false)]
        [TestCase("0.4499999", false)]
        [TestCase("0.45", true)]
        [TestCase("0.5116908", true)]
        [TestCase("0.5561134", true)]
        [TestCase("1", true)]
        [TestCase("true", true)]
        [TestCase("false", false)]
        [TestCase("NaN", false)]
        [TestCase("", false)]
        public void Field_At_Least_A_Decimal_Limit(string raw, bool ticks)
        {
            var s = Snap();
            s.fields["MineCart"] = raw;
            Assert.AreEqual(ticks, BPTrigger.Evaluate("field:MineCart>=0.45", s));
            Assert.AreEqual(ticks, BPTrigger.Evaluate("field:MineCart >= 0.45", s));
        }

        [TestCase("0", true)]
        [TestCase("0.4499999", true)]
        [TestCase("0.45", true)]
        [TestCase("false", true)]
        [TestCase("0.4500001", false)]
        [TestCase("0.5561134", false)]
        [TestCase("1", false)]
        [TestCase("true", false)]
        [TestCase("NaN", false)]
        [TestCase("", false)]
        public void Field_At_Most_A_Decimal_Limit(string raw, bool ticks)
        {
            var s = Snap();
            s.fields["MineCart"] = raw;
            Assert.AreEqual(ticks, BPTrigger.Evaluate("field:MineCart<=0.45", s));
            Assert.AreEqual(ticks, BPTrigger.Evaluate("field:MineCart <= 0.45", s));
        }

        [Test]
        public void A_Decimal_Limit_Reads_The_Same_In_Any_Culture()
        {
            var culture = System.Threading.Thread.CurrentThread.CurrentCulture;
            System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
            try
            {
                var s = Snap();
                s.fields["MineCart"] = "0.3325113";
                Assert.IsFalse(BPTrigger.Evaluate("field:MineCart>0.34", s));
                Assert.IsFalse(BPTrigger.Evaluate("field:MineCart>=0.45", s));
                Assert.IsTrue(BPTrigger.Evaluate("field:MineCart<=0.45", s));
                s.fields["MineCart"] = "0.5561134";
                Assert.IsTrue(BPTrigger.Evaluate("field:MineCart>0.34", s));
                Assert.IsTrue(BPTrigger.Evaluate("field:MineCart>=0.45", s));
                Assert.IsFalse(BPTrigger.Evaluate("field:MineCart<=0.45", s));
            }
            finally { System.Threading.Thread.CurrentThread.CurrentCulture = culture; }
        }

        [Test]
        public void A_Whole_Limit_Still_Works_Beside_A_Decimal_One()
        {
            var s = Snap();
            s.fields["MineCart"] = "0.5";
            s.fields["Chess Power"] = "3";
            Assert.IsTrue(BPTrigger.Evaluate("field:MineCart>0.34 && field:Chess Power>=3", s));
            Assert.IsFalse(BPTrigger.Evaluate("field:MineCart>0.6 || field:Chess Power>=4", s));
        }

        [Test]
        public void Above_Is_Strict()
        {
            var s = Snap();
            s.fields["Chess Power"] = "2";
            s.rooms["TOMB"] = 2;
            Assert.IsTrue(BPTrigger.Evaluate("field:Chess Power>1", s));
            Assert.IsFalse(BPTrigger.Evaluate("field:Chess Power>2", s));
            Assert.IsTrue(BPTrigger.Evaluate("room:TOMB>1", s));
            Assert.IsFalse(BPTrigger.Evaluate("room:TOMB>2", s));
        }

        // a decimal is read only where a comparison is written: a bare rule still needs a whole number
        [Test]
        public void A_Bare_Field_Rule_Does_Not_Read_Decimals()
        {
            var s = Snap();
            s.fields["MineCart"] = "1.5";
            Assert.IsFalse(BPTrigger.Evaluate("field:MineCart", s));
            Assert.IsTrue(BPTrigger.Evaluate("field:MineCart>=1", s));
            Assert.IsTrue(BPTrigger.Evaluate("field:MineCart<=2", s));
        }

        [Test]
        public void Field_Maximum_Operator()
        {
            var s = Snap();
            s.fields["Reservoir Level"] = "6";
            Assert.IsTrue(BPTrigger.Evaluate("field:Reservoir Level<=6", s));
            Assert.IsTrue(BPTrigger.Evaluate("field:Reservoir Level <= 10", s));
            Assert.IsFalse(BPTrigger.Evaluate("field:Reservoir Level<=5", s));
        }
    }
}
