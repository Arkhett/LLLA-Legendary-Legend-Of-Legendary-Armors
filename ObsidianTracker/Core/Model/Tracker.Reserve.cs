// What the account holds: pieces outside the armory, the spare for vendors, what the first of two armors reserves and item counts.
using System;
using System.Collections.Generic;
using System.Linq;

namespace LLLA.Core
{
    public static partial class Tracker
    {
        /// <summary>
        /// True when the account shows <paramref name="p"/> outside the legendary armory, whose answer the API renews only once an hour:
        /// worn by a character, or in bags, bank or shared slots. A further copy (<see cref="Piece.Nth"/>) needs that many, those in the armory or worn included.
        /// </summary>
        public static bool Owned(AccountData acc, Piece p) =>
            p.ItemId != 0 && (p.Nth > 1 ? acc.Items.Get(p.ItemId) > 0 && Math.Max(acc.ArmoryCount(p.ItemId), acc.Equipped.Contains(p.ItemId) ? 1 : 0) + acc.Items.Get(p.ItemId) >= p.Nth
                                        : acc.Equipped.Contains(p.ItemId) || acc.Items.Get(p.ItemId) > 0);

        /// <summary>
        /// The account as the vendors see it (Suffused Runestone and Tincture, Mystic Clovers, Provisioner Tokens): each item and wallet count of a
        /// material row lowered by what the armor still needs of it (<see cref="MaterialRow.SetNeed"/>), so they spend only the spare. Made parts
        /// and unopened containers held cover the need first; counts outside the rows stay whole.
        /// </summary>
        public static AccountData Spare(AccountData acc, IEnumerable<MaterialRow> mats)
        {
            var items = new Dictionary<int, long>(acc.Items);
            var wallet = new Dictionary<int, long>(acc.Wallet);
            var reserve = new Dictionary<(bool, int), long>();
            foreach (var r in mats ?? Enumerable.Empty<MaterialRow>())
            {
                if (r.Def.InfoOnly || r.Def.Id == 0 || (r.Def.Kind != "item" && r.Def.Kind != "wallet")) continue;
                var w = r.Def.Kind == "wallet";
                var raw = (w ? acc.Wallet : acc.Items).Get(r.Def.Id);
                var k = (w, r.Def.Id);
                reserve[k] = reserve.Get(k) + Math.Max(0, r.SetNeed - (r.Have + r.Pending - raw));
            }
            foreach (var x in reserve)
            {
                var pool = x.Key.Item1 ? wallet : items;
                pool[x.Key.Item2] = Math.Max(0, pool.Get(x.Key.Item2) - x.Value);
            }
            return acc.WithCounts(items, wallet);
        }

        /// <summary>
        /// Two armors farmed at once: a copy of <paramref name="acc"/> without what the first armor's model <paramref name="first"/> takes
        /// (for each material, the held amount up to its need). The second armor is built from this copy, so materials go to the first
        /// armor first. The main item or currency gives first, then the further holdings (<see cref="Material.Plus"/>) in their order.
        /// A holding several materials count (Amalgamated Rift Essence, in all four rift rows) is taken once, as many as the first armor
        /// can use, and each of those rows counts it. What is still short then takes the unopened containers that give it (<see cref="Containers"/>).
        /// </summary>
        public static AccountData Reserve(AccountData acc, TrackerModel first)
        {
            var left = new AccountData
            {
                Wallet = new Dictionary<int, long>(acc.Wallet), Items = new Dictionary<int, long>(acc.Items), Where = acc.Where, Crafting = acc.Crafting,
                Masteries = acc.Masteries, MasteryTotals = acc.MasteryTotals, ArmoryIds = acc.ArmoryIds, ArmoryCounts = acc.ArmoryCounts, MapChests = acc.MapChests, Skins = acc.Skins, Equipped = acc.Equipped, Pvp = acc.Pvp,
                OnOrder = acc.OnOrder, ToCollect = acc.ToCollect, Raids = acc.Raids,
            };
            // Takes up to "want" units from one holding worth "mult" units each; returns the units still wanted.
            long Take(Dictionary<int, long> from, int id, long mult, long want)
            {
                if (want <= 0 || !from.TryGetValue(id, out var held) || held <= 0) return want;
                var n = Math.Min(held, (want + mult - 1) / mult);
                from[id] = held - n;
                return Math.Max(0, want - n * mult);
            }
            Dictionary<int, long> Of(string kind) => kind == "wallet" ? left.Wallet : left.Items;
            // Shared holdings: as many as every row that counts them can use (the fewest rows' need decides), taken once up front.
            var shared = first.Mats.SelectMany(r => (r.Def.Plus ?? new List<MaterialPlus>()).Select(p => (Row: r, Plus: p)))
                .GroupBy(x => (x.Plus.Kind, x.Plus.Id)).Where(g => g.Count() > 1).ToList();
            var sharedUsed = new Dictionary<(string, int), long>();
            var opened = new Dictionary<int, long>();
            foreach (var g in shared)
            {
                var use = Math.Min(Of(g.Key.Kind).Get(g.Key.Id), g.Min(x => (x.Row.Need + Math.Max(1, x.Plus.Mult) - 1) / Math.Max(1, x.Plus.Mult)));
                if (use > 0)
                {
                    Of(g.Key.Kind)[g.Key.Id] -= use;
                    sharedUsed[g.Key] = use;
                }
                if (g.Key.Kind != "item") continue;
                // containers that give the shared part: opened once for all its rows, as many as the row that is shortest needs
                var units = g.Max(x => Math.Min(Math.Max(0, x.Row.Need - x.Row.Have), x.Row.Pending - Containers.Pending(acc, x.Row.Key)) is var gap && gap > 0
                    ? (gap + Math.Max(1, x.Plus.Mult) - 1) / Math.Max(1, x.Plus.Mult) : 0);
                foreach (var c in Containers.All.Where(c => c.Item == g.Key.Id && c.Each > 0))
                {
                    var before = left.Items.Get(c.Id);
                    units = Take(left.Items, c.Id, c.Each, units);
                    var n = before - left.Items.Get(c.Id);
                    if (n > 0) opened[c.Id] = n;
                }
            }
            foreach (var row in first.Mats)
            {
                var want = Math.Min(row.Have, row.Need);
                var m = row.Def;
                var plus = m.Plus ?? new List<MaterialPlus>();
                foreach (var p in plus) if (sharedUsed.TryGetValue((p.Kind, p.Id), out var su)) want = Math.Max(0, want - su * Math.Max(1, p.Mult));
                if (m.Kind == "name")
                    foreach (var id in left.Items.Keys.ToList().Where(id => first.Cat.Items.TryGetValue(id, out var i) && Text.Lower(i.Name) == Text.Lower(m.Name)))
                        want = Take(left.Items, id, 1, want);
                else if (m.Kind == "wallet" || m.Kind == "item") want = Take(Of(m.Kind), m.Id, 1, want);
                foreach (var p in plus) if (!sharedUsed.ContainsKey((p.Kind, p.Id)) && !shared.Any(g => g.Key == (p.Kind, p.Id))) want = Take(Of(p.Kind), p.Id, Math.Max(1, p.Mult), want);
                // what the holdings leave short comes from the containers the first armor counts as pending
                var shortBy = Math.Max(0, row.Need - row.Have);
                foreach (var c in Containers.All.Where(c => c.Key == m.Key && c.Each > 0))
                    shortBy = Take(left.Items, c.Id, c.Each, Math.Max(0, shortBy - opened.Get(c.Id) * c.Each));
            }
            // the made gifts held that the first armor's pieces use (see PieceParts)
            var gifts = Held(acc);
            Needs(first.Req, first.Crafted, first.Omitted, first.CollectionDone, first.Req.Pieces.FirstOrDefault(p => p.Slot == first.OnlyPiece), gifts, out _);
            foreach (var kv in gifts)
            {
                var used = acc.Items.Get(kv.Key) - kv.Value;
                if (used > 0) left.Items[kv.Key] = Math.Max(0, left.Items.Get(kv.Key) - used);
            }
            return left;
        }

