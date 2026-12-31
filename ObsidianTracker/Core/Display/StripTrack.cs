// What the HUD strip tracks: which tracked legendaries, and besides the timed tasks their overall progress, one piece and chosen materials.
// The Settings tab edits the choice; the module appends these lines to the strip once a second.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace LLLA.Core
{
    /// <summary>The HUD strip's extra lines and the saved list of tracked materials per set.</summary>
    public static class StripTrack
    {
        /// <summary>Most materials the strip can track per set.</summary>
        public const int MaxItems = 8;

        /// <summary>Keys (<see cref="TrackedSet.Key"/>) of the legendaries unticked for the strip, from the saved value "key;key". New ones start ticked.</summary>
        public static HashSet<string> Hidden(string saved) => new HashSet<string>((saved ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries));

        /// <summary>The saved value with legendary <paramref name="key"/> shown on the strip or not; the others keep their tick.</summary>
        public static string WithHidden(string saved, string key, bool show)
        {
            var hidden = Hidden(saved);
            if (show) hidden.Remove(key); else hidden.Add(key);
            return string.Join(";", hidden.OrderBy(k => k, StringComparer.Ordinal));
        }

        /// <summary>The models the strip shows, in list order: those not in <paramref name="hidden"/>. The only tracked one always shows, as it has no tick.</summary>
        public static List<TrackerModel> Shown(TrackerModel first, string hidden)
        {
            if (first == null) return new List<TrackerModel>();
            if (first.More.Count == 0) return new List<TrackerModel> { first };
            var off = Hidden(hidden);
            return first.All.Where(m => !off.Contains(m.Key)).ToList();
        }

        /// <summary>
        /// The legendaries on the strip: those <see cref="Shown"/> with a piece still picked (every piece omitted leaves nothing to show).
        /// The first is the one whose materials the strip lists, so the Settings tab edits that one too.
        /// </summary>
        public static List<(TrackerModel M, List<PieceRow> Pieces)> OnStrip(TrackerModel first, string hidden) =>
            Shown(first, hidden).Select(m => (m, Views.Pieces(m))).Where(s => History.AnyPicked(s.Item2)).ToList();

        /// <summary>The models of <see cref="OnStrip"/>, in the same order: those whose finish date the strip shows.</summary>
        public static List<TrackerModel> OnStripModels(TrackerModel first, string hidden) => OnStrip(first, hidden).Select(s => s.M).ToList();

        /// <summary>
        /// The extra strip lines of several legendaries: the overall progress of each (when <paramref name="progress"/>), then the piece and
        /// materials of the first one. Two with the same name get their weight added.
        /// </summary>
        public static List<string> Lines(IList<(TrackerModel M, List<PieceRow> Pieces)> shown, bool progress, string slot, IEnumerable<string> keys)
        {
            if (shown.Count == 0) return new List<string>();
            if (shown.Count == 1) return Lines(shown[0].M, shown[0].Pieces, progress, slot, keys);
            var names = shown.Select(s => Words.SetName(s.M.Req)).ToList();
            var lines = new List<string>();
            if (progress)
                lines.AddRange(shown.Select((s, i) => (names.Count(n => n == names[i]) > 1 ? Words.WithWeight(names[i], s.M.Req) : names[i]) + " " + Pct(History.SetProgress(s.Pieces))));
            lines.AddRange(Lines(shown[0].M, shown[0].Pieces, false, slot, keys));
            return lines;
        }

        /// <summary>
        /// The extra strip lines, in this order: overall progress (when <paramref name="progress"/>), the piece of slot
        /// <paramref name="slot"/> ("" = none) and one line per material key in <paramref name="keys"/>. Unknown slots and keys are skipped.
        /// </summary>
        public static List<string> Lines(TrackerModel M, IList<PieceRow> pieces, bool progress, string slot, IEnumerable<string> keys)
        {
            var lines = new List<string>();
            if (M == null || pieces == null) return lines;
            if (progress) lines.Add(Words.SetName(M.Req) + " " + Pct(History.SetProgress(pieces)));
            var p = string.IsNullOrEmpty(slot) ? null : pieces.FirstOrDefault(r => r.Piece.Slot == slot);
            if (p != null)
                lines.Add(Words.Slot(p.Piece.Slot) + " " + (p.Crafted ? Loc.T("striptrack.crafted") : p.Omitted ? Loc.T("striptrack.omitted") : p.Parts.Count == 0 ? Pct(Math.Min(1, p.Pct)) : Loc.F("striptrack.parts", Pct(Math.Min(1, p.Pct)), p.PartsDone, p.Lines.Count)));
            foreach (var k in keys ?? Enumerable.Empty<string>())
                if (M.ByKey.TryGetValue(k, out var m))
                    lines.Add(m.Name + " " + Text.N(m.Got)
                        + (m.Full > 0 ? " / " + Text.N(m.Full) +(m.Got >= m.Full ? Loc.T("striptrack.done") : "") : ""));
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
            return M.Mats.Where(m => !m.Def.InfoOnly && M.Shows(m.Key) && m.Name != null && m.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderBy(m => m.Name.StartsWith(query, StringComparison.OrdinalIgnoreCase) ? 0 : 1).ThenBy(m => m.Name)
                .Take(max).ToList();
        }
    }
}
