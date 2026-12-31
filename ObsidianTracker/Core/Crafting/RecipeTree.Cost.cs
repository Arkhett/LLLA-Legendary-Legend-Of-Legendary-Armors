// Recipe tree: Mystic Forge promotions, the cost of a tree and its leaf counts.
using System;
using System.Collections.Generic;
using System.Linq;

namespace LLLA.Core
{
    public static partial class RecipeTree
    {
        /// <summary>
        /// <paramref name="mats"/> plus a priced row (from <paramref name="cat"/>) per T1/T2 material and per untracked item of <see cref="Book"/>,
        /// so promotions down to T1 have prices. The extra rows have no need or count: what is held of them comes from the account's items (<see cref="HeldOf"/>).
        /// </summary>
        public static List<MaterialRow> WithLowTiers(IList<MaterialRow> mats, Catalog cat)
        {
            var all = mats.ToList();
            void Add(string key, string name, int id)
            {
                var price = cat?.Prices.Get(id);
                all.Add(new MaterialRow
                {
                    Def = new Material { Key = key, Name = name, Kind = "item", Id = id, Group = MatGroup.Buy }, Shown = Names.Find("item:" + id),
                    Tradable = price?.Buy != null, Order = price?.Buy, Sell = price?.Sell, Buy = Prices.Pick(price?.Buy, price?.Sell),
                });
            }
            foreach (var kv in LowTiers) Add(kv.Key, kv.Value.Name, kv.Value.Id);
            var tracked = new HashSet<int>(mats.Where(m => m.Def.Kind == "item").Select(m => m.Def.Id));
            foreach (var kv in Book.Items)
                if (!tracked.Contains(kv.Key) && LowTiers.Values.All(l => l.Id != kv.Key)) Add(IdKey(kv.Key), kv.Value, kv.Key);
            return all;
        }

        /// <summary>
        /// How many of the leaf <paramref name="key"/> are held: the count of its tracked <paramref name="row"/>, or for a leaf that is not tracked
        /// (T1/T2 materials, recipe items, a precursor) what is in <paramref name="held"/> (item id -> count).
        /// </summary>
        public static long HeldOf(string key, MaterialRow row, IDictionary<int, long> held)
        {
            if (row != null && row.Have > 0) return row.Have;
            if (held == null || key == null) return 0;
            var id = LowTiers.TryGetValue(key, out var low) ? low.Id
                : key.StartsWith("id:", StringComparison.Ordinal) && int.TryParse(key.Substring(3), out var n) ? n : 0;
            return id != 0 && held.TryGetValue(id, out var have) ? Math.Max(0, have) : 0;
        }

        /// <summary>Item id of the first node named <paramref name="name"/> in <paramref name="nodes"/>; 0 when none is.</summary>
        public static int ForgeId(IEnumerable<ForgeNode> nodes, string name)
        {
            foreach (var f in nodes)
            {
                if (f.Name == name && f.ItemId != 0) return f.ItemId;
                var id = ForgeId(f.Parts, name);
                if (id != 0) return id;
            }
            return 0;
        }

        /// <summary>
        /// Mystic Forge promotion of a T2-T6 fine material (GW2 wiki, Mystic Forge/Material Promotion); null for other keys.
        /// T6: 50 T5 + 1 T6 + 5 Crystalline Dust + 5 Philosopher's Stone gives 5-12 (6.91 on average);
        /// T5 / T4: 50 of the tier below + 1 + 5 dust of the same tier + 4 / 3 stones gives 6-40 / 7-40 (about 18.5 on average).
        /// Dust: 250 of the tier below + 1 + Mystic Crystals and stones (5 / 4 / 3); T6 gives 6-40, T5 / T4 40-200.
        /// T3 / T2 the same way with 2 / 1 stones (and crystals for dust), down to T1 (T1 and T2 from <see cref="LowTiers"/>).
        /// The tier below and the dust each have their own promotion again, so the tree goes all the way down to T1.
        /// </summary>
        private static RecipeNode Promotion(Req req, string key)
        {
            if (key == null || key.Length < 4 || key[0] != 't' || key[2] != '_' || key[1] < '2' || key[1] > '6') return null;
            var tier = key[1] - '0';
            var family = key.Substring(3);
            var below = "t" + (tier - 1) + "_" + family;
            if (req.Materials.All(m => m.Key != key) && !LowTiers.ContainsKey(key)) return null;
            if (req.Materials.All(m => m.Key != below) && !LowTiers.ContainsKey(below)) return null;
            var stones = tier - 1;   // T6: 5, T5: 4, T4: 3, T3: 2, T2: 1
            // The yield goes in the note, so the title stays short in the tree and the detail.
            var n = new RecipeNode { Alt = true, Forge = true, Where = ForgeOnly, Name = Loc.T("recipe.promotion") };
            if (family == "dust")
            {
                n.Note = Loc.F("recipe.yield", tier == 6 ? "6-40" : "40-200");
                n.Parts.Add(Mat(req, below, 250));
                n.Parts.Add(Raw(req, key, 1));
                n.Parts.Add(Gift("Mystic Crystal", stones, null));
            }
            else
            {
                n.Note = tier == 6 ? Loc.F("recipe.yield.avg", "5-12", Loc.Decimal(6.91)) : Loc.F("recipe.yield.avg", "7-40", Loc.Decimal(18.51));
                n.Parts.Add(Mat(req, below, 50));
                n.Parts.Add(Raw(req, key, 1));
                n.Parts.Add(Mat(req, "t" + tier + "_dust", 5));
            }
            n.Parts.Add(Gift("Philosopher's Stone", stones, Loc.T("recipe.stone.vendor")));
            return n;
        }

