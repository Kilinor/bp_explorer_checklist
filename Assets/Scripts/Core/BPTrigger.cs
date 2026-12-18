using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace BPChecklist
{
    /// <summary>
    /// Turns a trigger string from checklist.json into true/false using a save snapshot.
    ///
    ///   "event:Dovecote_Added"        a BPEvent name; resolved to a save field via aliases or name matching
    ///   "field:Room 46 Reached"       a raw save field: true, or an integer &gt;= 1
    ///   "field:Chess Power>=3"        a raw save field with a minimum value
    ///   "field:Reservoir Level<=6"    ... or a maximum
    ///   "field:MineCart&gt;0.34"        ... or a value to be above. With &gt;=, &lt;= or &gt; both the limit and the value may be decimals
    ///   "room:PLANETARIUM"            RoomRecords draft count &gt;= 1 (or "room:NAME>=2"); names ignore case/spacing
    ///   "room:A && room:B"            all parts must be true
    ///   "event:A || room:B"           one part is enough; "&&" binds tighter than "||"
    /// </summary>
    public static class BPTrigger
    {
        static readonly Regex SpecRe = new Regex(
            @"^\s*(event|field|room)\s*:\s*(.+?)\s*(?:(>=|<=|>)\s*(\d+(?:\.\d+)?))?\s*$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>
        /// BPEvent name -> trigger spec. Every field/room named here was checked against a real save file.
        /// Everything else falls back to name matching; add your own in event_aliases.json.
        /// </summary>
        public static readonly Dictionary<string, string> Aliases =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            // found floorplans
            { "Conservatory_Floorplan_Found",    "field:Conservatory Added" },
            { "Planetarium_Floorplan_Found",     "field:Planetarium Added" },
            { "Lost_and_Found_Floorplan_Found",  "field:Lost&Found Added" },
            { "Treasure_Trove_Floorplan_Found",  "field:Treasure Trove Added" },
            { "Throne_Room_Floorplan_Found",     "field:Throne Room Added" },
            { "Mechanarium_Floorplan_Found",     "field:Mechanarium Added" },
            { "Tunnel_Floorplan_Found",          "field:Tunnel Added" },
            { "Closed_Exhibit_Floorplan_Found",  "field:Closed Exhibit Added" },

            // Drafting Studio additions
            { "Dovecote_Added",   "field:Dovecote Added" },
            { "Kennel_Added",     "field:The Kennel Added" },
            { "Casino_Added",     "field:Casino Added" },
            { "Clocktower_Added", "field:Clock Tower Added" },
            { "Classroom_Added",  "field:Classroom Added" },
            { "Solarium_Added",   "field:Solarium Added" },
            { "Vestibule_Added",  "field:Vestibule Added" },
            { "Dormitory_Added",  "field:Dormitory Added" },

            // milestones
            { "Room_46_reached",  "field:Room 46 Reached" },
            { "Explorers_trophy", "field:Trophy Explorers" },

            // prerequisites
            { "Gas_Orchard",      "field:Gas Flame - Orchard" },
            { "Gas_Gemstone",     "field:Gas Flame - Gemstone" },
            { "Gas_Hovel",        "field:Gas Flame - Hovel" },
            { "Gas_Schoolhouse",  "field:Gas Flame - Schoolhouse" },
            { "Gemstone_Cavern_Unlocked",   "field:Gemstone Cavern Open" },
            { "Orchard_Unlocked",           "field:Apple Orchard Open" },
            { "Foundation_Elevator_Lowered","field:Foundation Elevator Down" },
            { "Foundation_Drafted",         "room:THE FOUNDATION" },

            // chess: "Chess Power" is the piece chosen now (1 pawn, 2 knight, 3 bishop, 4 rook, 5 queen, 6 king),
            // so each one has to match exactly
            { "Chess_Selection_Knight",     "field:Chess Power>=2 && field:Chess Power<=2" },
            { "Chess_Selection_King",       "field:Chess Power>=6 && field:Chess Power<=6" },

            // basement: the reservoir starts at 14 and counts as drained once it is set to 13 (or lower)
            { "Reservoir_Drained",          "field:Reservoir Level<=13" },

            // gates and rooms
            { "West_Path_Gate_Unlocked",    "field:West Gate Open" },
            { "Room_8_reached",             "room:ROOM 8" },

            // walls knocked down
            { "Basement_Wall_Knocked",      "field:BrickWall-Basement" },
            { "Secret_Garden_Knocked",      "field:BrickWall-SecretGarden" },
            { "Greenhouse_Knocked",         "field:BrickWall-GreenHouse" },
            { "Weight_Room_Knocked",        "field:BrickWall-WeightRoom" },
        };

        /// <summary>Returns a field/room spec for an event name, or null if nothing in the save matches.</summary>
        public static string ResolveEvent(string eventName, BPSnapshot snap)
        {
            string spec;
            if (Aliases.TryGetValue(eventName, out spec)) return spec;

            if (snap != null)
            {
                if (snap.fieldIndex == null) snap.fieldIndex = BuildIndex(snap.fields.Keys);
                string key;
                if (snap.fieldIndex.TryGetValue(Norm(eventName), out key)) return "field:" + key;
            }
            return null;
        }

        public static bool Evaluate(string trigger, BPSnapshot snap)
        {
            return Evaluate(trigger, snap, 0);
        }

        /// <summary>
        /// #169: the parts of a trigger ("event:A || room:B" has two) that hold in the save. What a read shows of a row is kept
        /// as this list, so the next read can tell a new fact from one it has seen before.
        /// </summary>
        public static List<string> TrueParts(string trigger, BPSnapshot snap)
        {
            var parts = new List<string>();
            if (snap == null || string.IsNullOrWhiteSpace(trigger)) return parts;
            foreach (string orPart in trigger.Split(new[] { "||" }, StringSplitOptions.RemoveEmptyEntries))
                foreach (string part in orPart.Split(new[] { "&&" }, StringSplitOptions.RemoveEmptyEntries))
                    if (Evaluate(part, snap, 0)) parts.Add(part.Trim());
            return parts;
        }

        /// <summary>True when <paramref name="now"/> has a part that <paramref name="known"/> lacks. With nothing known, nothing is new.</summary>
        public static bool HasNewPart(List<string> now, List<string> known)
        {
            if (now == null || known == null) return false;
            foreach (var part in now) if (!known.Contains(part)) return true;
            return false;
        }

        static bool Evaluate(string trigger, BPSnapshot snap, int depth)
        {
            if (snap == null || string.IsNullOrWhiteSpace(trigger) || depth > 2) return false;

            // "event:A || room:B" = one part is enough; split first, so a part may itself be an "&&" list
            if (trigger.Contains("||"))
            {
                foreach (string part in trigger.Split(new[] { "||" }, StringSplitOptions.RemoveEmptyEntries))
                    if (Evaluate(part, snap, depth)) return true;
                return false;
            }

            // "room:A && room:B" = every part must hold
            if (trigger.Contains("&&"))
            {
                foreach (string part in trigger.Split(new[] { "&&" }, StringSplitOptions.RemoveEmptyEntries))
                    if (!Evaluate(part, snap, depth)) return false;
                return true;
            }

            var m = SpecRe.Match(trigger);
            if (!m.Success) return false;

            string kind = m.Groups[1].Value.ToLowerInvariant();
            string key = m.Groups[2].Value;
            string op = m.Groups[3].Success ? m.Groups[3].Value : null; // null = no comparison written: at least 1
            double limit = 1;
            if (m.Groups[4].Success) double.TryParse(m.Groups[4].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out limit);

            switch (kind)
            {
                case "event":
                    string spec = ResolveEvent(key, snap);
                    return spec != null && Evaluate(spec, snap, depth + 1);

                case "room":
                    int count;
                    if (snap.rooms.TryGetValue(key, out count)) return Compare(count, op, limit);
                    // "Root Cellar" also matches "ROOT_CELLAR" / "RootCellar"
                    if (snap.roomIndex == null) snap.roomIndex = BuildIndex(snap.rooms.Keys);
                    string realRoom;
                    return snap.roomIndex.TryGetValue(Norm(key), out realRoom) && Compare(snap.rooms[realRoom], op, limit);

                default: // field
                    string raw;
                    return snap.fields.TryGetValue(key, out raw) && Truthy(raw, op, limit);
            }
        }

        static bool Compare(double value, string op, double limit)
        {
            if (op == ">") return value > limit;
            return op == "<=" ? value <= limit : value >= limit;
        }

        static bool Truthy(string raw, string op, double limit)
        {
            if (string.Equals(raw, "true", StringComparison.OrdinalIgnoreCase)) return Compare(1, op, limit);
            if (string.Equals(raw, "false", StringComparison.OrdinalIgnoreCase)) return Compare(0, op, limit) && op == "<=";
            if (op != null)
            {
                double d;
                return double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out d) && Compare(d, op, limit);
            }
            int n;
            return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && Compare(n, op, limit);
        }

        static Dictionary<string, string> BuildIndex(IEnumerable<string> keys)
        {
            var index = new Dictionary<string, string>();
            foreach (var k in keys)
            {
                string n = Norm(k);
                if (!index.ContainsKey(n)) index[n] = k;
            }
            return index;
        }

        static string Norm(string s)
        {
            var sb = new StringBuilder(s.Length);
            foreach (char c in s)
                if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
            return sb.ToString();
        }
    }
}
