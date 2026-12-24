// Daily account snapshots per armor weight and the progress figures the History tab derives from them.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace LLLA.Core
{
    /// <summary>
    /// One reset day's account picture for one armor weight: the last update of that day.
    /// Today's snapshot is replaced on every update until the daily reset.
    /// </summary>
    public class DaySnapshot
    {
        /// <summary>UTC reset day "yyyy-MM-dd".</summary>
        public string Day;
        /// <summary>Armor weight the snapshot is for.</summary>
        public string Weight;
        /// <summary>Unix time in milliseconds of the update.</summary>
        public long T;
        /// <summary>Progress towards the full set, 0..1 (see <c>History.SetProgress</c>).</summary>
        public double SetPct;
        /// <summary>Number of pieces crafted.</summary>
        public int Crafted;
        /// <summary>Slots of the pieces crafted; null in days saved without it (see <see cref="History.CraftedOf(DaySnapshot)"/>).</summary>
        public List<string> CraftedSlots;
        /// <summary>Gold in the wallet at the update.</summary>
        public double Gold;
        /// <summary>Piece slot -> progress 0..1.</summary>
        public Dictionary<string, double> Pieces = new Dictionary<string, double>();
        /// <summary>Material key -> how many the account had.</summary>
        public Dictionary<string, long> V = new Dictionary<string, long>();
    }

    /// <summary>The History tab's weekly card: what changed over up to 7 reset days.</summary>
    public class WeekSummary
    {
        /// <summary>The day measured from and the last day, "yyyy-MM-dd".</summary>
        public string From, To;
        /// <summary>Progress gained, in 0..1 share points.</summary>
        public double Progress;
        /// <summary>Wallet gold change.</summary>
        public double Gold;
        /// <summary>Change in trading post value of the tracked materials, what went into crafted pieces not a loss, in copper (count change times the last day's buy-order price).</summary>
        public long MaterialsCopper;
        /// <summary>Timegate days crafted and the days a timegate could have been crafted.</summary>
        public int GatesDone, GatesPossible;
    }

    /// <summary>Per-day snapshots for the History tab.</summary>
    public static class History
    {
        /// <summary>
        /// Progress towards the full set: the average of the pieces' progress, omitted pieces left out. A crafted piece counts 100 %;
        /// any other piece counts the share of its recipe parts the account holds, materials assigned as on Pieces ("farm first" piece, then craft order).
        /// </summary>
        public static double SetProgress(IList<PieceRow> pieces)
        {
            var counted = pieces.Where(p => !p.Omitted).ToList();
            return counted.Count == 0 ? 0 : counted.Sum(p => p.Crafted ? 1 : Math.Min(1, p.Pct)) / counted.Count;
        }

        /// <summary>A stored day's set progress with the pieces in <paramref name="omitted"/> left out (the stored figure when none is).</summary>
        public static double SetProgress(DaySnapshot s, ICollection<string> omitted)
        {
            if (omitted.Count == 0 || s.Pieces.Count == 0) return s.SetPct;
            var counted = s.Pieces.Where(kv => !omitted.Contains(kv.Key)).Select(kv => kv.Value).ToList();
            return counted.Count == 0 ? 0 : counted.Average();
        }

        /// <summary>Builds today's snapshot from the tracker model.</summary>
        public static DaySnapshot Snapshot(TrackerModel M)
        {
            var pieces = Views.Pieces(M);
            var d = new DaySnapshot
            {
                Day = M.Day, Weight = M.Req.Weight, T = Time.ToUnixMs(M.NowUtc), SetPct = SetProgress(pieces),
                Crafted = M.Crafted.Count, CraftedSlots = M.Crafted.ToList(), Gold = Text.Gold(M.Acc.Wallet.Get(1)),
            };
            foreach (var p in pieces) d.Pieces[p.Piece.Slot] = p.Crafted ? 1 : Math.Min(1, p.Pct);
            foreach (var m in M.Mats) d.V[m.Key] = m.Got;   // made parts held included, so making a gift is no drop
            return d;
        }

        /// <summary>
        /// Slots crafted on a stored day. A day saved without them: none when it counted none, else the pieces stored as full when
        /// their number matches the count (a full piece can also be only ready to craft); null = unknown.
        /// </summary>
        public static ICollection<string> CraftedOf(DaySnapshot s)
        {
            if (s.CraftedSlots != null) return s.CraftedSlots;
            var full = s.Pieces.Where(p => p.Value >= 1).Select(p => p.Key).ToList();
            return s.Crafted == 0 ? new List<string>() : full.Count == s.Crafted ? full : null;
        }

        /// <summary>Slots of <paramref name="weight"/> crafted at a refresh; an entry saved without them takes the last day stored before it. Null = unknown.</summary>
        public static ICollection<string> CraftedOf(TrackerState state, HistoryEntry e, string weight)
        {
            if (e.Weight != null) return e.Weight == weight ? e.Crafted : null;
            var day = state.Daily.Where(d => d.Weight == weight && d.T <= e.T).OrderByDescending(d => d.T).FirstOrDefault();
            return day == null ? null : CraftedOf(day);
        }

        /// <summary>
        /// Materials (key -> count) that went into the pieces crafted in <paramref name="now"/> but not in <paramref name="before"/>: their whole
        /// recipe, the collection unlocks left out (done earlier). A count change adds them back, so crafting a piece is no loss.
        /// Empty when either side is unknown.
        /// </summary>
        public static Dictionary<string, long> Spent(TrackerModel M, ICollection<string> before, ICollection<string> now)
        {
            var spent = new Dictionary<string, long>();
            foreach (var p in CraftedSince(M, before, now))
                foreach (var x in Tracker.PieceParts(M.Req, p, new[] { p.Slot })) spent[x.Key] = spent.Get(x.Key) + x.Qty;
            return spent;
        }

        /// <summary><see cref="Spent(TrackerModel, ICollection{string}, ICollection{string})"/> between two stored days.</summary>
        public static Dictionary<string, long> Spent(TrackerModel M, DaySnapshot from, DaySnapshot to) => Spent(M, CraftedOf(from), CraftedOf(to));

        /// <summary>The pieces crafted in <paramref name="now"/> but not in <paramref name="before"/>; none when either is unknown.</summary>
        public static List<Piece> CraftedSince(TrackerModel M, ICollection<string> before, ICollection<string> now) =>
            before == null || now == null ? new List<Piece>() : M.Req.Pieces.Where(p => now.Contains(p.Slot) && !before.Contains(p.Slot)).ToList();

        /// <summary>
        /// Look back: a piece crafted just before the last update of a day is seen only the next day. When a piece is new today and the last
        /// stored day already lacks its materials (over half of its recipe parts fell since the day before that one), it was crafted on that
        /// day: the day is stored again with the piece crafted. Several pieces: the best match first (same recipe: the piece that was further along), each needing its own share of the drop.
        /// </summary>
        public static void LookBack(TrackerModel M, TrackerState state)
        {
            var days = Days(state.Daily, M.Req.Weight);
            var last = Before(days, M.Day);
            var prev = last == null ? null : Before(days, last.Day);
            if (prev == null || CraftedOf(last) == null || CraftedOf(prev) == null) return;
            var open = CraftedSince(M, CraftedOf(last), M.Crafted);
            var slots = CraftedOf(last).ToList();
            var taken = Spent(M, prev, last);
            // share of the recipe parts whose drop, beyond what the pieces already matched took, is at least half the amount used
            double Match(Piece p)
            {
                var use = Spent(M, new string[0], new[] { p.Slot });
                return use.Count == 0 ? 0 : use.Count(x => 2 * (prev.V.Get(x.Key) - last.V.Get(x.Key) - taken.Get(x.Key)) >= x.Value) / (double)use.Count;
            }
            var found = false;
            while (open.Count > 0)
            {
                var best = open.OrderByDescending(Match).ThenByDescending(p => prev.Pieces.Get(p.Slot)).First();
                if (Match(best) <= 0.5) break;
                foreach (var x in Spent(M, new string[0], new[] { best.Slot })) taken[x.Key] = taken.Get(x.Key) + x.Value;
                slots.Add(best.Slot);
                open.Remove(best);
                found = true;
            }
            if (!found) return;
            var pieces = new Dictionary<string, double>(last.Pieces);
            foreach (var s in slots) pieces[s] = 1;
            var counted = pieces.Where(x => !M.Omitted.Contains(x.Key)).Select(x => x.Value).ToList();
            state.RecordDay(new DaySnapshot
            {
                Day = last.Day, Weight = last.Weight, T = last.T, Gold = last.Gold, V = last.V, Pieces = pieces,
                Crafted = slots.Count, CraftedSlots = slots, SetPct = counted.Count == 0 ? last.SetPct : counted.Average(),
            });
        }

        /// <summary>
        /// "Farm only this piece": the piece's progress on day <paramref name="s"/>, from that day's counts with the piece taking
        /// materials first (as on Pieces). A piece stored as done stays 100 %. Older days use today's recipe and collections; the
        /// day's counts hold the units inside made gifts held (<see cref="MaterialRow.Got"/>), so the piece's whole recipe is measured.
        /// What later went into another piece was never for this one: it is taken out of the day's counts.
        /// </summary>
        public static double PiecePct(TrackerModel M, Piece piece, DaySnapshot s)
        {
            if (s.Pieces.TryGetValue(piece.Slot, out var stored) && stored >= 1) return 1;
            var parts = Tracker.PieceParts(M.Req, piece, M.CollectionDone);
            if (parts.Count == 0) return 1;
            var pool = new Dictionary<string, long>(s.V);
            foreach (var x in Spent(M, CraftedOf(s), M.Crafted)) pool[x.Key] = Math.Max(0, pool.Get(x.Key) - x.Value);
            double sum = 0;
            foreach (var part in parts)
            {
                var have = Math.Min(part.Qty, Math.Max(0, pool.Get(part.Key)));
                pool[part.Key] = pool.Get(part.Key) - have;
                sum += part.Qty != 0 ? (double)have / part.Qty : 1;
            }
            return sum / parts.Count;
        }

        /// <summary>The weight's snapshots, newest day first.</summary>
        public static List<DaySnapshot> Days(IEnumerable<DaySnapshot> all, string weight) =>
            all.Where(d => d.Weight == weight).OrderByDescending(d => d.Day, StringComparer.Ordinal).ToList();

        /// <summary>The latest snapshot of a day before <paramref name="day"/> (the last day the player updated), or null.</summary>
        public static DaySnapshot Before(IEnumerable<DaySnapshot> newestFirst, string day) =>
            newestFirst.FirstOrDefault(d => string.CompareOrdinal(d.Day, day) < 0);

        /// <summary>"yyyy-MM-dd" of the reset day before <paramref name="day"/>.</summary>
        public static string PreviousDay(string day) =>
            DateTime.ParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture).AddDays(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        /// <summary>A reset day as "Mon 07 Dec 2026".</summary>
        public static string DayLabel(string day, bool year = true) =>
            Loc.Date(DateTime.ParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture), year ? "ddd dd MMM yyyy" : "ddd dd MMM");

        /// <summary>A change of a 0..1 share in percentage points: "+1.2 %", "-0.4 %", "0 %".</summary>
        public static string Delta(double d)
        {
            var p = Math.Round(d * 1000) / 10;
            if (p == 0) return "0 %";
            return (p > 0 ? "+" : "") + p.ToString("0.0", CultureInfo.InvariantCulture) + " %";
        }

        /// <summary>
        /// The 7 reset days ending at <paramref name="endDay"/>: the progress gained, the wallet gold change, the change in trading post
        /// value of the tracked materials and the timegates done of possible. Measured from the last day updated before the 7 days
        /// (else the oldest day inside them); null when fewer than two days are there to compare.
        /// </summary>
        /// <param name="M">The model: materials, needs, prices and timegates.</param>
        /// <param name="newestFirst">The weight's snapshots, newest day first.</param>
        /// <param name="endDay">Last day of the week, "yyyy-MM-dd".</param>
        /// <param name="prog">A day's progress (full set or the focused piece).</param>
        public static WeekSummary Week(TrackerModel M, IList<DaySnapshot> newestFirst, string endDay, Func<DaySnapshot, double> prog)
        {
            var start = DateTime.ParseExact(endDay, "yyyy-MM-dd", CultureInfo.InvariantCulture).AddDays(-6).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var inside = newestFirst.Where(d => string.CompareOrdinal(d.Day, start) >= 0 && string.CompareOrdinal(d.Day, endDay) <= 0)
                                    .OrderBy(d => d.Day, StringComparer.Ordinal).ToList();
            if (inside.Count == 0) return null;
            var end = inside[inside.Count - 1];
            var from = Before(newestFirst, start) ?? inside[0];
            if (from == end) return null;

            var w = new WeekSummary { From = from.Day, To = end.Day, Progress = prog(end) - prog(from), Gold = end.Gold - from.Gold };
            Dictionary<string, long> dayPrices = null;
            M.State?.Prices.TryGetValue(end.Day, out dayPrices);
            var used = Spent(M, from, end);
            foreach (var m in M.Mats)
            {
                if (m.Def.InfoOnly || !m.Tradable) continue;
                var change = end.V.Get(m.Key) + used.Get(m.Key) - from.V.Get(m.Key);
                if (change == 0) continue;
                long? price = dayPrices != null && dayPrices.TryGetValue(m.Key, out var p) ? p : (m.Order ?? m.Buy);
                if (price.HasValue) w.MaterialsCopper += change * price.Value;
            }

            // a day counts for a gate while the day before still lacked the material; done when the count rose that day
            var all = newestFirst.OrderBy(d => d.Day, StringComparer.Ordinal).ToList();
            foreach (var d in inside)
            {
                var prev = all.LastOrDefault(x => string.CompareOrdinal(x.Day, d.Day) < 0);
                if (prev == null || prev.Day != PreviousDay(d.Day)) continue;
                var dayUsed = Spent(M, prev, d);
                var sinceUsed = Spent(M, CraftedOf(prev), M.Crafted);
                foreach (var tg in M.Req.Timegates)
                {
                    var m = M.ByKey.Get(tg.Key);
                    if (m == null || !prev.V.ContainsKey(tg.Key) || !d.V.ContainsKey(tg.Key)) continue;
                    if (prev.V[tg.Key] >= m.SetNeed + m.SetCovered + sinceUsed.Get(tg.Key)) continue;
                    w.GatesPossible++;
                    if (d.V[tg.Key] + dayUsed.Get(tg.Key) > prev.V[tg.Key]) w.GatesDone++;
                }
            }
            return w;
        }

        /// <summary>A 0..1 share as a percentage with one decimal: "12.3 %".</summary>
        public static string Pct(double x) => (Math.Round(x * 1000) / 10).ToString("0.0", CultureInfo.InvariantCulture) + " %";
    }
}
