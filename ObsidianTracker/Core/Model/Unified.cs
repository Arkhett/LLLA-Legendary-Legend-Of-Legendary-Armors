// "Unify all tracked legendary tabs": the rows of several tracked sets joined for tabs that show all of them at once.
// Pure computations on the finished models of Tracker.BuildAll; the tabs only draw the results.
using System;
using System.Collections.Generic;
using System.Linq;

namespace LLLA.Core
{
    /// <summary>A row that one or more tracked sets have, with those sets in list order.</summary>
    public class SharedRow<T>
    {
        /// <summary>The row to show.</summary>
        public T Row;
        /// <summary>The models of the sets that have it, in list order; never empty.</summary>
        public List<TrackerModel> Of = new List<TrackerModel>();
        /// <summary>Each set's own row, in the order of <see cref="Of"/> (for its tag's tooltip); empty where a list does not fill it.</summary>
        public List<T> Each = new List<T>();
        /// <summary>The first set that has it: its model goes with the row wherever one is asked for.</summary>
        public TrackerModel First => Of[0];
        /// <summary>True when more than one set has it.</summary>
        public bool Shared => Of.Count > 1;
    }

    /// <summary>One material of all tracked sets: <see cref="SharedRow{T}.Row"/> holds the joined numbers, <see cref="Parts"/> each set's own row.</summary>
    public sealed class UnifiedMat : SharedRow<MaterialRow>
    {
        /// <summary>The own rows of the sets, in the order of <see cref="SharedRow{T}.Of"/>.</summary>
        public List<MaterialRow> Parts = new List<MaterialRow>();
    }

    /// <summary>One timegate of all tracked sets, with the material rows behind it.</summary>
    public sealed class UnifiedGate : SharedRow<TimegateRow>
    {
        /// <summary>The joined material.</summary>
        public UnifiedMat Mat;
        /// <summary>The sets that list the timegate, with the key each one gives it.</summary>
        public List<(TrackerModel M, string Key)> Keys = new List<(TrackerModel, string)>();
    }

    /// <summary>Joins the rows of the tracked sets.</summary>
    public static class Unified
    {
        /// <summary>
        /// What makes two sets' materials the same: kind and id, or the name of one without an id. Never the key:
        /// "tickets" is another currency in another set.
        /// </summary>
        public static string IdOf(Material m) => m.Kind + ":" + (m.Id != 0 ? m.Id.ToString() : Text.Lower(m.Name));

        // ---- materials ----
        /// <summary>The materials the sets show, info-only ones left out: those of the first set in data order, then what each further set adds.</summary>
        public static List<UnifiedMat> Mats(IEnumerable<TrackerModel> models) =>
            Join(models.SelectMany(M => M.Mats.Where(m => !m.Def.InfoOnly && M.Shows(m.Key)).Select(m => (M, m))));

        private static List<UnifiedMat> Join(IEnumerable<(TrackerModel M, MaterialRow Mat)> rows) => rows.GroupBy(x => IdOf(x.Mat.Def)).Select(g =>
        {
            var u = new UnifiedMat { Of = g.Select(x => x.M).ToList(), Parts = g.Select(x => x.Mat).ToList() };
            u.Row = Sum(u.Parts);
            return u;
        }).ToList();

        /// <summary>
        /// One row for the same material of several sets, in list order. Needs and what is left add up, as each held unit counts for one set only
        /// (<see cref="Tracker.BuildAll"/>). The held amounts do not: a later set's is what those before it leave. Pending containers,
        /// orders and prices are the first row's for the same reason. The definition is the first row's too, but "used for" names
        /// what every set uses it for. A single row is returned as it is.
        /// </summary>
        public static MaterialRow Sum(IList<MaterialRow> parts)
        {
            var first = parts[0];
            if (parts.Count == 1) return first;
            var uses = string.Join(" + ", parts.Select(p => p.Def.UsedFor).Where(s => !string.IsNullOrEmpty(s)).Distinct());
            var row = new MaterialRow
            {
                Def = uses == (first.Def.UsedFor ?? "") ? first.Def : first.Def.WithUsedFor(uses), Shown = first.Shown, Check = first.Check, Tradable = first.Tradable, Buy = first.Buy, Order = first.Order, Sell = first.Sell,
                Pending = first.Pending, OnOrder = first.OnOrder, ToCollect = first.ToCollect,
                Need = parts.Sum(p => p.Need), Left = parts.Sum(p => p.Left), SetNeed = parts.Sum(p => p.SetNeed),
                Covered = parts.Sum(p => p.Covered), SetCovered = parts.Sum(p => p.SetCovered), GoldLeft = parts.Sum(p => p.GoldLeft),
            };
            row.Have = row.Left > 0 ? row.Need - row.Left : Math.Max(row.Need, first.Have);
            row.Pct = Tracker.PctOf(row);
            return row;
        }

