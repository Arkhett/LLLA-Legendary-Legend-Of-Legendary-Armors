// What the tracked pieces need, and the materials no tracked piece uses.
using System;
using System.Collections.Generic;
using System.Linq;

namespace LLLA.Core
{
    public static partial class Tracker
    {
        /// <summary>
        /// Material needs of the pieces still to craft and not omitted, or of <paramref name="only"/> alone; <paramref name="bomKeys"/> gets every key
        /// any piece's recipe uses, so a material the focus leaves out drops to 0 instead of keeping its set need.
        /// The made gifts held in <paramref name="held"/> (see <see cref="Held"/>) go to the counted pieces in craft order and are used up there.
        /// </summary>
        private static Dictionary<string, long> Needs(Req req, ICollection<string> crafted, ICollection<string> omitted, ICollection<string> collectionDone, Piece only,
            IDictionary<int, long> held, out HashSet<string> bomKeys)
        {
            bomKeys = new HashSet<string>();
            var need = new Dictionary<string, long>();
            foreach (var p in req.Pieces)
            {
                foreach (var x in PieceParts(req, p, new HashSet<string>())) bomKeys.Add(x.Key);
                if (crafted.Contains(p.Slot) || omitted.Contains(p.Slot) || (only != null && p != only)) continue;
                foreach (var x in PieceParts(req, p, collectionDone, held)) need[x.Key] = need.Get(x.Key) + x.Qty;
            }
            return need;
        }

        /// <summary>
        /// "Farm a single piece": every recipe material's need, left, % and gold become those of piece <paramref name="slot"/> alone,
        /// so all tabs and the HUD strip follow that piece. Null, unknown, crafted or omitted = the whole set again.
        /// Also applies <see cref="TrackerModel.Omitted"/> to the set need, and drops the set-wide materials to 0 once nothing is left to craft, and fills <see cref="TrackerModel.Unwanted"/>. Safe to call again on the same model (UI thread).
        /// </summary>
        public static void Focus(TrackerModel M, string slot)
        {
            var only = string.IsNullOrEmpty(slot) ? null : M.Req.Pieces.FirstOrDefault(p => p.Slot == slot && !M.Crafted.Contains(p.Slot) && !M.Omitted.Contains(p.Slot));
            M.OnlyPiece = only?.Slot;
            var setNeed = Needs(M.Req, M.Crafted, M.Omitted, M.CollectionDone, null, Held(M.Acc), out var bomKeys);
            var need = only == null ? setNeed : Needs(M.Req, M.Crafted, M.Omitted, M.CollectionDone, only, Held(M.Acc), out _);
            // the same without the made parts held: the difference is what those parts already hold
            var setWhole = Needs(M.Req, M.Crafted, M.Omitted, M.CollectionDone, null, null, out _);
            var whole = only == null ? setWhole : Needs(M.Req, M.Crafted, M.Omitted, M.CollectionDone, only, null, out _);
            M.Unwanted = Unwanted(M.Req, M.Omitted, M.OnlyPiece);
            var none = M.NothingToCraft;
            foreach (var row in M.Mats)
            {
                if (bomKeys.Contains(row.Def.Key))
                {
                    row.SetNeed = setNeed.Get(row.Def.Key);
                    row.Need = row.Def.Need = need.Get(row.Def.Key);
                    row.SetCovered = setWhole.Get(row.Def.Key) - row.SetNeed;
                    row.Covered = whole.Get(row.Def.Key) - row.Need;
                }
                else if (row.Def.Need == 0) continue;
                // A set-wide material (outside the piece recipes) keeps its data amount until no piece is left to craft.
                else row.Need = row.SetNeed = none ? 0 : row.Def.Need;
                row.Left = Math.Max(0, row.Need - row.Have);
                row.Pct = PctOf(row);
                row.GoldLeft = row.Buy.HasValue && row.Buy != 0 && row.Left != 0 ? Text.Gold(row.Left * row.Buy.Value) : 0;
            }
        }

