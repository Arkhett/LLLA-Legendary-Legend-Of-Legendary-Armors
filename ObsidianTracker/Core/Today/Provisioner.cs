// Provisioner Tokens: the weekly vendor tabs, the trades held stock pays for and the Today vendor line.
// Used by the Today tab's vendor planner.
using System;
using System.Collections.Generic;
using System.Linq;

namespace LLLA.Core
{
    /// <summary>
    /// Provisioner Tokens (wallet currency 29) from the vendor trades that take a material: the city provisioners and
    /// the Heart of Thorns material tabs, 7 trades per tab a week (weekly reset Monday 07:30 UTC). The time-gated materials
    /// (<see cref="Tab.NoLimit"/>) have no weekly limit.
    /// The API shows no vendor limits, so the trades already made this week are not known. Most
    /// materials here are account bound (no trading post price), but some are not (Lion's Arch takes 5 Globs of Ectoplasm):
    /// the cheapest trade is the one paid with stock already held. Charged Quartz
    /// is not a tab: Rend Scorchmaul (Wizard's Tower) and the Rata Sum provisioner both take one per token with no limit.
    /// </summary>
    public static class Provisioner
    {
        /// <summary>Wallet currency id of Provisioner Tokens.</summary>
        public const int Currency = 29;
        /// <summary>Trades allowed per tab and week, unless the tab has no limit.</summary>
        public const int PerTab = 7;
        /// <summary>Item id of Charged Quartz Crystal.</summary>
        public const int ChargedQuartz = 43772;
        /// <summary>Item id of Quartz Crystal (25 make one Charged Quartz Crystal).</summary>
        public const int QuartzCrystal = 43773;
        /// <summary>Waypoint chat code shown for Rend Scorchmaul (Wizard's Tower).</summary>
        public const string RendWp = "[&BB8OAAA=]";

        /// <summary>One vendor tab: id, map, the material it takes and how many per token.</summary>
        public class Tab
        {
            /// <summary>Tab id and map name.</summary>
            public string Id, Map;
            /// <summary>Item id of the material and how many of it one trade takes.</summary>
            public int ItemId, Need;
            /// <summary>True for a time-gated material, which the vendor takes with no weekly limit.</summary>
            public bool NoLimit;
            /// <summary>Map name in the language in use.</summary>
            public string MapLabel => Loc.Or("provisioner." + Id + ".map", Map);
        }

        /// <summary>Builds a <see cref="Tab"/>.</summary>
        private static Tab T(string id, string map, int item, int need = 1, bool noLimit = false) =>
            new Tab { Id = id, Map = map, ItemId = item, Need = need, NoLimit = noLimit };

        /// <summary>The tabs paid with a material; the faction gear tabs and Rata Sum (Charged Quartz, see <see cref="QuartzForRend"/>) are left out.</summary>
        public static readonly Tab[] Tabs =
        {
            T("bc", "Black Citadel", 19925),   // Obsidian Shard
            T("dr", "Divinity's Reach", 46742, noLimit: true),   // Lump of Mithrillium
            T("hb", "Hoelbrak", 46745, noLimit: true),   // Spool of Thick Elonian Cord
            T("gr", "The Grove", 46744, noLimit: true),   // Glob of Elder Spirit Residue
            T("la", "Lion's Arch", 19721, 5),   // Glob of Ectoplasm
            T("vb", "Verdant Brink", 74356),   // Reclaimed Metal Plate
            T("ab", "Auric Basin", 73537),   // Auric Ingot
            T("td", "Tangled Depths", 72205),   // Chak Egg
        };

        /// <summary>One tab and what held stock pays for there.</summary>
        public class TabPlan
        {
            /// <summary>The tab.</summary>
            public Tab Tab;
            /// <summary>Trades that held stock pays for, up to <see cref="PerTab"/> where the tab has a limit.</summary>
            public int Free;
        }

        /// <summary>Every tab with the trades payable from <paramref name="items"/>, most first (ties in <see cref="Tabs"/> order).</summary>
        public static List<TabPlan> Plan(IDictionary<int, long> items) =>
            Tabs.Select(t =>
                {
                    var held = items != null && items.TryGetValue(t.ItemId, out var h) ? h : 0;
                    return new TabPlan { Tab = t, Free = (int)Math.Min(t.NoLimit ? int.MaxValue : PerTab, held / t.Need) };
                })
                .OrderByDescending(p => p.Free).ToList();

        /// <summary>
        /// Charged Quartz held, all of it for Rend: one token each, no limit.
        /// Quartz Crystals (25 make one Charged Quartz, once a day) are reported apart.
        /// </summary>
        public static long QuartzForRend(IDictionary<int, long> items) =>
            items != null && items.TryGetValue(ChargedQuartz, out var q) ? q : 0;

        /// <summary>
        /// One line: tokens held, trades payable from held stock (per map), then the Charged Quartz for Rend.
        /// </summary>
        public static string Line(long tokens, IDictionary<int, long> items)
        {
            var free = Plan(items).Where(p => p.Free > 0).ToList();
            var week = free.Count == 0
                ? Loc.T("provisioner.week.none")
                : Loc.F("provisioner.week.free", free.Sum(p => p.Free), string.Join(", ", free.Select(p => p.Tab.MapLabel + " " + p.Free)));
            var quartz = QuartzForRend(items);
            var crystals = items != null && items.TryGetValue(QuartzCrystal, out var c) ? c : 0;
            var rend = crystals >= 25 ? Loc.F("provisioner.rend.charge", RendWp, quartz, crystals / 25) : Loc.F("provisioner.rend", RendWp, quartz);
            return Loc.F("provisioner.line", tokens, week, rend);
        }

        /// <summary>The Today line, with the "Efficient trading" button.</summary>
        public static VendorLine Vendor(long tokens, IDictionary<int, long> items) => new VendorLine
        {
            Text = Line(tokens, items),
            Tip = Loc.T("provisioner.tip"),
            Shop = Loc.T("provisioner.shop"),
            ShopTip = Loc.T("provisioner.shop.tip"),
        };
    }
}