        /// <summary>
        /// The shopping list of the sets: a material several lack is listed once with the amounts and gold added up, dearest first.
        /// With <paramref name="slot"/>, the list of that piece (see <see cref="Views.Shopping(TrackerModel, string)"/>).
        /// </summary>
        public static List<SharedRow<ShopRow>> Shopping(IEnumerable<TrackerModel> models, string slot = null) =>
            models.SelectMany(M => Views.Shopping(M, slot).Select(r => (M, Row: r))).GroupBy(x => IdOf(x.Row.Mat.Def)).Select(g => new SharedRow<ShopRow>
            {
                Row = new ShopRow { Mat = g.First().Row.Mat, Unit = g.First().Row.Unit, Count = g.Sum(x => x.Row.Count), Gold = g.Sum(x => x.Row.Gold) },
                Of = g.Select(x => x.M).ToList(),
                Each = g.Select(x => x.Row).ToList(),
            }).OrderByDescending(r => r.Row.Gold).ThenBy(r => r.Row.Mat.Name).ToList();

        /// <summary>
        /// Buy-or-make of all sets: priced on the joined rows (<see cref="Mats"/>), so the amounts are every set's together; the gift each
        /// ingredient goes into comes from the first set that has the pick (per set, as a key can be another material in another set).
        /// </summary>
        public static List<BuyVsCraft.Pick> Picks(IList<TrackerModel> models)
        {
            var gifts = models.SelectMany(M => BuyVsCraft.Picks(M.Mats.Where(m => M.Shows(m.Key)).ToList(), M.Req))
                .GroupBy(p => IdOf(p.Mat.Def)).ToDictionary(g => g.Key, g => g.First());
            var picks = BuyVsCraft.Picks(Mats(models).Select(u => u.Row).ToList());
            foreach (var p in picks)
                if (gifts.TryGetValue(IdOf(p.Mat.Def), out var own)) (p.Gift, p.GiftQty) = (own.Gift, own.GiftQty);
            return picks;
        }

        // ---- timegates ----
        /// <summary>
        /// The Timegate Plan of all sets. A timegate several have is one row with the joined material; its pace is the highest one measured,
        /// as each set sees the whole gain at most; its limit that of the set that knows a cap. Untracked in one set = untracked.
        /// </summary>
        public static (TimegatePlan Plan, List<UnifiedGate> Rows) Timegates(IList<TrackerModel> models)
        {
            var own = models.SelectMany(M => Views.TimegateRows(M).Select(r => (M, Row: r))).ToList();
            var gates = new List<UnifiedGate>();
            foreach (var g in own.GroupBy(x => IdOf(x.Row.Mat.Def)))
            {
                // a set that uses the material without listing the timegate needs its share too
                var mat = Join(models.SelectMany(M => M.Mats.Where(m => IdOf(m.Def) == g.Key && M.Shows(m.Key)
                    && (!m.Def.InfoOnly || g.Any(x => x.Row.Mat == m))).Select(m => (M, m)))).Single();
                var rate = g.Max(x => x.Row.Rate);
                // the sets may word the limit differently: the one that knows a daily cap wins, then a weekly one (the first set's on a tie)
                var gate = g.Select(x => x.Row.Gate).OrderBy(t => t.PerDay.HasValue ? 0 : t.PerWeek.HasValue ? 1 : 2).First();
                var row = Views.TimegateRow(gate, mat.Row, rate, g.Any(x => x.Row.Last));
                gates.Add(new UnifiedGate { Row = row, Mat = mat, Of = mat.Of, Keys = g.Select(x => (x.M, x.Row.Gate.Key)).ToList() });
            }
            var plan = Views.PlanOf(gates.Select(g => g.Row).ToList(), models[0], models.Max(M => M.State?.TimegateSince ?? 0));
            return (plan, plan.Rows.Select(r => gates.Single(g => g.Row == r)).ToList());
        }

        // ---- tasks, unlocks, collections ----
        /// <summary>
        /// The rows of every set, the same one (by <paramref name="key"/>) once with all the sets that have it. <paramref name="rank"/> picks
        /// the row to show when they differ: the lowest; the first set's without it.
        /// </summary>
        public static List<SharedRow<T>> Rows<T>(IEnumerable<TrackerModel> models, Func<TrackerModel, IEnumerable<T>> rows, Func<T, string> key, Func<T, int> rank = null) =>
            models.SelectMany(M => rows(M).Select(r => (M, Row: r))).GroupBy(x => key(x.Row)).Select(g => new SharedRow<T>
            {
                Row = (rank == null ? g.First() : g.OrderBy(x => rank(x.Row)).First()).Row, Of = g.Select(x => x.M).Distinct().ToList(),
            }).ToList();