        /// <summary>
        /// Copper to make one <paramref name="node"/> from its tracked leaves, at buy-order prices: <c>Buy</c> buys every leaf,
        /// <c>Best</c> makes a leaf only when that is a sure gain (<see cref="BuyVsCraft.Pick.Sure"/>, as <see cref="CraftSteps"/> plans it). Untradable leaves are listed in <c>Unpriced</c>.
        /// With <paramref name="useOwn"/> what is held of each leaf is used first and only the rest is priced; <paramref name="held"/>
        /// (item id -> count, see <see cref="Walk"/>) also takes the made parts held off the tree.
        /// </summary>
        public static (double Buy, double Best, HashSet<string> Unpriced) Cost(RecipeNode node, IList<MaterialRow> mats, bool useOwn = false, IDictionary<int, long> held = null)
        {
            var unpriced = new HashSet<string>();
            // Leaves add up by key first, so what is held counts once against their total.
            var need = new Dictionary<string, (double Qty, string Name)>();
            void Leaf(RecipeNode n, RecipeNode _, long mult)
            {
                if (n.Key == null) return;
                need[n.Key] = ((need.TryGetValue(n.Key, out var o) ? o.Qty : 0) + mult, n.Name);
            }
            foreach (var p in node.Made) Walk(p, node, p.Qty, useOwn ? held : null, Leaf);
            if (node.Key != null && !node.Made.Any()) Leaf(node, null, 1);

            double buy = 0, best = 0;
            foreach (var kv in need)
            {
                var row = mats.FirstOrDefault(m => m.Key == kv.Key);
                var qty = useOwn ? Math.Max(0, kv.Value.Qty - HeldOf(kv.Key, row, held)) : kv.Value.Qty;
                if (qty <= 0) continue;
                if (row?.Buy == null || !row.Tradable) { unpriced.Add(kv.Value.Name); continue; }
                var pick = BuyVsCraft.PickFor(mats, kv.Key);
                buy += qty * row.Buy.Value;
                best += qty * (pick != null && pick.Sure ? pick.Make : row.Buy.Value);
            }
            return (buy, best, unpriced);
        }

        /// <summary>Count of every tracked leaf under one <paramref name="node"/> (material key -> amount); with <paramref name="held"/> the made parts held cover their sub-tree (see <see cref="Walk"/>).</summary>
        public static Dictionary<string, long> Leaves(RecipeNode node, IDictionary<int, long> held = null)
        {
            var d = new Dictionary<string, long>();
            foreach (var p in node.Made)
                Walk(p, node, p.Qty, held, (n, _, mult) => { if (n.Key != null) d[n.Key] = (d.TryGetValue(n.Key, out var v) ? v : 0) + mult; });
            return d;
        }

        /// <summary>
        /// Walks <paramref name="mult"/> of <paramref name="n"/> down to its leaves: <paramref name="leaf"/> gets each leaf with its parent and count,
        /// <paramref name="made"/> each made part (after its own parts) with the count still to make. With <paramref name="held"/> (item id -> count
        /// held, see <see cref="Tracker.Held"/>) a made part already held covers that many of its sub-tree, and the held units used are taken out
        /// of <paramref name="held"/>. A tracked material with parts (Amalgamated Rift Essence) is not taken from it: its holdings count through
        /// <see cref="Material.Plus"/>.
        /// </summary>
        public static void Walk(RecipeNode n, RecipeNode parent, long mult, IDictionary<int, long> held,
            Action<RecipeNode, RecipeNode, long> leaf, Action<RecipeNode, long> made = null)
        {
            var parts = n.Made.ToList();
            if (parts.Count == 0) { leaf(n, parent, mult); return; }
            if (held != null && n.Key == null && n.ItemId != 0 && held.TryGetValue(n.ItemId, out var h) && h > 0)
            {
                var use = Math.Min(h, mult);
                held[n.ItemId] = h - use;
                mult -= use;
                if (mult == 0) return;
            }
            foreach (var p in parts) Walk(p, n, mult * p.Qty, held, leaf, made);
            made?.Invoke(n, mult);
        }
    }
}
