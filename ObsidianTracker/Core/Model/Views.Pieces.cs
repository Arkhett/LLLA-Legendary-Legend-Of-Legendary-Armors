// Views over the pieces: their parts, copies, collections and the shopping list.
using System;
using System.Collections.Generic;
using System.Linq;

namespace LLLA.Core
{
    public static partial class Views
    {
        /// <summary><paramref name="pieces"/> of a set whose pieces are picked, one row per item in the set's order.</summary>
        public static List<CopyRow> Copies(IEnumerable<PieceRow> pieces) =>
            pieces.OrderBy(p => p.Piece.Order).GroupBy(p => p.Piece.Group ?? p.Piece.Slot).Select(g => new CopyRow { Copies = g.ToList() }).ToList();

        /// <summary>
        /// One row per piece's Arcanum collection; with "farm only this piece" (<see cref="TrackerModel.OnlyPiece"/>) that piece's alone.
        /// Crafted and omitted pieces and pieces with no Arcanum slot (sets without Arcanum collections) get no row.
        /// </summary>
        public static List<ArcanumRow> Arcanum(TrackerModel M) => M.Req.Pieces
            .Where(p => (M.OnlyPiece == null || p.Slot == M.OnlyPiece) && !M.Crafted.Contains(p.Slot ?? "") && !M.Omitted.Contains(p.Slot ?? "") && M.Req.ArcanumSlots.ContainsKey(p.Slot ?? "")).Select(p =>
        {
            var s = M.Req.ArcanumSlots[p.Slot];
            var a = M.GiftAch.Get(Text.Lower(s.Collection));
            return new ArcanumRow { Piece = p, Slot = s, Done = a != null && a.Done, Progress = a != null ? a.Progress : Loc.T("views.notStarted") };
        }).ToList();

        /// <summary>One row per collection (<see cref="Req.Collections"/>) of the pieces still to make, in the set's order; "farm only this piece" as in <see cref="Arcanum"/>.</summary>
        public static List<CollectionRow> Collections(TrackerModel M) => M.Req.Pieces.OrderBy(p => p.Order)
            .Where(p => (M.OnlyPiece == null || p.Slot == M.OnlyPiece) && !M.Crafted.Contains(p.Slot ?? "") && !M.Omitted.Contains(p.Slot ?? ""))
            .SelectMany(p => M.Req.CollectionsOf(p).Select(c =>
            {
                var a = M.GiftAch.Get(c.DoneKey);
                return new CollectionRow { Piece = p, Collection = c, Done = M.CollectionDone.Contains(c.DoneKey), Progress = a != null ? a.Progress : Loc.T("views.notStarted") };
            })).ToList();