        /// <summary>The Today tasks of every set, one per id with the status of the set that needs it most (as <see cref="Core.Today.Merged"/>).</summary>
        public static List<SharedRow<TodayRow>> Today(IEnumerable<TrackerModel> models) => Rows(models, Core.Today.Rows, r => r.Task.Id, r => (int)r.Status);

        /// <summary>The unlocks of every set; two are the same with the same text and the same result.</summary>
        public static List<SharedRow<UnlockRow>> Unlocks(IEnumerable<TrackerModel> models) =>
            Rows(models, Views.Unlocks, u => string.Join("|", u.Def.Check, u.Def.What, u.Def.Recommended, u.Done, u.Details));

        /// <summary>The Arcanum collections of every set, by collection.</summary>
        public static List<SharedRow<ArcanumRow>> Arcanum(IEnumerable<TrackerModel> models) => Rows(models, Views.Arcanum, a => a.Slot.Collection);

        /// <summary>The piece collections of every set, by achievement.</summary>
        public static List<SharedRow<CollectionRow>> Collections(IEnumerable<TrackerModel> models) => Rows(models, Views.Collections, c => c.Collection.Id + "|" + c.Collection.Name);

        /// <summary>The rows of one section: those of <paramref name="only"/> alone, or with null the ones several sets have.</summary>
        public static List<SharedRow<T>> Section<T>(IEnumerable<SharedRow<T>> rows, TrackerModel only) =>
            rows.Where(r => only == null ? r.Shared : !r.Shared && r.First == only).ToList();

        // ---- history ----
        /// <summary>The days any set has a snapshot of, its own or from the shared records, newest first.</summary>
        public static List<string> Days(IEnumerable<TrackerModel> models) =>
            models.SelectMany(M => M.Days.Concat(M.SharedDays)).Select(d => d.Day).Distinct().OrderByDescending(d => d, StringComparer.Ordinal).ToList();

        /// <summary>The snapshot of <paramref name="M"/> on <paramref name="day"/>, its own or else a shared one; null when it has none.</summary>
        public static DaySnapshot On(TrackerModel M, string day) => M.Days.FirstOrDefault(d => d.Day == day) ?? M.SharedDays.FirstOrDefault(d => d.Day == day);

        /// <summary>How many of <paramref name="mat"/> the account had on <paramref name="day"/>, over the sets with a snapshot of it; null when none has one.</summary>
        public static long? Had(UnifiedMat mat, string day) => Count(mat, day, M => true);

        /// <summary>
        /// The change of <paramref name="mat"/> between two days, over the sets with a snapshot of both; what went into pieces crafted
        /// in between is no loss. Null when no set has both. A set's own day is never compared with a shared one: they count differently.
        /// </summary>
        public static long? Change(UnifiedMat mat, string from, string to)
        {
            bool Both(TrackerModel M) => On(M, from) is DaySnapshot a && On(M, to) is DaySnapshot b && a.Shared == b.Shared;
            var now = Count(mat, to, Both);
            var then = Count(mat, from, Both);
            if (now == null || then == null) return null;
            var spent = mat.Of.Select((M, i) => (M, mat.Parts[i].Key)).Where(x => Both(x.M)).Sum(x => History.Spent(x.M, On(x.M, from), On(x.M, to)).Get(x.Key));
            return now + spent - then;
        }

        /// <summary>
        /// A stored count holds everything the set saw, also what the next sets count: each set but the last gives at most what it needed
        /// that day (today's need and what its pieces crafted since took), the last one all it saw. A shared day holds the plain account
        /// count, the same for every set: that is the day's count.
        /// </summary>
        private static long? Count(UnifiedMat mat, string day, Func<TrackerModel, bool> counts)
        {
            var seen = mat.Of.Select((M, i) => (M, Mat: mat.Parts[i], Day: On(M, day)))
                .Where(x => x.Day != null && counts(x.M) && x.Day.V.ContainsKey(x.Mat.Key)).ToList();
            if (seen.Count == 0) return null;
            if (seen.Any(x => x.Day.Shared)) return seen.Where(x => x.Day.Shared).Max(x => x.Day.V[x.Mat.Key]);
            long sum = 0;
            for (var i = 0; i < seen.Count; i++)
            {
                var (M, m, s) = seen[i];
                var had = s.V[m.Key];
                sum += i == seen.Count - 1 ? had : Math.Min(had, m.SetNeed + m.SetCovered + History.Spent(M, History.CraftedOf(s), M.Crafted).Get(m.Key));
            }
            return sum;
        }
    }
}
