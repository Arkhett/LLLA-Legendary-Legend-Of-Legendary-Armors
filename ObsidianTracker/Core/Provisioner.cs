// Provisioner Tokens: the weekly vendor tabs, trade counting and the Today vendor line.
// Used by the Today tab's vendor planner.
using System;
using System.Collections.Generic;
using System.Linq;

namespace LLLA.Core
{
    /// <summary>
    /// Provisioner Tokens (wallet currency 29) from the weekly-limited vendor trades that take an account-bound material:
    /// the city provisioners and the Heart of Thorns material tabs, 7 trades per tab a week (weekly reset Monday 07:30 UTC).
    /// The API shows no vendor limits, so the trades made are counted by hand. Most
    /// materials here are account bound (no trading post price), but some are not (Lion's Arch takes 5 Globs of Ectoplasm,
    /// Black Citadel Large Skulls): the cheapest trade is the one paid with stock already held. Once the weekly tabs are spent,
    /// Rend Scorchmaul (Wizard's Tower) takes one Charged Quartz Crystal per token with no limit.
    /// </summary>
    public static class Provisioner
    {
        /// <summary>Wallet currency id of Provisioner Tokens.</summary>
        public const int Currency = 29;
        /// <summary>Trades allowed per tab and week.</summary>
        public const int PerTab = 7;
        /// <summary>Item id of Charged Quartz Crystal.</summary>
        public const int ChargedQuartz = 43772;
        /// <summary>Item id of Quartz Crystal (25 make one Charged Quartz Crystal).</summary>
        public const int QuartzCrystal = 43773;
        /// <summary>Waypoint chat code shown for Rend Scorchmaul (Wizard's Tower).</summary>
        public const string RendWp = "[&BB8OAAA=]";

        /// <summary>One weekly tab: id, vendor, map, waypoint code, the material it takes and how many per token.</summary>
        public class Tab
        {
            /// <summary>Tab id (also the trade counter key suffix), vendor name, map name, waypoint code and name of the material it takes.</summary>
            public string Id, Vendor, Map, Wp, ItemName;
            /// <summary>Item id of the material and how many of it one trade takes.</summary>
            public int ItemId, Need;
            /// <summary>Vendor name in the language in use.</summary>
            public string VendorLabel => Loc.Or("provisioner." + Id + ".vendor", Vendor);
            /// <summary>Map name in the language in use.</summary>
            public string MapLabel => Loc.Or("provisioner." + Id + ".map", Map);
        }

        /// <summary>Builds a <see cref="Tab"/>.</summary>
        private static Tab T(string id, string vendor, string map, string wp, int item, string name, int need = 1) =>
            new Tab { Id = id, Vendor = vendor, Map = map, Wp = wp, ItemId = item, ItemName = name, Need = need };

        /// <summary>The tabs paid with a material; the faction gear tabs are left out.</summary>
        public static readonly Tab[] Tabs =
        {
            T("bc", "Ash Legion Provisioner", "Black Citadel", "[&BKgDAAA=]", 19925, "Obsidian Shard"),
            T("dr", "Temple Quartermaster", "Divinity's Reach", "[&BP4EAAA=]", 46742, "Lump of Mithrillium"),
            T("hb", "Aym", "Hoelbrak", "[&BIYDAAA=]", 46745, "Spool of Thick Elonian Cord"),
            T("rs", "Synergetics Intern", "Rata Sum", "[&BLYEAAA=]", ChargedQuartz, "Charged Quartz Crystal"),
            T("gr", "Warden Eve", "The Grove", "[&BLsEAAA=]", 46744, "Glob of Elder Spirit Residue"),
            T("la", "Skritt Trader", "Lion's Arch", "[&BAwEAAA=]", 19721, "Glob of Ectoplasm", 5),
            T("vb", "Quartermaster Natomi", "Verdant Brink", "[&BN4HAAA=]", 74356, "Reclaimed Metal Plate"),
            T("ab", "Scavenger Rakatin", "Auric Basin", "[&BNYHAAA=]", 73537, "Auric Ingot"),
            T("td", "Supply Assistant", "Tangled Depths", "[&BMwHAAA=]", 72205, "Chak Egg"),
        };