        // --------------------------------------------------------------- pieces ----
        /// <summary>
        /// Materials are assigned to pieces in craft order, with the "farm first" piece (<see cref="TrackerModel.FirstPiece"/>)
        /// moved to the front: it takes from the pool first, made gifts held included (<see cref="Tracker.PieceParts"/>). With "Farm a single piece" (<see cref="TrackerModel.SinglePiece"/>)
        /// the "farm only this piece" piece (<see cref="TrackerModel.OnlyPiece"/>) goes first instead. Omitted pieces take what is left
        /// after every other piece. Rows come back in craft order. A part a made gift held already holds keeps its full amount, the
        /// units inside the gift counted as held.
        /// </summary>
        public static List<PieceRow> Pieces(TrackerModel M)
        {
            var pool = M.Mats.ToDictionary(m => m.Key, m => m.Have);
            var gifts = Tracker.Held(M.Acc);
            var first = M.SinglePiece ? M.OnlyPiece : M.FirstPiece;
            return M.Req.Pieces.OrderBy(p => M.Omitted.Contains(p.Slot) ? 1 : 0).ThenBy(p => p.Slot == first ? 0 : 1).ThenBy(p => p.Order).Select(p =>
            {
                var o = new PieceRow { Piece = p, Crafted = M.Crafted.Contains(p.Slot), Omitted = M.Omitted.Contains(p.Slot) };
                var net = o.Crafted ? null : Tracker.PieceParts(M.Req, p, M.CollectionDone, gifts);
                // Several collections of a piece can take the same material: each row takes its share of what is still to make, the next rows the rest.
                var toMake = net?.GroupBy(x => (x.Gift, x.Key, x.Via)).ToDictionary(g => g.Key, g => g.Sum(x => x.Qty));
                foreach (var part in Tracker.PieceParts(M.Req, p, M.CollectionDone))
                {
                    var m = M.ByKey[part.Key];
                    var q = part.Qty;
                    long have;
                    if (o.Crafted) have = q;
                    else
                    {
                        // what is still to make takes from the pool; the rest is inside made gifts held
                        var id = (part.Gift, part.Key, part.Via);
                        var make = toMake.TryGetValue(id, out var open) ? Math.Min(q, open) : 0;
                        if (make > 0) toMake[id] = open - make;
                        var got = Math.Min(make, Math.Max(0, pool.Get(part.Key)));
                        pool[part.Key] = pool.Get(part.Key) - got;
                        have = q - make + got;
                    }
                    var price = m.Buy ?? 0;
                    o.Parts.Add(new PiecePart
                    {
                        Key = part.Key, Gift = part.Gift, Name = m.Name, Via = part.Via, Need = q, Have = have, Pct = q != 0 ? (double)have / q : 1, Tradable = m.Tradable,
                        FullGold = price != 0 ? Text.Gold(q * price) : (double?)null,
                        LeftGold = price != 0 ? (q > have ? Text.Gold((q - have) * price) : 0) : (double?)null
                    });
                }
                if (o.Parts.Count > 0) o.Pct = o.Parts.Sum(x => x.Pct) / o.Parts.Count;
                else o.Pct = o.Crafted ? 1 : M.Req.CollectionsOf(p).Select(c => CollectionPct(M, c)).DefaultIfEmpty(1).Average(); // an achievement reward
                o.FullGold = o.Parts.Sum(x => x.FullGold ?? 0);
                o.LeftGold = o.Parts.Sum(x => x.LeftGold ?? 0);
                return o;
            }).OrderBy(o => o.Piece.Order).ToList();
        }

        /// <summary>Progress (0 to 1) of one collection.</summary>
        public static double CollectionPct(TrackerModel M, PieceCollection c)
        {
            if (M.CollectionDone.Contains(c.DoneKey)) return 1;
            var a = M.GiftAch.Get(c.DoneKey);
            return a != null && a.Max > 0 ? Math.Min(1, (double)a.Current / a.Max) : 0;
        }

        /// <summary>
        /// The Pieces tab's shopping list: every tradable material the counted pieces still lack (omitted pieces left out; with
        /// "Farm only this piece", that piece alone), one row per material, dearest first. The totals add up to the tab's "Gold still to buy".
        /// </summary>
        public static List<ShopRow> Shopping(TrackerModel M) => Shopping(M, null);

        /// <summary>
        /// The shopping list of the piece in <paramref name="slot"/> alone (its "Shopping list" button), empty once it is omitted or crafted;
        /// with a null slot, that of <see cref="Shopping(TrackerModel)"/>.
        /// </summary>
        public static List<ShopRow> Shopping(TrackerModel M, string slot)
        {
            var pieces = Pieces(M).Where(p => !p.Omitted && !p.Crafted).ToList();
            var only = pieces.FirstOrDefault(p => p.Piece.Slot == (slot ?? M.OnlyPiece));
            if (only != null || slot != null) pieces = only != null ? new List<PieceRow> { only } : new List<PieceRow>();
            return pieces.SelectMany(p => p.Parts).Where(x => x.Tradable && x.Need > x.Have).GroupBy(x => x.Key)
                .Select(g =>
                {
                    var m = M.ByKey[g.Key];
                    return new ShopRow { Mat = m, Count = g.Sum(x => x.Need - x.Have), Unit = m.Buy, Gold = g.Sum(x => x.LeftGold ?? 0) };
                })
                .OrderByDescending(r => r.Gold).ThenBy(r => r.Mat.Name).ToList();
        }
    }
}
