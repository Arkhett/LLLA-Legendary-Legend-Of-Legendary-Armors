// Orders the buy, forge and make steps for one recipe node into a CraftPlan.
// Used by the Craft & Forge tab and its "Step by step" window.
using System;
using System.Collections.Generic;
using System.Linq;

namespace LLLA.Core
{
    /// <summary>One step of a <see cref="CraftPlan"/>: buy on the trading post, buy from a vendor, get (farm, currency), forge a promotion, or make a part.</summary>
    public class CraftStep
    {
        /// <summary>Values of <see cref="Kind"/>.</summary>
        public const string Buy = "buy", Vendor = "vendor", Get = "get", Promote = "promote", Make = "make";
        /// <summary>Kind is one of the constants above. Name, Where (place or vendor), Note (extra text for the row) and Key (material key, null for parts and untracked items) describe the step.</summary>
        public string Kind, Name, Where, Note, Key;
        /// <summary>How many to buy or get, how many promotion runs to forge, or how many parts to make.</summary>
        public long Qty;
        /// <summary>Copper the step costs; null when it has no trading post or vendor price.</summary>
        public double? Copper;
    }

    /// <summary>The cheapest way to make one item, as ordered steps, with the "buy every material" cost next to it.</summary>
    public class CraftPlan
    {
        /// <summary>The steps in order: trading post buys, vendor buys, gets, promotions (lowest tier first), then made parts.</summary>
        public List<CraftStep> Steps = new List<CraftStep>();
        /// <summary>Copper to buy every tracked material at buy-order prices (as <see cref="RecipeTree.Cost"/>).</summary>
        public double BuyAll;
        /// <summary>Copper to spend on the cheapest way: forge promotions down to T1 and the reagent vendor where cheaper.</summary>
        public double Cheapest;
        /// <summary>
        /// Copper value, at buy-order prices, of the held materials the promotions use as inputs, beyond what buying everything would use. They are not
        /// free: they could be sold, or would save a later buy.
        /// </summary>
        public double HeldInputs;
        /// <summary>Spirit Shards the promotions take (10 Philosopher's Stones each, rounded up), and their copper at <see cref="Prices.Shard"/>.</summary>
        public long Shards;
        /// <summary>Copper of <see cref="Shards"/>: 0 unless the user gives Spirit Shards a value.</summary>
        public double ShardCost => Shards * Prices.Shard;
        /// <summary>What the cheapest way really costs: the gold spent, the held materials it forges with and the Spirit Shards.</summary>
        public double FullCost => Cheapest + HeldInputs + ShardCost;
        /// <summary>Promotions cheaper on average but under <see cref="BuyVsCraft.SureMargin"/>: not in the steps (buying is planned). Copper is the average gain.</summary>
        public List<CraftStep> Suggestions = new List<CraftStep>();
        /// <summary>Materials with no price (farmed, currencies); neither total counts them.</summary>
        public HashSet<string> Unpriced = new HashSet<string>();
    }