        /// <summary>One tab this week.</summary>
        public class TabPlan
        {
            /// <summary>The tab.</summary>
            public Tab Tab;
            /// <summary>Trades left of <see cref="PerTab"/>.</summary>
            public int Left;
            /// <summary>Material held.</summary>
            public long Held;
            /// <summary>Trades that held stock pays for.</summary>
            public int Free;
        }

        /// <summary>
        /// Every tab with the trades left this week and the ones payable from <paramref name="items"/>, most free trades first
        /// (ties in <see cref="Tabs"/> order). <paramref name="traded"/> is this week's trade counts (<see cref="TrackerState.TradesFor"/>).
        /// </summary>
        public static List<TabPlan> Plan(IDictionary<int, long> items, IDictionary<string, int> traded) =>
            Tabs.Select((t, i) =>
                {
                    var left = Math.Max(0, PerTab - (traded != null && traded.TryGetValue(Key(t), out var n) ? n : 0));
                    var held = items != null && items.TryGetValue(t.ItemId, out var h) ? h : 0;
                    return (i, p: new TabPlan { Tab = t, Left = left, Held = held, Free = (int)Math.Min(left, held / t.Need) });
                })
                .OrderByDescending(x => x.p.Free).ThenBy(x => x.i).Select(x => x.p).ToList();

        /// <summary>Trade counter key of a tab.</summary>
        public static string Key(Tab t) => "prov:" + t.Id;

        /// <summary>The tab to trade at next: the one held stock pays for most; null when none is payable.</summary>
        public static TabPlan Next(List<TabPlan> plan) => plan.FirstOrDefault(p => p.Free > 0);

        /// <summary>
        /// Charged Quartz left for Rend once the Rata Sum tab has taken its share: the no-limit fallback.
        /// Quartz Crystals (25 make one Charged Quartz, once a day) are reported apart.
        /// </summary>
        public static long QuartzForRend(List<TabPlan> plan, IDictionary<int, long> items)
        {
            var held = items != null && items.TryGetValue(ChargedQuartz, out var q) ? q : 0;
            var rs = plan.FirstOrDefault(p => p.Tab.ItemId == ChargedQuartz);
            return Math.Max(0, held - (rs?.Free ?? 0));
        }

        /// <summary>
        /// One line: tokens held, trades payable this week from held stock (per map), then the Charged Quartz fallback.
        /// </summary>
        public static string Line(long tokens, IDictionary<int, long> items, IDictionary<string, int> traded)
        {
            var plan = Plan(items, traded);
            var free = plan.Where(p => p.Free > 0).ToList();
            var left = plan.Sum(p => p.Left);
            var week = free.Count == 0
                ? (left == 0 ? Loc.T("provisioner.week.used") : Loc.F("provisioner.week.none", left))
                : Loc.F("provisioner.week.free", free.Sum(p => p.Free), string.Join(", ", free.Select(p => p.Tab.MapLabel + " " + p.Free)));
            var quartz = QuartzForRend(plan, items);
            var crystals = items != null && items.TryGetValue(QuartzCrystal, out var c) ? c : 0;
            var rend = crystals >= 25 ? Loc.F("provisioner.rend.charge", RendWp, quartz, crystals / 25) : Loc.F("provisioner.rend", RendWp, quartz);
            return Loc.F("provisioner.line", tokens, week, rend);
        }

        /// <summary>The Today line, with a "Traded" button for the next tab when held stock pays for one.</summary>
        public static VendorLine Vendor(long tokens, IDictionary<int, long> items, IDictionary<string, int> traded)
        {
            var next = Next(Plan(items, traded));
            var t = next?.Tab;
            return new VendorLine
            {
                Text = Line(tokens, items, traded),
                Tip = Loc.T("provisioner.tip"),
                Button = t == null ? null : Loc.F("provisioner.traded", t.MapLabel),
                ButtonTip = t == null ? null : Loc.F("provisioner.traded.tip", t.VendorLabel, t.MapLabel, t.Wp, t.Need, Names.Item(t.ItemId, t.ItemName), next.Left, PerTab),
                Keys = t == null ? new string[0] : new[] { Key(t) },
            };
        }
    }
}
