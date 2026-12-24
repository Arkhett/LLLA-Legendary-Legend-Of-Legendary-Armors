// What the HUD strip tracks besides the timed tasks: the set's overall progress, one piece and chosen materials.
// The Settings tab edits the choice; the module appends these lines to the strip once a second.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace LLLA.Core
{
    /// <summary>The HUD strip's extra lines and the saved list of tracked materials per armor set.</summary>
    public static class StripTrack
    {
        /// <summary>Most materials the strip can track per set.</summary>
        public const int MaxItems = 8;

        /// <summary>
        /// The extra strip lines, in this order: overall progress (when <paramref name="progress"/>), the piece of slot
        /// <paramref name="slot"/> ("" = none) and one line per material key in <paramref name="keys"/>. Unknown slots and keys are skipped.
        /// </summary>
        public static List<string> Lines(TrackerModel M, IList<PieceRow> pieces, bool progress, string slot, IEnumerable<string> keys)
        {
            var lines = new List<string>();
            if (M == null || pieces == null) return lines;
            if (progress) lines.Add(M.Req.Set.Label + " " + Pct(History.SetProgress(pieces)));
            var p = string.IsNullOrEmpty(slot) ? null : pieces.FirstOrDefault(r => r.Piece.Slot == slot);
            if (p != null)
                lines.Add(Words.Slot(p.Piece.Slot) + " " + (p.Crafted ? Loc.T("striptrack.crafted") : p.Omitted ? Loc.T("striptrack.omitted") : Loc.F("striptrack.parts", Pct(Math.Min(1, p.Pct)), p.PartsDone, p.Parts.Count)));
            foreach (var k in keys ?? Enumerable.Empty<string>())
                if (M.ByKey.TryGetValue(k, out var m))
                    lines.Add(m.Name + " " + m.Got.ToString("N0", CultureInfo.InvariantCulture)
                        + (m.Full > 0 ? " / " + m.Full.ToString("N0", CultureInfo.InvariantCulture) + (m.Got >= m.Full ? Loc.T("striptrack.done") : "") : ""));
            return lines;
        }

        /// <summary>A share as a whole percent, e.g. "42%".</summary>
        private static string Pct(double x) => ((int)Math.Floor(x * 100)).ToString(CultureInfo.InvariantCulture) + "%";

        /// <summary>The tracked material keys of set <paramref name="setId"/> in the saved value "set:key,key;set:key".</summary>
        public static List<string> Keys(string saved, string setId)
        {
            foreach (var part in (saved ?? "").Split(';'))
            {
                var i = part.IndexOf(':');
                if (i > 0 && part.Substring(0, i) == setId)
                    return part.Substring(i + 1).Split(',').Where(k => k != "").Distinct().ToList();
            }
            return new List<string>();
        }

        /// <summary>The saved value with set <paramref name="setId"/>'s keys replaced by <paramref name="keys"/>; other sets keep theirs.</summary>
        public static string WithKeys(string saved, string setId, IEnumerable<string> keys)
        {
            var parts = (saved ?? "").Split(';').Where(p => p != "" && !p.StartsWith(setId + ":", StringComparison.Ordinal)).ToList();
            var list = keys.Where(k => !string.IsNullOrEmpty(k)).Distinct().Take(MaxItems).ToList();
            if (list.Count > 0) parts.Add(setId + ":" + string.Join(",", list));
            return string.Join(";", parts);
        }

        /// <summary>Materials whose name contains <paramref name="query"/> (any case), names starting with it first; at most <paramref name="max"/>.</summary>
        public static List<MaterialRow> Search(TrackerModel M, string query, int max = 8)
        {
            query = (query ?? "").Trim();
            if (M == null || query.Length == 0) return new List<MaterialRow>();
            return M.Mats.Where(m => !m.Def.InfoOnly && m.Name != null && m.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderBy(m => m.Name.StartsWith(query, StringComparison.OrdinalIgnoreCase) ? 0 : 1).ThenBy(m => m.Name)
                .Take(max).ToList();
        }
    }
}