    /// <summary>
    /// Step-by-step plan for one recipe node of the Craft &amp; Forge tab. Each T2-T6 fine material (not dust) is forged from the
    /// tier below when that is a sure gain (at least <see cref="BuyVsCraft.SureMargin"/>, held inputs at their gold price; smaller gains are
    /// <see cref="CraftPlan.Suggestions"/>), all the way down to T1 (average yields: T6 6.91, T2-T5 18.51, minus the 1 that goes back in);
    /// Thermocatalytic Reagent comes from the master craftsman when cheaper. Philosopher's Stones are a vendor step, priced at <see cref="Prices.Shard"/> per 10 (0 unless the user sets it).
    /// </summary>
    public static class CraftSteps
    {
        /// <summary>Plans the cheapest way to make <paramref name="node"/> from the materials in <paramref name="mats"/>.</summary>
        /// <param name="node">The recipe node to plan.</param>
        /// <param name="mats">The material rows to plan from.</param>
        /// <param name="useOwn">True uses held materials first; false plans from scratch.</param>
        /// <param name="allowPromote">False buys every material outright: no Mystic Forge promotion steps.</param>
        /// <param name="heldItems">Item id -> count held (see <see cref="Tracker.Held"/>): with <paramref name="useOwn"/> a made part already held is
        /// not made again, and its parts are not bought.</param>
        public static CraftPlan For(RecipeNode node, IList<MaterialRow> mats, bool useOwn = true, bool allowPromote = true, IDictionary<int, long> heldItems = null)
        {
            var plan = new CraftPlan();
            var rows = new Dictionary<string, MaterialRow>();
            foreach (var m in mats) if (m.Key != null && !rows.ContainsKey(m.Key)) rows[m.Key] = m;
            var memo = new Dictionary<string, (double? Unit, bool Forge)>();

            // 1. Walk the tree: tracked leaves add up by key; untracked leaves are "get"; made parts become steps, deepest first.
            var need = new Dictionary<string, double>();
            var names = new Dictionary<string, string>();   // leaves without a row (a precursor) are named by the tree
            var other = new Dictionary<string, (long Qty, string Where)>();
            var made = new List<CraftStep>();
            void Leaf(RecipeNode n, RecipeNode _, long mult)
            {
                if (n.Key != null)
                {
                    need[n.Key] = need.Get(n.Key) + mult;
                    names[n.Key] = n.Name;
                }
                else if (n.Name != null) other[n.Name] = ((other.TryGetValue(n.Name, out var o) ? o.Qty : 0) + mult, n.Where);
            }
            var heldParts = useOwn && heldItems != null ? new Dictionary<int, long>(heldItems) : null;
            if (node.Made.Any())
            {
                foreach (var p in node.Made) RecipeTree.Walk(p, node, p.Qty, heldParts, Leaf, (n, mult) => AddMade(made, n.Name, n.Where, n.Forge, mult));
                var top = node.Alt && node.For != null ? node.For : node;
                AddMade(made, top.Name, node.Where ?? top.Where, node.Where != null ? node.Forge : top.Forge, 1);
            }
            else if (node.Key != null) Leaf(node, null, 1);

            // Held materials are used first, at every tier (a forged tier's 50-per-promotion included), so the plan is only what
            // this part still lacks. Held materials are not shared out between pieces here: this window plans one part.
            // Leaves that are not tracked count from the items the made parts above left.
            var held = rows.Keys.Union(need.Keys).ToDictionary(k => k, k => useOwn ? (double)Math.Max(0, RecipeTree.HeldOf(k, rows.Get(k), heldParts)) : 0.0);
            var used = new Dictionary<string, long>();
            double Take(string key, double qty, Dictionary<string, double> pool, Dictionary<string, long> log)
            {
                var use = Math.Min(pool.Get(key), qty);
                if (use <= 0) return qty;
                pool[key] -= use;
                if (log != null) log[key] = log.Get(key) + (long)Math.Round(use);
                return qty - use;
            }

            // "Buy everything" baseline: every tracked leaf not held at its buy price.
            var heldAll = new Dictionary<string, double>(held);
            var usedAll = new Dictionary<string, long>();
            foreach (var kv in need)
            {
                var lack = Take(kv.Key, kv.Value, heldAll, usedAll);
                if (rows.TryGetValue(kv.Key, out var r) && r.Tradable && r.Buy.HasValue) plan.BuyAll += lack * r.Buy.Value;
                else plan.Unpriced.Add(r?.Name ?? names.Get(kv.Key) ?? kv.Key);
            }

            // 2. Promotions, highest tier first, so a forged tier adds its 50-per-promotion to the tier below before that one is decided.
            // A promotion is planned only when whole promotions for what is short beat buying just that by SureMargin, with every
            // input at its full value: held inputs at their gold price, the rest at their own cheapest way. Spending less gold but
            // more held materials than that is a loss, not a gain. A smaller average gain is a suggestion.
            var promote = new List<CraftStep>();
            long stones = 0;
            for (var tier = 6; tier >= 2 && allowPromote; tier--)
                foreach (var key in need.Keys.Where(k => TierOf(k) == tier && !k.EndsWith("_dust")).ToList())
                {
                    var below = "t" + (tier - 1) + key.Substring(2);
                    var dust = "t" + tier + "_dust";
                    var belowUnit = Unit(below, rows, memo).Unit;
                    var dustEach = rows.TryGetValue(dust, out var dr) && dr.Tradable ? dr.Buy : null;
                    if (!belowUnit.HasValue || !dustEach.HasValue) continue;
                    var qty = Take(key, need[key], held, used);
                    if (qty <= 0) { need.Remove(key); continue; }
                    need[key] = qty;
                    var runs = (long)Math.Ceiling(qty / Net(tier) - 1e-9);
                    // Held inputs: what is held of the tier below beyond what is already asked of it.
                    var inBelow = 50.0 * runs;
                    var fromHeld = Math.Min(inBelow, Math.Max(0, held.Get(below) - need.Get(below)));
                    var heldEach = rows.TryGetValue(below, out var br) && br.Tradable && br.Buy.HasValue ? br.Buy.Value : belowUnit.Value;
                    var full = fromHeld * heldEach + (inBelow - fromHeld) * belowUnit.Value + 5.0 * runs * dustEach.Value + runs * BuyVsCraft.StoneCost(tier);
                    var buyEach = rows.TryGetValue(key, out var kr) && kr.Tradable ? kr.Buy : null;
                    if (buyEach.HasValue)
                    {
                        var buyCost = qty * buyEach.Value;
                        var gain = buyCost - full;
                        if (gain < BuyVsCraft.SureMargin * buyCost)
                        {
                            if (gain >= 0.5)
                                plan.Suggestions.Add(new CraftStep
                                {
                                    Kind = CraftStep.Promote, Key = key, Name = NameOf(key, rows), Qty = runs, Where = RecipeTree.ForgeOnly, Copper = gain,
                                    Note = Loc.F("craftsteps.note.instead", Text.N((long)Math.Ceiling(qty)), Math.Round(100 * gain / buyCost))
                                           + (fromHeld > 0 ? Loc.F("craftsteps.note.held", Text.N((long)fromHeld), NameOf(below, rows)) : "")
                                           + Loc.F("craftsteps.note.under", Math.Round(100 * BuyVsCraft.SureMargin)),
                                });
                            continue;
                        }
                    }
                    else if (!Unit(key, rows, memo).Forge) continue;
                    need.Remove(key);
                    need[below] = need.Get(below) + 50.0 * runs;
                    need[dust] = need.Get(dust) + 5.0 * runs;
                    stones += (tier - 1) * runs;
                    promote.Add(new CraftStep
                    {
                        Kind = CraftStep.Promote, Key = key, Name = NameOf(key, rows), Qty = runs, Where = RecipeTree.ForgeOnly,
                        Note = Loc.F("craftsteps.note.each", NameOf(below, rows), NameOf(key, rows), NameOf(dust, rows), tier - 1, Loc.Decimal(tier == 6 ? 6.91 : 18.51), Text.N((long)Math.Ceiling(qty))),
                    });
                }
            promote.Reverse();   // lowest tier first: its output feeds the next

            // 3. What is left is bought (trading post or vendor) or got.
            var buys = new List<CraftStep>();
            var gets = new List<CraftStep>();
            foreach (var kv in need.OrderBy(k => NameOf(k.Key, rows)))
            {
                var qty = (long)Math.Ceiling(Take(kv.Key, kv.Value, held, used) - 1e-9);
                if (qty <= 0) continue;
                rows.TryGetValue(kv.Key, out var r);
                if (kv.Key == "thermo" && r?.Buy != null && BuyVsCraft.ReagentVendor < r.Buy.Value)
                {
                    var c = qty * BuyVsCraft.ReagentVendor;
                    buys.Add(new CraftStep { Kind = CraftStep.Vendor, Key = kv.Key, Name = r.Name, Qty = qty, Copper = c, Where = Loc.T("craftsteps.at.craftsman"), Note = Loc.T("craftsteps.note.craftsman") });
                    plan.Cheapest += c;
                }
                else if (r != null && r.Tradable && r.Buy.HasValue)
                {
                    var c = qty * r.Buy.Value;
                    buys.Add(new CraftStep { Kind = CraftStep.Buy, Key = kv.Key, Name = r.Name, Qty = qty, Copper = c, Where = Loc.T("craftsteps.at.tp"), Note = used.Get(kv.Key) > 0 ? Loc.F("craftsteps.after", Text.N(used.Get(kv.Key))) : null });
                    plan.Cheapest += c;
                }
                else gets.Add(new CraftStep { Kind = CraftStep.Get, Key = kv.Key, Name = r?.Name ?? names.Get(kv.Key) ?? kv.Key, Qty = qty, Note = r?.Def?.How, Where = used.Get(kv.Key) > 0 ? Loc.F("craftsteps.after", Text.N(used.Get(kv.Key))) : null });
            }
            foreach (var kv in other.OrderBy(k => k.Key))
                gets.Add(new CraftStep { Kind = CraftStep.Get, Name = kv.Key, Qty = kv.Value.Qty, Where = kv.Value.Where });
            if (stones > 0)
            {
                plan.Shards = (stones + 9) / 10;
                buys.Add(new CraftStep { Kind = CraftStep.Vendor, Name = Names.Of("Philosopher's Stone"), Qty = stones, Where = Loc.T("craftsteps.at.miyani"), Note = Loc.F("craftsteps.note.shards", Text.N(plan.Shards)) });
            }

            // Held materials the plan uses beyond what buying everything uses went into promotions: count them at their gold price.
            foreach (var kv in used)
            {
                var extra = kv.Value - usedAll.Get(kv.Key);
                if (extra > 0 && rows.TryGetValue(kv.Key, out var hr) && hr.Tradable && hr.Buy.HasValue) plan.HeldInputs += extra * hr.Buy.Value;
            }

            plan.Steps.AddRange(buys.Where(s => s.Kind == CraftStep.Buy));
            plan.Steps.AddRange(buys.Where(s => s.Kind == CraftStep.Vendor));
            plan.Steps.AddRange(gets);
            plan.Steps.AddRange(promote);
            plan.Steps.AddRange(made);
            return plan;
        }