        /// <summary>Keys of the recipe materials that none of the tracked pieces uses: all pieces but <paramref name="omitted"/>, or <paramref name="only"/> alone. Crafted pieces count as tracked.</summary>
        public static HashSet<string> Unwanted(Req req, ICollection<string> omitted, string only = null)
        {
            HashSet<string> Keys(IEnumerable<Piece> pieces) => new HashSet<string>(pieces.SelectMany(p => PieceParts(req, p, new HashSet<string>())).Select(x => x.Key));
            var all = Keys(req.Pieces);
            all.ExceptWith(Keys(req.Pieces.Where(p => only != null ? p.Slot == only : !omitted.Contains(p.Slot))));
            return all;
        }

        /// <summary>
        /// Parts of one piece, in recipe order; the Arcanum unlock parts are dropped once that slot's collection is done.
        /// With <paramref name="held"/> (item id -> count held, see <see cref="Held"/>) a made gift already held covers its whole
        /// sub-tree: only the units still to make count their parts, and the held units used are taken out of <paramref name="held"/>.
        /// </summary>
        public static List<BomPart> PieceParts(Req req, Piece p, ICollection<string> collectionDone, IDictionary<int, long> held = null)
        {
            var tracked = new HashSet<string>(req.Materials.Where(m => !m.InfoOnly).Select(m => m.Key));
            var parts = new List<BomPart>();
            // Each tracked leaf, labelled with the top part it goes into and the made part right above it ("12 Amalgamated ...").
            void Leaf(RecipeNode gift, RecipeNode parent, RecipeNode n, long mult)
            {
                if (n.Key == null || !tracked.Contains(n.Key)) return;
                var via = parent == gift ? null : (parent.Qty > 1 ? parent.Qty + " " : "") + parent.Name;
                var row = parts.FirstOrDefault(x => x.Gift == gift.Name && x.Key == n.Key && x.Via == via);
                if (row != null) row.Qty += mult;
                else parts.Add(new BomPart { Gift = gift.Name, Key = n.Key, Qty = mult, Via = via });
            }
            var slot = req.ArcanumSlots.TryGetValue(p.Slot ?? "", out var s) ? s : null;
            foreach (var gift in RecipeTree.Counted(req, p).Parts) RecipeTree.Walk(gift, gift, gift.Qty, held, (n, parent, mult) => Leaf(gift, parent, n, mult));
            if (!collectionDone.Contains(p.Slot))
            {
                var unlock = req.UnlockCommon.Concat(slot?.Parts ?? new List<BomPart>()).ToList();
                // A made part of the unlock already held ("Gift of ...", Purified Rift Essence) covers its share of the parts listed under it.
                // Parts of one made part can sit under several Via texts ("2 Purified Rift Essence (50 each)"): they share it by item id.
                int IdOf(BomPart x) => x.Via == null ? 0 : x.ViaId != 0 ? x.ViaId : x.Via.StartsWith("Gift of") ? RecipeTree.ForgeId(req.Forge, x.Via) : 0;
                var share = new Dictionary<int, (long Of, long Used)>();
                foreach (var x in unlock)
                {
                    var id = IdOf(x);
                    if (held == null || id == 0 || share.ContainsKey(id) || !held.TryGetValue(id, out var h) || h <= 0) continue;
                    var of = ViaCount(x.Via);
                    var use = Math.Min(h, of);
                    held[id] = h - use;
                    share[id] = (of, use);
                }
                foreach (var x in unlock)
                {
                    if (!share.TryGetValue(IdOf(x), out var sh)) { parts.Add(x); continue; }
                    var qty = x.Qty * (sh.Of - sh.Used) / sh.Of;
                    if (qty > 0) parts.Add(new BomPart { Gift = x.Gift, Key = x.Key, Via = x.Via, ViaId = x.ViaId, Qty = qty });
                }
            }
            foreach (var c in req.CollectionsOf(p)) if (!collectionDone.Contains(c.DoneKey)) parts.AddRange(c.Parts);
            return parts;
        }
    }
}
