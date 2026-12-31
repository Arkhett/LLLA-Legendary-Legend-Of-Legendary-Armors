// "Farm more than one legendary set": the vendor lines on Today and the farm session on History over every tracked set, not only the first.
// Pure computations on the finished models of Tracker.BuildAll; the module only draws the results.
using System;
using System.Collections.Generic;
using System.Linq;

namespace LLLA.Core
{
    /// <summary>The Today vendor lines and the farm session rows of all tracked sets (<see cref="TrackerModel.All"/> of the first set's model).</summary>
    public static class AllSets
    {
        /// <summary>Whether a tracked set has material <paramref name="key"/> and a tracked piece of it uses it.</summary>
        public static bool Needs(TrackerModel first, string key) => first.All.Any(m => m.Req.Materials.Any(x => x.Key == key) && m.Shows(key));

        /// <summary>
        /// The account as the vendors see it: what no tracked set needs. Each set is built from what the sets before it leave
        /// (<see cref="Tracker.BuildAll"/>), so the last set's spare (<see cref="Tracker.Spare"/>) is that of all of them.
        /// </summary>
        public static AccountData Spare(TrackerModel first)
        {
            var last = first.All.Last();
            return Tracker.Spare(last.Acc, last.Mats);
        }

        /// <summary>
        /// The Today vendor lines, each only when a tracked set needs what it gives: the Provisioner (Provisioner Tokens), then the Mystic Clovers.
        /// They spend only what no tracked set needs (<see cref="Spare"/>); <paramref name="traded"/> are this reset's trades.
        /// </summary>
        public static List<VendorLine> Vendors(TrackerModel first, IDictionary<string, int> traded, DateTime nowUtc)
        {
            var vendors = new List<VendorLine>();
            var spare = Spare(first);
            if (Needs(first, "tokens")) vendors.Add(Provisioner.Vendor(first.Acc.Wallet.Get(Provisioner.Currency), spare.Items));
            if (Needs(first, "clover")) vendors.Add(Clovers.Vendor(first.Acc, traded, nowUtc, spare));
            return vendors;
        }

        /// <summary>
        /// The material rows a farm session counts: the first set's rows, then each material of a later set that no set before it has (joined by
        /// kind and id, as <see cref="Unified.IdOf"/>). A later set counts what the sets before it leave, so a material is counted from the row
        /// of the first set that has it. Two materials may share a key ("tickets"): the session keeps them by <see cref="FarmKeys"/>.
        /// </summary>
        public static List<MaterialRow> FarmRows(TrackerModel first)
        {
            var ids = new HashSet<string>();
            var rows = new List<MaterialRow>();
            foreach (var m in first.All)
                foreach (var r in m.Mats)
                    if (ids.Add(Unified.IdOf(r.Def))) rows.Add(r);
            return rows;
        }

        /// <summary>
        /// The key a farm session stores each of <paramref name="rows"/> under, in order: kind and id (<see cref="Unified.IdOf"/>), never the
        /// material key ("tickets" is League tickets in one set, WvW tickets in another), so it stays the same in any order of the sets.
        /// </summary>
        public static List<string> FarmKeys(IList<MaterialRow> rows) => rows.Select(r => Unified.IdOf(r.Def)).ToList();
    }
}