        /// <summary>Copper of one, the cheapest way, and whether that way is the forge promotion; Unit null without any price.</summary>
        private static (double? Unit, bool Forge) Unit(string key, Dictionary<string, MaterialRow> rows, Dictionary<string, (double?, bool)> memo)
        {
            if (memo.TryGetValue(key, out var hit)) return hit;
            memo[key] = (null, false);   // no loops
            rows.TryGetValue(key, out var r);
            double? buy = r != null && r.Tradable && r.Buy.HasValue ? r.Buy.Value : (double?)null;
            double? forge = null;
            var tier = TierOf(key);
            if (tier >= 2 && !key.EndsWith("_dust"))
            {
                var below = Unit("t" + (tier - 1) + key.Substring(2), rows, memo).Unit;
                var dust = rows.TryGetValue("t" + tier + "_dust", out var d) && d.Tradable ? d.Buy : null;
                if (below.HasValue && dust.HasValue) forge = (50.0 * below.Value + 5.0 * dust.Value + BuyVsCraft.StoneCost(tier)) / Net(tier);
            }
            // Forged only on a sure gain, as in the plan: a small average gain keeps the buy price.
            var res = forge.HasValue && (!buy.HasValue || buy.Value - forge.Value >= BuyVsCraft.SureMargin * buy.Value) ? (forge, true) : (buy, false);
            memo[key] = res;
            return res;
        }

        private static double Net(int tier) => tier == 6 ? BuyVsCraft.ForgeNet : BuyVsCraft.LowForgeNet;

        /// <summary>Tier of a fine-material key ("t5_blood" = 5), 0 for other keys.</summary>
        public static int TierOf(string key) =>
            key != null && key.Length > 3 && key[0] == 't' && key[2] == '_' && key[1] >= '1' && key[1] <= '6' ? key[1] - '0' : 0;

        private static string NameOf(string key, Dictionary<string, MaterialRow> rows) => rows.TryGetValue(key, out var r) && r.Name != null ? r.Name : key;

        /// <summary>A made part: the same part made in several places of the tree is one step.</summary>
        private static void AddMade(List<CraftStep> made, string name, string where, bool forge, long qty)
        {
            var kind = forge ? Loc.T("craftsteps.verb.forge") : Loc.T("craftsteps.verb.craft");
            var same = made.FirstOrDefault(s => s.Name == name && s.Where == where);
            if (same != null) { same.Qty += qty; return; }
            made.Add(new CraftStep { Kind = CraftStep.Make, Name = name, Where = where, Qty = qty, Note = kind });
        }
    }
}
