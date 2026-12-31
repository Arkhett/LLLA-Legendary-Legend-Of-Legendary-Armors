// On-screen announcements: pieces that just became ready to craft, and needed materials priced under the user's threshold.
using System;
using System.Collections.Generic;
using System.Linq;

namespace LLLA.Core
{
    /// <summary>
    /// Decides what the on-screen announcements say; the module shows them. A ready piece is announced once until it stops being
    /// ready; the cheap materials in one notice, at most at the picked rate (<see cref="Rates"/>).
    /// </summary>
    public static class Announce
    {
        /// <summary>Highest percent of the Settings tab's "Announce cheap materials" slider.</summary>
        public const int MaxPercent = 50;

        /// <summary>
        /// Slots of <paramref name="weight"/> that are ready to craft (every part held, not crafted, not omitted) and not announced yet.
        /// Updates <paramref name="shown"/> ("Weight:Slot"): the new ones join it, slots no longer ready leave it, so a piece whose
        /// parts were spent and gathered again is announced again.
        /// </summary>
        public static List<string> NewlyReady(IEnumerable<PieceRow> pieces, HashSet<string> shown, string weight)
        {
            var prefix = weight + ":";
            var ready = new HashSet<string>(pieces.Where(p => !p.Crafted && !p.Omitted && p.Pct >= 1).Select(p => prefix + p.Piece.Slot));
            shown.RemoveWhere(k => k.StartsWith(prefix, StringComparison.Ordinal) && !ready.Contains(k));
            var fresh = ready.Where(k => !shown.Contains(k)).OrderBy(k => k, StringComparer.Ordinal).ToList();
            foreach (var k in fresh) shown.Add(k);
            return fresh.Select(k => k.Substring(prefix.Length)).ToList();
        }

        /// <summary>
        /// How far today's price is under the median of the earlier days, in whole percent (rounded down); null with fewer than
        /// <see cref="PriceHistory.MinDays"/> earlier days or when it is not under.
        /// </summary>
        public static int? BelowPct(IList<long> series)
        {
            if (series.Count <= PriceHistory.MinDays) return null;
            var median = PriceHistory.Median(series.Take(series.Count - 1).ToList());
            var last = series[series.Count - 1];
            if (median <= 0 || last >= median) return null;
            return (int)Math.Floor((median - last) * 100 / median + 1e-9);
        }

        /// <summary>
        /// Materials the armor still needs whose buy-order price today is at least <paramref name="percent"/>% under its usual
        /// price, deepest first; those in <paramref name="skip"/> (announced too recently) are left out. None when
        /// <paramref name="percent"/> is 0 or no price was recorded today.
        /// </summary>
        public static List<(MaterialRow Mat, int Pct)> PriceDips(TrackerModel M, int percent, ICollection<string> skip)
        {
            var list = new List<(MaterialRow Mat, int Pct)>();
            if (percent <= 0 || M?.State == null || !M.State.Prices.TryGetValue(M.Day ?? "", out var today)) return list;
            foreach (var m in M.Mats)
            {
                if (!m.Tradable || m.Def.InfoOnly || m.Left <= 0 || skip.Contains(m.Key) || !today.ContainsKey(m.Key)) continue;
                var pct = BelowPct(PriceHistory.Series(M.State.Prices, m.Key));
                if (pct.HasValue && pct.Value >= percent) list.Add((m, pct.Value));
            }
            return list.OrderByDescending(x => x.Pct).ThenBy(x => x.Mat.Name, StringComparer.Ordinal).ToList();
        }

        /// <summary>
        /// Settings tab "Cheap materials rate", by slider position: hours between two price notices. 24 = once per UTC
        /// day, 0 = on every update.
        /// </summary>
        public static readonly int[] Rates = { 24, 6, 3, 1, 0 };

        /// <summary>The slider's text for a rate position.</summary>
        public static string RateLabel(int rate)
        {
            switch (Math.Max(0, Math.Min(Rates.Length - 1, rate)))
            {
                case 0: return Loc.T("options.priceRate.0");
                case 1: return Loc.T("options.priceRate.1");
                case 2: return Loc.T("options.priceRate.2");
                case 3: return Loc.T("options.priceRate.3");
                default: return Loc.T("options.priceRate.4");
            }
        }