        /// <summary>
        /// How many of a further holding (<see cref="Material.Plus"/>) count. A made part of the recipe tree (Amalgamated Rift Essence)
        /// counts only up to how many the pieces still to craft make of it: beyond that its materials are locked inside it, and the
        /// other uses of the same material (the Purified Rift Essence of the unlocks) cannot take them.
        /// <paramref name="boxed"/>: units still inside unopened containers, counted on top of the ones held.
        /// </summary>
        private static long PlusUnits(Req req, TrackerModel M, AccountData acc, MaterialPlus p, long boxed = 0)
        {
            var held = HaveOf(acc, p.Kind, p.Id, null, null) + boxed;
            if (p.Kind != "item" || held <= 0) return held;
            long inTree = 0, used = 0;
            void Count(RecipeNode n, long mult)
            {
                if (n.ItemId == p.Id && n.Made.Any()) { inTree += mult; return; }
                foreach (var x in n.Made) Count(x, mult * x.Qty);
            }
            foreach (var piece in req.Pieces)
            {
                var before = inTree;
                foreach (var x in RecipeTree.Counted(req, piece).Made) Count(x, x.Qty);
                if (!M.Crafted.Contains(piece.Slot) && !M.Omitted.Contains(piece.Slot)) used += inTree - before;
            }
            return inTree == 0 ? held : Math.Min(held, used);
        }

        /// <summary>How many made parts a <see cref="BomPart.Via"/> names: its leading number ("2 Purified Rift Essence" = 2), else 1.</summary>
        private static long ViaCount(string via)
        {
            var i = 0;
            while (i < via.Length && char.IsDigit(via[i])) i++;
            return i > 0 && i < via.Length && via[i] == ' ' && long.TryParse(via.Substring(0, i), out var n) && n > 0 ? n : 1;
        }

        /// <summary>A copy of the items held (item id -> count), for <see cref="PieceParts"/> to take the made gifts held from.</summary>
        public static Dictionary<int, long> Held(AccountData acc) =>
            acc?.Items != null ? new Dictionary<int, long>(acc.Items) : new Dictionary<int, long>();

        /// <summary>How many the account has: a currency, an item id, or (kind "name") every item with that name.</summary>
        public static long HaveOf(AccountData acc, string kind, int id, string name, IDictionary<int, ItemInfo> names)
        {
            if (kind == "wallet") return acc.Wallet.Get(id);
            if (kind == "item") return acc.Items.Get(id);
            if (kind == "name" && names != null)
                return acc.Items.Where(kv => names.TryGetValue(kv.Key, out var i) && Text.Lower(i.Name) == Text.Lower(name)).Sum(kv => kv.Value);
            return 0;
        }
    }
}
