// Buy-or-make comparison for fine materials and the Thermocatalytic Reagent vendor.
// Used by the material views and the craft step plan.
using System.Collections.Generic;
using System.Linq;

namespace LLLA.Core
{
    /// <summary>
    /// Buy or make, per ingredient, at trading post buy-order prices. T6 fine materials: the Mystic Forge promotion
    /// (50 T5 + 1 T6 + 5 Crystalline Dust + 5 Philosopher's Stone) gives 5-12 T6, 6.91 on average (wiki), so 5.91 net;
    /// the stones (10 per Spirit Shard) are priced at <see cref="Prices.Shard"/>. A promotion is costed as whole promotions for what is still short. Crystalline Dust is left out (its recipe takes Mystic Crystals).
    /// Every input is counted at its trading post price, also when held: a promotion that spends less gold can still use up
    /// materials worth more than it saves. The gain is an average over random yields, not a sure one.
    /// Thermocatalytic Reagent: master craftsmen sell 10 for 14s 96c.
    /// </summary>
    public static class BuyVsCraft
    {
        /// <summary>Net T6 gained per promotion: the 6.91 average yield minus the 1 that goes back in.</summary>
        public const double ForgeNet = 6.91 - 1;
        /// <summary>Copper each for Thermocatalytic Reagent from the master craftsman.</summary>
        public const double ReagentVendor = 149.6;
        /// <summary>
        /// Share of the buy cost a promotion must save to be planned. Yields are random (T6 gives 5-12), so a smaller average gain
        /// can turn into a loss: it is shown as a suggestion instead.
        /// </summary>
        public const double SureMargin = 0.10;

        /// <summary>T6 material key and the T5 key its promotion takes.</summary>
        public static readonly (string T6, string T5)[] Families =
        {
            ("t6_blood", "t5_blood"), ("t6_venom", "t5_venom"), ("t6_totem", "t5_totem"),
            ("t6_fang", "t5_fang"), ("t6_scale", "t5_scale"), ("t6_claw", "t5_claw"), ("t6_bone", "t5_bone"),
        };

        /// <summary>One ingredient with its buy price and its make price.</summary>
        public class Pick
        {
            /// <summary>The ingredient's material row.</summary>
            public MaterialRow Mat;
            /// <summary>Copper each to buy and to make.</summary>
            public double Buy, Make;
            /// <summary>The other way to get it: "forge from T5", "forge from T&lt;n&gt;" or "master craftsman vendor".</summary>
            public string How;
            /// <summary>True when the other way is a Mystic Forge promotion.</summary>
            public bool Forge => How != null && How.StartsWith("forge", System.StringComparison.Ordinal);
            /// <summary>The tier the promotion takes ("5" for "forge from T5").</summary>
            public string FromTier => How.Substring(How.Length - 1);
            /// <summary><see cref="How"/> in the language in use.</summary>
            public string HowText => Forge ? Loc.F("buyvscraft.how.forge", FromTier) : Loc.T("buyvscraft.how.vendor");
            /// <summary>The gift that takes this ingredient (e.g. Gift of Blood) and how many it takes; null/0 when no gift does.</summary>
            public string Gift;
            /// <summary>How many of the ingredient the gift takes; 0 when no gift does.</summary>
            public long GiftQty;
            /// <summary>True when making costs less than buying.</summary>
            public bool MakeIt => Make < Buy;
            /// <summary>
            /// A sure gain: the vendor (fixed price) is cheaper, or a promotion saves at least <see cref="SureMargin"/> of the buy
            /// price, as its yield is random.
            /// </summary>
            public bool Sure => MakeIt && (!Forge || Buy - Make >= SureMargin * Buy);
            /// <summary>A promotion cheaper on average but under the margin: a suggestion, buying stays the plan.</summary>
            public bool Suggest => MakeIt && !Sure;
            /// <summary>Copper saved per gift by taking the cheaper way (0 without a gift).</summary>
            public double GiftSaving => GiftQty * System.Math.Abs(Buy - Make);
        }

        /// <summary>The first "Gift of ..." in the recipe data that takes <paramref name="key"/>, with its amount.</summary>
        public static (string Gift, long Qty) GiftOf(Req req, string key)
        {
            (string, long) Find(IEnumerable<ForgeNode> nodes)
            {
                foreach (var f in nodes)
                {
                    var part = f.Name != null && f.Name.StartsWith("Gift of") ? f.Parts.FirstOrDefault(p => p.Key == key) : null;
                    if (part != null) return (f.Name, part.Qty);
                    var below = Find(f.Parts);
                    if (below.Item1 != null) return below;
                }
                return (null, 0);
            }
            return req == null ? (null, 0) : Find(req.Forge);
        }