        /// <summary>Material key -> when it was last announced, from the stored "key=yyyyMMddHHmm,..." value; unreadable entries are skipped.</summary>
        public static Dictionary<string, DateTime> ParseShown(string stored)
        {
            var map = new Dictionary<string, DateTime>();
            foreach (var e in (stored ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var i = e.IndexOf('=');
                if (i > 0 && DateTime.TryParseExact(e.Substring(i + 1), "yyyyMMddHHmm", System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var t))
                    map[e.Substring(0, i)] = t;
            }
            return map;
        }

        /// <summary>The stored value of <paramref name="shown"/>; entries over a day old are dropped (no rate waits longer).</summary>
        public static string StoreShown(IDictionary<string, DateTime> shown, DateTime nowUtc) =>
            string.Join(",", shown.Where(kv => nowUtc - kv.Value < TimeSpan.FromDays(1)).OrderBy(kv => kv.Key, StringComparer.Ordinal)
                                  .Select(kv => kv.Key + "=" + kv.Value.ToString("yyyyMMddHHmm", System.Globalization.CultureInfo.InvariantCulture)));

        /// <summary>
        /// Materials not due again at rate position <paramref name="rate"/>: once per day skips those shown this UTC day, the hour
        /// rates those shown fewer hours ago, every update none.
        /// </summary>
        public static HashSet<string> NotDue(IDictionary<string, DateTime> shown, DateTime nowUtc, int rate)
        {
            var hours = Rates[Math.Max(0, Math.Min(Rates.Length - 1, rate))];
            return new HashSet<string>(shown.Where(kv =>
                hours >= 24 ? Time.UtcDay(kv.Value) == Time.UtcDay(nowUtc) : hours > 0 && nowUtc - kv.Value < TimeSpan.FromHours(hours)).Select(kv => kv.Key));
        }

        /// <summary>Key under which the stored "Cheap materials" value keeps when the one price notice was last shown.</summary>
        public const string PriceKey = "all";

        /// <summary>True when the price notice may show at rate position <paramref name="rate"/>, given the stored value.</summary>
        public static bool PriceDue(string stored, DateTime nowUtc, int rate) =>
            !NotDue(ParseShown(stored), nowUtc, rate).Contains(PriceKey);

        /// <summary>The stored value after the price notice showed at <paramref name="nowUtc"/>.</summary>
        public static string PriceShown(DateTime nowUtc) =>
            StoreShown(new Dictionary<string, DateTime> { [PriceKey] = nowUtc }, nowUtc);

        /// <summary>Most material rows in one price notice; the rest are counted in a last row.</summary>
        public const int PriceRows = 10;

        /// <summary>
        /// The price dips of every tracked set (<see cref="TrackerModel.All"/> of <paramref name="first"/>), each material once with its
        /// joined row (<see cref="Unified.Mats"/>), so "still needed" counts every set; the biggest dip first.
        /// </summary>
        public static List<(MaterialRow Mat, int Pct)> PriceDipsAll(TrackerModel first, int percent)
        {
            var none = new HashSet<string>();
            var joined = Unified.Mats(first.All).GroupBy(u => Unified.IdOf(u.Row.Def)).ToDictionary(g => g.Key, g => g.First().Row);
            return first.All.SelectMany(M => PriceDips(M, percent, none)).GroupBy(d => Unified.IdOf(d.Mat.Def))
                .Select(g => (Mat: joined.TryGetValue(g.Key, out var row) ? row : g.First().Mat, g.First().Pct))
                .OrderByDescending(d => d.Pct).ToList();
        }

        /// <summary>The price notice: a title row, then one row per material with how far under usual it is and how many are still needed.</summary>
        public static string PriceText(IList<(MaterialRow Mat, int Pct)> dips) =>
            string.Join("\n", new[] { Loc.T("announce.price") }
                .Concat(dips.Take(PriceRows).Select(d => Loc.F("announce.price.one", d.Mat.Name, d.Pct, Text.N(d.Mat.Left))))
                .Concat(dips.Count > PriceRows ? new[] { Loc.F("announce.more", dips.Count - PriceRows) } : new string[0]));

        /// <summary>The ready notice: the slots of one armor (its name first when two armors are farmed).</summary>
        public static string ReadyText(IList<string> slots, string armor) =>
            armor == null ? Loc.F("announce.ready", string.Join(", ", slots.Select(Words.Slot))) : Loc.F("announce.ready.armor", armor, string.Join(", ", slots.Select(Words.Slot)));
    }
}
