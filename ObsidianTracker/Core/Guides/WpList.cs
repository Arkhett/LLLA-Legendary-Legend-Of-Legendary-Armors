// Waypoint lists of a guide topic for the waypoint pop-up window.
using System;
using System.Collections.Generic;
using System.Linq;

namespace LLLA.Core
{
    /// <summary>One waypoint of a guide's pop-up: its code, its name, the map it leads to and every vendor it reaches.</summary>
    public class WpEntry
    {
        /// <summary>The waypoint chat code.</summary>
        public string Code;
        /// <summary>The waypoint name.</summary>
        public string Name;
        /// <summary>The map the waypoint leads to.</summary>
        public string Map;
        /// <summary>The vendors the waypoint reaches.</summary>
        public List<string> Npcs = new List<string>();
    }

    /// <summary>
    /// The waypoints of a guide topic for the "Pop up window with WP" window, daily ("Daily" tabs) or weekly (the other tabs),
    /// in guide order. A waypoint used by several vendors is one entry listing them all; entries with no code are left out.
    /// </summary>
    public static class WpList
    {
        /// <summary>The waypoint entries of <paramref name="topic"/>: those of the daily tabs when <paramref name="daily"/> is true, else the others.</summary>
        public static List<WpEntry> For(GuideTopic topic, bool daily)
        {
            var list = new List<WpEntry>();
            foreach (var tab in topic?.Tabs ?? new List<GuideTab>())
            {
                if ((tab.Title ?? "").IndexOf("Daily", StringComparison.OrdinalIgnoreCase) >= 0 != daily) continue;
                foreach (var s in tab.Sections)
                    foreach (var wp in s.Wps ?? new List<GuideWp>())
                    {
                        if (string.IsNullOrEmpty(wp.Code)) continue;
                        var e = list.FirstOrDefault(x => x.Code == wp.Code);
                        if (e == null) list.Add(e = new WpEntry { Code = wp.Code, Name = wp.Name, Map = MapOf(s) });
                        if (!string.IsNullOrEmpty(wp.Npc) && !e.Npcs.Contains(wp.Npc)) e.Npcs.Add(wp.Npc);
                    }
            }
            return list;
        }

        /// <summary>
        /// A short map name from a section title: "Amnytas (5 vendors)" -> "Amnytas"; "Wizard's Tower: Rend Scorchmaul" -> "Wizard's Tower"
        /// (the part after the colon is a vendor); "League Vendor (PvP)" -> "PvP" (the title is the vendor).
        /// </summary>
        public static string MapOf(GuideSection s)
        {
            var title = s.Title ?? "";
            var npcs = (s.Wps ?? new List<GuideWp>()).Select(w => w.Npc).Where(n => !string.IsNullOrEmpty(n)).ToList();
            var open = title.IndexOf(" (", StringComparison.Ordinal);
            var bare = open > 0 ? title.Substring(0, open) : title;
            var inner = open > 0 ? title.Substring(open + 2).TrimEnd(')') : "";
            if (npcs.Contains(bare) && inner != "") return inner;
            var colon = bare.IndexOf(": ", StringComparison.Ordinal);
            if (colon > 0 && npcs.Contains(bare.Substring(colon + 2))) return bare.Substring(0, colon);
            return bare;
        }
    }
}