        /// <summary><see cref="Picks(IList{MaterialRow})"/> with the gift each ingredient goes into, from <paramref name="req"/>.</summary>
        public static List<Pick> Picks(IList<MaterialRow> mats, Req req)
        {
            var picks = Picks(mats);
            foreach (var p in picks) (p.Gift, p.GiftQty) = GiftOf(req, p.Mat.Key);
            return picks;
        }

        /// <summary>Copper per net T6 from one promotion, its stones included; null without prices.</summary>
        public static double? ForgeCost(MaterialRow t5, MaterialRow dust) =>
            t5?.Buy == null || dust?.Buy == null ? (double?)null : (50.0 * t5.Buy.Value + 5.0 * dust.Buy.Value + StoneCost(6)) / ForgeNet;

        /// <summary>Philosopher's Stones one promotion to tier <paramref name="tier"/> takes (T6: 5, T5: 4 ... T2: 1).</summary>
        public static int Stones(int tier) => tier - 1;

        /// <summary>Copper of the stones of one promotion to tier <paramref name="tier"/>, at <see cref="Prices.Shard"/> per 10.</summary>
        public static double StoneCost(int tier) => Stones(tier) / 10.0 * Prices.Shard;

        /// <summary>
        /// Copper each when forging <paramref name="qty"/>: whole promotions only, so the cost of the last one is
        /// spread over what is needed, not over its full output. Without a quantity, the average per net item.
        /// </summary>
        public static double PerNeeded(double perRun, double net, double qty) =>
            qty <= 0 ? perRun / net : System.Math.Ceiling(qty / net - 1e-9) * perRun / qty;

        /// <summary>Each priced ingredient still short, with the buy price and the make price (copper each).</summary>
        public static List<Pick> Picks(IList<MaterialRow> mats) =>
            Families.Select(f => f.T6).Concat(new[] { "thermo" })
                .Select(k => PickFor(mats, k)).Where(p => p != null && p.Mat.Left > 0).ToList();

        /// <summary>Buy and make price of one material that has another way (T6 forge promotion, reagent vendor); null for others or without prices.</summary>
        public static Pick PickFor(IList<MaterialRow> mats, string key)
        {
            MaterialRow Row(string k) => mats.FirstOrDefault(m => m.Key == k);
            var row = Row(key);
            if (row?.Buy == null) return null;
            if (key == "thermo") return new Pick { Mat = row, Buy = row.Buy.Value, Make = ReagentVendor, How = "master craftsman vendor" };
            var fam = Families.FirstOrDefault(f => f.T6 == key);
            if (fam.T6 != null)
            {
                var make = ForgeCost(Row(fam.T5), Row("t6_dust"));
                return make == null ? null : new Pick { Mat = row, Buy = row.Buy.Value, Make = PerNeeded(make.Value * ForgeNet, ForgeNet, row.Left), How = "forge from T5" };
            }
            // T2-T5 (not dust): 50 of the tier below + 5 dust of the same tier gives 18.51 on average, so 17.51 net.
            if (key.Length > 3 && key[0] == 't' && key[2] == '_' && key[1] >= '2' && key[1] <= '5' && !key.EndsWith("_dust"))
            {
                var tier = key[1] - '0';
                var below = Row("t" + (tier - 1) + key.Substring(2));
                var dust = Row("t" + tier + "_dust");
                if (below?.Buy == null || dust?.Buy == null) return null;
                return new Pick { Mat = row, Buy = row.Buy.Value, Make = PerNeeded(50.0 * below.Buy.Value + 5.0 * dust.Buy.Value + StoneCost(tier), LowForgeNet, row.Left), How = "forge from T" + (tier - 1) };
            }
            return null;
        }

        /// <summary>Net gained per promotion of T2-T5 fine materials: the 18.51 average yield minus the 1 that goes back in.</summary>
        public const double LowForgeNet = 18.51 - 1;

        /// <summary>One line: per short ingredient, the cheaper way; "" without prices.</summary>
        public static string Line(IList<MaterialRow> mats)
        {
            var picks = Picks(mats);
            if (picks.Count == 0) return "";
            return Loc.F("buyvscraft.line", string.Join(", ", picks.Select(p =>
                p.Mat.Name + " " + (p.MakeIt ? Loc.F("buyvscraft.make", p.HowText, Ui0(p.Make), Ui0(p.Buy)) : Loc.F("buyvscraft.buy", Ui0(p.Buy), p.HowText, Ui0(p.Make))))));
        }

        /// <summary>Copper as "1g 23s 45c" (zero parts left out).</summary>
        private static string Ui0(double copper)
        {
            var c = (long)System.Math.Round(copper);
            long g = c / 10000, s = c / 100 % 100, k = c % 100;
            return Text.Coins(g > 0 ? Text.N(g) : null, s > 0 ? s : (long?)null, k > 0 || (g == 0 && s == 0) ? k : (long?)null);
        }
    }
}
