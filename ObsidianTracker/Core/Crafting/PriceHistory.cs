// Daily buy-order price history per material: sparkline series and the cheaper-than-usual check.
using System;
using System.Collections.Generic;
using System.Linq;

namespace LLLA.Core
{
    /// <summary>Today's buy-order price against its usual price: drives the colour of the "$" mark.</summary>
    public enum PriceLevel
    {
        /// <summary>Fewer than <see cref="PriceHistory.MinDays"/> + 1 days kept: no verdict yet.</summary>
        NoHistory,
        /// <summary>At least <see cref="PriceHistory.CheapPercent"/> under the usual price.</summary>
        Cheap,
        /// <summary>Between the two limits.</summary>
        Average,
        /// <summary>At least <see cref="PriceHistory.HighPercent"/> over the usual price.</summary>
        High,
    }

    /// <summary>
    /// One buy-order price per tradable material per UTC day (the day's last refresh), kept in shared.json for
    /// <see cref="MaxDays"/> days: a sparkline per row, and a "cheaper than usual" mark when today's price is
    /// <see cref="CheapPercent"/> or more under the median of the days before it.
    /// </summary>
    public static class PriceHistory
    {
        /// <summary>Days of prices kept.</summary>
        public const int MaxDays = 90;
        /// <summary>Days drawn in a sparkline.</summary>
        public const int SparkDays = 30;
        /// <summary>The percent under and over the median that both limits start at.</summary>
        public const int DefaultPercent = 10;
        /// <summary>The highest percent the Settings sliders offer.</summary>
        public const int MaxPercent = 50;
        /// <summary>A price this many percent or more under the median counts as cheap (green); set from Settings.</summary>
        public static int CheapPercent { get; private set; } = DefaultPercent;
        /// <summary>A price this many percent or more over the median counts as high (red); set from Settings.</summary>
        public static int HighPercent { get; private set; } = DefaultPercent;

        /// <summary>Sets both limits, each kept within 1 and <see cref="MaxPercent"/>.</summary>
        public static void SetLimits(int cheap, int high)
        {
            CheapPercent = Math.Max(1, Math.Min(MaxPercent, cheap));
            HighPercent = Math.Max(1, Math.Min(MaxPercent, high));
        }

        /// <summary>Days of history needed before the cheap mark can show.</summary>
        public const int MinDays = 5;

        /// <summary>
        /// Puts today's buy prices of <paramref name="mats"/> in place of their earlier ones of today and drops days past <see cref="MaxDays"/>.
        /// Today's prices of other materials stay: every tracked set records its own into the one shared history.
        /// </summary>
        public static void Record(Dictionary<string, Dictionary<string, long>> prices, string day, IEnumerable<MaterialRow> mats)
        {
            var today = new Dictionary<string, long>();
            foreach (var m in mats) if (m.Tradable && (m.Order ?? m.Buy) is long o && o > 0) today[m.Key] = o;
            if (today.Count == 0) return;
            if (prices.TryGetValue(day, out var had)) foreach (var kv in had) if (!today.ContainsKey(kv.Key)) today[kv.Key] = kv.Value;
            prices[day] = today;
            Trim(prices);
        }

        /// <summary>Drops the days past the newest <see cref="MaxDays"/>.</summary>
        public static void Trim(Dictionary<string, Dictionary<string, long>> prices)
        {
            foreach (var old in prices.Keys.OrderByDescending(d => d, StringComparer.Ordinal).Skip(MaxDays).ToList()) prices.Remove(old);
        }

        /// <summary>The last <paramref name="days"/> daily prices of a material, oldest first (days without one are skipped).</summary>
        public static List<long> Series(IDictionary<string, Dictionary<string, long>> prices, string key, int days = SparkDays) =>
            prices.OrderBy(p => p.Key, StringComparer.Ordinal).Where(p => p.Value.ContainsKey(key)).Select(p => p.Value[key])
                  .Reverse().Take(days).Reverse().ToList();

