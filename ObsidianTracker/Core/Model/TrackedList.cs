// "Farm more than one legendary set": the list of tracked sets, read from and written to one setting string.
using System;
using System.Collections.Generic;
using System.Linq;

namespace LLLA.Core
{
    /// <summary>One tracked set: its id and its weight (<see cref="SetDef.NoWeight"/> for a weightless set), and for a set whose pieces are picked one item of it.</summary>
    public sealed class TrackedSet : IEquatable<TrackedSet>
    {
        /// <summary>Set id ("obsidian").</summary>
        public readonly string Set;
        /// <summary>Light, Medium or Heavy, or <see cref="SetDef.NoWeight"/>.</summary>
        public readonly string Weight;

        /// <summary>The one item of the set this row is for (<see cref="SetDef.Items"/>); null = the whole set.</summary>
        public readonly string Piece;

        /// <summary>The set <paramref name="set"/> in <paramref name="weight"/>, or only its item <paramref name="piece"/>.</summary>
        public TrackedSet(string set, string weight, string piece = null) { Set = set; Weight = weight; Piece = piece; }

        /// <summary>"set/Weight", as in <see cref="OmitList.Key"/>, or "set/Weight/item".</summary>
        public string Key => OmitList.Key(Set, Weight) + (Piece == null ? "" : "/" + Piece);
        /// <summary>What the row's second dropdown picks: the item, or the weight when there is none.</summary>
        public string Pick => Piece ?? Weight;

        /// <inheritdoc/>
        public bool Equals(TrackedSet other) => other != null && Key == other.Key;
        /// <inheritdoc/>
        public override bool Equals(object obj) => Equals(obj as TrackedSet);
        /// <inheritdoc/>
        public override int GetHashCode() => Key.GetHashCode();
        /// <inheritdoc/>
        public override string ToString() => Key;
    }

    /// <summary>
    /// The tracked sets in the order they take materials. Every change returns a new list. No set is twice in it in the same weight
    /// or with the same item: a change that would do so takes a free one or does nothing.
    /// </summary>
    public static class TrackedList
    {
        /// <summary>The armor weights, in menu order.</summary>
        public static readonly string[] Weights = { "Light", "Medium", "Heavy" };

        /// <summary>Reads "set/Weight;set/Weight/item"; entries without the first two parts are left out.</summary>
        public static List<TrackedSet> Parse(string value) =>
            (value ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).Select(e => e.Split('/'))
                .Where(p => (p.Length == 2 || p.Length == 3) && p.All(x => x != "")).Select(p => new TrackedSet(p[0], p[1], p.Length == 3 ? p[2] : null)).ToList();

        /// <summary>The setting string of <paramref name="list"/>.</summary>
        public static string Write(IEnumerable<TrackedSet> list) => string.Join(";", list.Select(t => t.Key));

        /// <summary>The set <paramref name="id"/> in <paramref name="weight"/>, or without one when it has none; null when it is not in <paramref name="sets"/>. An item the set does not have is left out.</summary>
        public static TrackedSet Of(string id, string weight, IEnumerable<SetDef> sets, string piece = null)
        {
            var def = sets.FirstOrDefault(d => d.Id == id);
            return def == null ? null : new TrackedSet(id, def.Weightless ? SetDef.NoWeight : Weights.Contains(weight) ? weight : Weights[0], def.Items.Contains(piece) ? piece : null);
        }

        /// <summary><paramref name="list"/> without sets the module does not have and without repeats (the first one stays).</summary>
        public static List<TrackedSet> Clean(IEnumerable<TrackedSet> list, IList<SetDef> sets) =>
            list.Select(t => Of(t.Set, t.Weight, sets, t.Piece)).Where(t => t != null).Distinct().ToList();

        /// <summary>
        /// The rows shown for the stored <paramref name="list"/>: one per item with "Farm more than one legendary set" (<paramref name="multi"/>),
        /// and also for one set whose pieces are picked when several items are <paramref name="ticked"/> and they are not shown together
        /// (<paramref name="together"/>); else the set whole.
        /// </summary>
        public static List<TrackedSet> Rows(IList<TrackedSet> list, bool multi, bool together, IList<SetDef> sets, Func<string, ICollection<string>> ticked) =>
            multi || !together && sets.Any(d => d.Id == list[0].Set && d.PickPieces) && ticked(list[0].Set).Count > 1 ? Expand(list, sets, ticked) : list.ToList();

        /// <summary>
        /// <paramref name="list"/> with one row per item: a set with items that has no item in its row (a list from before rows had one) becomes
        /// a row for each item <paramref name="ticked"/> gives for its id, in the set's order, or for its first item when none is.
        /// Items other rows have are left out.
        /// </summary>
        public static List<TrackedSet> Expand(IList<TrackedSet> list, IList<SetDef> sets, Func<string, ICollection<string>> ticked)
        {
            var next = new List<TrackedSet>();
            foreach (var t in list)
            {
                var items = t.Piece != null ? null : sets.FirstOrDefault(d => d.Id == t.Set)?.Items;
                if (items == null || items.Count == 0) { next.Add(t); continue; }
                var free = items.Select(i => new TrackedSet(t.Set, t.Weight, i)).Except(list).Except(next).ToList();
                var on = ticked(t.Set);
                var picked = free.Where(f => on.Contains(f.Piece)).ToList();
                next.AddRange(picked.Count > 0 || on.Count > 0 ? picked : free.Take(1));
            }
            return next;
        }

