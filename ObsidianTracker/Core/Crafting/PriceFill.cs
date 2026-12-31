// Fills the days missing from the buy-order price history with daily prices from DataWars2, never over a recorded price.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LLLA.Core
{
    /// <summary>
    /// The price history fill: which days and items lack a price (<see cref="Missing"/>), the DataWars2 answer read into
    /// prices (<see cref="Parse"/>) and their merge into <see cref="SharedState.Prices"/> (<see cref="Merge"/>), which only adds
    /// day and material pairs the history lacks and never touches today. The download runs on its own thread and leaves its
    /// result in <see cref="Hand"/>; the next account read merges it under the session lock (<see cref="Apply"/>) and saves it.
    /// </summary>
    public static class PriceFill
    {
        /// <summary>One daily price: UTC day, material key, buy-order price in copper.</summary>
        public struct Day
        {
            /// <summary>The UTC day (yyyy-MM-dd) and the material key.</summary>
            public string Date, Key;
            /// <summary>The buy-order price in copper.</summary>
            public long Copper;
        }

        /// <summary>A finished download: the UTC day it ran (null when a batch failed) and the prices it brought.</summary>
        public sealed class Result
        {
            /// <summary>The UTC day the download ran, or null when a batch failed.</summary>
            public string RanOn;
            /// <summary>The prices it brought.</summary>
            public List<Day> Prices = new List<Day>();
        }

        /// <summary>Set from Settings: false skips the fill.</summary>
        public static bool Enabled = true;

        private static Result _pending;

        /// <summary>Leaves a finished download for the next account read, which merges it (<see cref="Apply"/>); one not merged yet is kept with it.</summary>
        public static void Hand(Result r)
        {
            while (true)
            {
                var had = Volatile.Read(ref _pending);
                var both = had == null ? r : new Result { RanOn = Later(had.RanOn, r.RanOn), Prices = had.Prices.Concat(r.Prices).ToList() };
                if (Interlocked.CompareExchange(ref _pending, both, had) == had) return;
            }
        }

        private static string Later(string a, string b) => string.CompareOrdinal(a ?? "", b ?? "") >= 0 ? a : b;

        /// <summary>The download left by <see cref="Hand"/>, once; null when there is none.</summary>
        public static Result Take() => Interlocked.Exchange(ref _pending, null);

        /// <summary>
        /// Merges the download left by <see cref="Hand"/> into <paramref name="shared"/>'s prices (a new copy, so readers of the old one are
        /// never disturbed) and, when every batch came, marks the fill's day. A store that could not be read keeps the download for a later call.
        /// True when merged.
        /// </summary>
        public static bool Apply(SharedState shared, string today)
        {
            if (shared == null || shared.Unreadable) return false;
            var fill = Take();
            if (fill == null) return false;
            var prices = new Dictionary<string, Dictionary<string, long>>(shared.Prices);
            Merge(prices, fill.Prices, today);
            shared.Prices = prices;
            shared.PricesFilledDay = Later(shared.PricesFilledDay, fill.RanOn);
            return true;
        }

        /// <summary>The past days the history keeps, oldest first: the <see cref="PriceHistory.MaxDays"/> days up to today, today left out.</summary>
        public static List<string> PastDays(string today)
        {
            var t = DateTime.ParseExact(today, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            return Enumerable.Range(1, PriceHistory.MaxDays - 1).Reverse().Select(i => t.AddDays(-i).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).ToList();
        }

        /// <summary>
        /// The materials of <paramref name="keys"/> with at least one past day without a price, and the first such day;
        /// an empty list and null when none lacks one.
        /// </summary>
        public static List<string> Missing(IDictionary<string, Dictionary<string, long>> prices, string today, IEnumerable<string> keys, out string first)
        {
            first = null;
            var lacking = new List<string>();
            var days = PastDays(today);
            foreach (var key in keys.Distinct())
            {
                var gap = days.FirstOrDefault(d => !(prices.TryGetValue(d, out var day) && day.ContainsKey(key)));
                if (gap == null) continue;
                lacking.Add(key);
                if (first == null || string.CompareOrdinal(gap, first) < 0) first = gap;
            }
            return lacking;
        }

        /// <summary>
        /// The item ids of <paramref name="keysOf"/> (item id -> its material keys) to ask DataWars2 for: those not <paramref name="asked"/> yet
        /// with a material lacking a past day's price, and the first day one of them lacks; an empty list and null when there is none.
        /// </summary>
        public static List<int> ToAsk(IDictionary<string, Dictionary<string, long>> prices, string today, IDictionary<int, List<string>> keysOf, ICollection<int> asked, out string first)
        {
            var open = keysOf.Where(kv => !asked.Contains(kv.Key)).ToList();
            var lacking = new HashSet<string>(Missing(prices, today, open.SelectMany(kv => kv.Value), out first), StringComparer.Ordinal);
            return open.Where(kv => kv.Value.Any(lacking.Contains)).Select(kv => kv.Key).ToList();
        }

        /// <summary>
        /// Prices from a DataWars2 history answer (a JSON array of records with <c>date</c>, <c>itemID</c> and <c>buy_price_avg</c>),
        /// keyed by <paramref name="keysOf"/> (item id -> the material keys it prices). Records without a price or for other items are skipped.
        /// </summary>
        public static List<Day> Parse(string json, IDictionary<int, List<string>> keysOf)
        {
            var list = new List<Day>();
            // Dates stay text: read as dates they would come back in the local culture's format.
            JToken root;
            using (var reader = new JsonTextReader(new StringReader(json)) { DateParseHandling = DateParseHandling.None }) root = JToken.ReadFrom(reader);
            if (!(root is JArray rows)) return list;
            foreach (var r in rows.OfType<JObject>())
            {
                var date = (string)r["date"];
                var id = r["itemID"];
                var avg = r["buy_price_avg"];
                if (date == null || date.Length < 10 || id == null || avg == null || avg.Type == JTokenType.Null) continue;
                if (!keysOf.TryGetValue((int)id, out var keys)) continue;
                var copper = (long)Math.Round((double)avg);
                if (copper <= 0) continue;
                foreach (var k in keys) list.Add(new Day { Date = date.Substring(0, 10), Key = k, Copper = copper });
            }
            return list;
        }

        /// <summary>
        /// Adds the prices of <paramref name="fill"/> the history lacks, for past days only (<see cref="PastDays"/>); a recorded price always stays.
        /// Returns how many were added.
        /// </summary>
        public static int Merge(Dictionary<string, Dictionary<string, long>> prices, IEnumerable<Day> fill, string today)
        {
            var past = new HashSet<string>(PastDays(today), StringComparer.Ordinal);
            var added = 0;
            // A day's prices are copied before the first change, so a reader of the old day never sees it change.
            var copied = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in fill)
            {
                if (!past.Contains(p.Date)) continue;
                prices.TryGetValue(p.Date, out var day);
                if (day != null && day.ContainsKey(p.Key)) continue;
                if (copied.Add(p.Date)) prices[p.Date] = day = day == null ? new Dictionary<string, long>() : new Dictionary<string, long>(day);
                day[p.Key] = p.Copper;
                added++;
            }
            PriceHistory.Trim(prices);
            return added;
        }
    }
}