        /// <summary>Median of the values; 0 when empty.</summary>
        public static double Median(IList<long> xs)
        {
            if (xs.Count == 0) return 0;
            var s = xs.OrderBy(x => x).ToList();
            return s.Count % 2 == 1 ? s[s.Count / 2] : (s[s.Count / 2 - 1] + s[s.Count / 2]) / 2.0;
        }

        /// <summary>True when the last price is at least <see cref="CheapPercent"/> under the median of the ones before it (at least <see cref="MinDays"/> of them).</summary>
        public static bool Cheap(IList<long> series) => Level(series) == PriceLevel.Cheap;

        /// <summary>How the last price compares with the median of the days before it; <see cref="PriceLevel.NoHistory"/> under <see cref="MinDays"/> earlier days.</summary>
        public static PriceLevel Level(IList<long> series) => Level(series, CheapPercent, HighPercent);

        /// <summary><see cref="Level(IList{long})"/> with its own limits, in percent under and over the median.</summary>
        public static PriceLevel Level(IList<long> series, int cheapPercent, int highPercent)
        {
            if (series.Count <= MinDays) return PriceLevel.NoHistory;
            var median = Median(series.Take(series.Count - 1).ToList());
            var last = series[series.Count - 1];
            // Compared times 100, so a price exactly at a limit counts despite rounding (1.1 x 100 = 110.00000000000001).
            return 100.0 * last <= (100 - cheapPercent) * median ? PriceLevel.Cheap
                : 100.0 * last >= (100 + highPercent) * median ? PriceLevel.High : PriceLevel.Average;
        }

        /// <summary>
        /// The last price against the median of the ones before it, as a share (-0.2 = 20% under); null with fewer than
        /// <see cref="MinDays"/> earlier days. The "Sort: Current price" value.
        /// </summary>
        public static double? Deviation(IList<long> series)
        {
            if (series.Count <= MinDays) return null;
            var median = Median(series.Take(series.Count - 1).ToList());
            return median <= 0 ? (double?)null : (series[series.Count - 1] - median) / median;
        }

        /// <summary>The price mark's tooltip: the usual buy-order price, its range, and today's price against it.</summary>
        public static string Explain(IList<long> series)
        {
            var level = Level(series);
            if (level == PriceLevel.NoHistory)
                return Loc.F("pricehistory.none", series.Count, MinDays + 1)
                    + (series.Count > 0 ? "\n" + Loc.F("pricehistory.today", Coin(series[series.Count - 1])) : "");
            var before = series.Take(series.Count - 1).ToList();
            var median = Median(before);
            var last = series[series.Count - 1];
            var head = level == PriceLevel.Cheap ? Loc.T("pricehistory.cheap") : level == PriceLevel.High ? Loc.T("pricehistory.high") : Loc.T("pricehistory.usual");
            return Loc.F("pricehistory.explain", head, Coin((long)median), before.Count, Coin(before.Min()), Coin(before.Max()), Coin(last), Versus(last, median));
        }

        /// <summary>Tooltip text: today's buy-order price against the lowest, usual (median) and highest of the series.</summary>
        public static string Tip(IList<long> series)
        {
            if (series.Count < 2) return Loc.T("pricehistory.starts");
            var last = series[series.Count - 1];
            var median = Median(series);
            return Loc.F("pricehistory.tip", series.Count, Coin(series.Min()), Coin((long)median), Coin(series.Max()), Coin(last), Versus(last, median))
                + (Cheap(series) ? "\n" + Loc.T("pricehistory.cheaper") : "");
        }

        // ", 12% below usual." after today's price; nothing when there is no usual price to compare with
        private static string Versus(long last, double median)
        {
            if (median <= 0) return ".";
            var pct = (int)Math.Round(Math.Abs(last - median) * 100 / median);
            return pct == 0 ? Loc.T("pricehistory.same") : (last < median ? Loc.F("pricehistory.below", pct) : Loc.F("pricehistory.above", pct));
        }

        /// <summary>Copper as "1g 52s 3c", dropping leading zero parts.</summary>
        public static string Coin(long c)
        {
            var g = c / 10000; var s = c / 100 % 100; var k = c % 100;
            return Text.Coins(g > 0 ? g.ToString() : null, g > 0 || s > 0 ? s : (long?)null, k);
        }
    }
}