        /// <summary>
        /// The list when it is switched on again: the rows of the first set follow the items <paramref name="ticked"/> meanwhile (rows of others
        /// go, new ones come after its last row), and one of them stays first. The same list for a set without items or with nothing ticked.
        /// </summary>
        public static List<TrackedSet> Rejoin(IList<TrackedSet> list, ICollection<string> ticked)
        {
            var first = list[0];
            if (first.Piece == null || ticked.Count == 0) return list.ToList();
            var next = list.Where(t => t.Set != first.Set || ticked.Contains(t.Piece)).ToList();
            var add = ticked.Select(i => new TrackedSet(first.Set, first.Weight, i)).Except(next).ToList();
            next.InsertRange(next.FindLastIndex(t => t.Set == first.Set) + 1, add);
            var top = next.First(t => t.Set == first.Set);
            next.Remove(top);
            next.Insert(0, top);
            return next;
        }

        /// <summary>Everything that can still be added, in menu order.</summary>
        public static List<TrackedSet> Free(IEnumerable<TrackedSet> list, IEnumerable<SetDef> sets) =>
            sets.SelectMany(d => d.Items.Count > 0 ? d.Items.Select(i => new TrackedSet(d.Id, SetDef.NoWeight, i))
                : (d.Weightless ? new[] { SetDef.NoWeight } : Weights).Select(w => new TrackedSet(d.Id, w))).Except(list).ToList();

        /// <summary>One more set at the end: after an item the next free one of its set, else the first set not tracked in any weight, else the first free row. The same list when nothing is free.</summary>
        public static List<TrackedSet> Add(IList<TrackedSet> list, IEnumerable<SetDef> sets)
        {
            var free = Free(list, sets);
            var last = list.LastOrDefault();
            var next = (last?.Piece == null ? null : free.FirstOrDefault(f => f.Set == last.Set)) ?? free.FirstOrDefault(f => list.All(t => t.Set != f.Set)) ?? free.FirstOrDefault();
            return next == null ? list.ToList() : list.Append(next).ToList();
        }

        /// <summary>Without the set at <paramref name="at"/>; the last one left stays.</summary>
        public static List<TrackedSet> Remove(IList<TrackedSet> list, int at) =>
            list.Count < 2 ? list.ToList() : list.Where((t, i) => i != at).ToList();

        /// <summary>The set at <paramref name="at"/> one place up, so it takes materials before the one that was above it.</summary>
        public static List<TrackedSet> Up(IList<TrackedSet> list, int at)
        {
            var next = list.ToList();
            if (at <= 0 || at >= next.Count) return next;
            next.Reverse(at - 1, 2);
            return next;
        }

        /// <summary>The weights or items (<see cref="TrackedSet.Pick"/>) the row <paramref name="at"/> can take for the set <paramref name="id"/>: those no other row has.</summary>
        public static List<string> PicksFor(IList<TrackedSet> list, int at, string id, IEnumerable<SetDef> sets) =>
            Free(list.Where((t, i) => i != at), sets).Where(t => t.Set == id).Select(t => t.Pick).ToList();

        /// <summary>The set ids the row <paramref name="at"/> can take: those with a weight or item no other row has.</summary>
        public static List<string> SetsFor(IList<TrackedSet> list, int at, IEnumerable<SetDef> sets) =>
            Free(list.Where((t, i) => i != at), sets).Select(t => t.Set).Distinct().ToList();

        /// <summary>
        /// The row <paramref name="at"/> with the set <paramref name="id"/> in the weight or with the item <paramref name="pick"/>, or its first free one when
        /// another row has that. The same list when the set has none free.
        /// </summary>
        public static List<TrackedSet> Change(IList<TrackedSet> list, int at, string id, string pick, IEnumerable<SetDef> sets)
        {
            var free = Free(list.Where((t, i) => i != at), sets).Where(t => t.Set == id).ToList();
            var next = list.ToList();
            if (free.Count > 0) next[at] = free.FirstOrDefault(t => t.Pick == pick) ?? free[0];
            return next;
        }

        /// <summary>
        /// The sets after the first one from the settings of a version that tracked two: the second pick when the tick was on
        /// (<paramref name="multi"/>) or the pick was changed (<paramref name="changed"/>), else none.
        /// </summary>
        public static string FromTwo(bool multi, bool changed, string set, string weight, IEnumerable<SetDef> sets)
        {
            var second = multi || changed ? Of(set, weight, sets) : null;
            return second == null ? "" : second.Key;
        }
    }
}
