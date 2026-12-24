// Mystic Clover vendors with weekly and daily trade caps, and the Today line that counts the trades.
using System;
using System.Collections.Generic;
using System.Linq;

namespace LLLA.Core
{
    /// <summary>
    /// Mystic Clover vendors with a weekly cap (weekly reset Monday 07:30 UTC), as a checklist of trades counted by hand
    /// (the API shows no vendor limits). BUY-4373 in the fractal lobby is also held to 2 a day (the wiki gives only 10 a week).
    /// Lyhr (Wizard's Tower) and Ward Crafter Lucirae (Lowland Shore) sell at Miyani's price with no cap: the fallback once the caps are spent.
    /// </summary>
    public static class Clovers
    {
        /// <summary>Item id of the Mystic Clover.</summary>
        public const int Clover = 19675;
        private const int Ecto = 19721, Coin = 19976, Obsidian = 19925;

        /// <summary>One cost part: an item or a wallet currency.</summary>
        public class Cost
        {
            /// <summary>True for a wallet currency, false for an item.</summary>
            public bool Wallet;
            /// <summary>Item id or wallet currency id.</summary>
            public int Id;
            /// <summary>Amount per clover.</summary>
            public int N;
        }

        /// <summary>One capped vendor.</summary>
        public class Source
        {
            /// <summary>Short key of the source, used in the saved weekly count key ("clover:" + Id).</summary>
            public string Id;
            /// <summary>Short name.</summary>
            public string Name;
            /// <summary>Location, with waypoint code.</summary>
            public string Where;
            /// <summary>Weekly cap; 0 = none.</summary>
            public int WeekCap;
            /// <summary>Name and place in the language in use.</summary>
            public string Label => Loc.Or("clovers." + Id, Name);
            /// <summary>Place in the language in use.</summary>
            public string WhereLabel => Loc.Or("clovers." + Id + ".where", Where);
            /// <summary>Daily cap; 0 = none.</summary>
            public int DayCap;
            /// <summary>Cost per clover.</summary>
            public Cost[] Costs;
        }

        private static Cost I(int id, int n) => new Cost { Id = id, N = n };
        private static Cost W(int id, int n) => new Cost { Wallet = true, Id = id, N = n };

        /// <summary>The capped vendors, in the order shown.</summary>
        public static readonly Source[] Sources =
        {
            new Source { Id = "miyani", Name = "Miyani", Where = "Trader's Forum, Lion's Arch [&BBAEAAA=] (cap shared with the Mystic Forge Attendants)",
                         WeekCap = 10, Costs = new[] { I(Coin, 3), I(Obsidian, 3), W(23, 3), I(Ecto, 5) } },
            new Source { Id = "fractal", Name = "Fractals", Where = "BUY-4373, Mistlock Observatory", WeekCap = 10, DayCap = 2,
                         Costs = new[] { I(Ecto, 2), I(Coin, 2), W(23, 2), W(7, 150) } },
            new Source { Id = "aerodrome", Name = "Aerodrome", Where = "Manfred Njallson, Lion's Arch Aerodrome [&BCAJAAA=]", WeekCap = 15,
                         Costs = new[] { I(Ecto, 2), I(Coin, 2), W(23, 2), W(28, 30) } },
            new Source { Id = "dugan", Name = "WvW", Where = "Dugan, WvW start areas", WeekCap = 5,
                         Costs = new[] { I(Ecto, 2), I(Coin, 2), W(15, 10), W(26, 20) } },
            new Source { Id = "league", Name = "PvP", Where = "League Vendor, Heart of the Mists [&BNgJAAA=]", WeekCap = 5,
                         Costs = new[] { W(30, 5), I(Ecto, 2), I(Coin, 2), W(23, 2) } },
        };

        /// <summary>Key of a vendor's weekly trade count in the traded map.</summary>
        public static string WeekKey(Source s) => "clover:" + s.Id;
        /// <summary>Key of a vendor's trade count for one UTC day.</summary>
        public static string DayKey(Source s, DateTime nowUtc) => WeekKey(s) + "@" + Time.UtcDay(nowUtc);

        /// <summary>Clovers still to buy from a vendor now: its weekly cap left, held to its daily cap left when it has one.</summary>
        public static int Left(Source s, IDictionary<string, int> traded, DateTime nowUtc)
        {
            int Got(string k) => traded != null && traded.TryGetValue(k, out var n) ? n : 0;
            var left = Math.Max(0, s.WeekCap - Got(WeekKey(s)));
            return s.DayCap > 0 ? Math.Min(left, Math.Max(0, s.DayCap - Got(DayKey(s, nowUtc)))) : left;
        }

        /// <summary>How many clovers held stock pays for at this vendor alone (vendors share ecto, coins and shards).</summary>
        public static long Payable(Source s, AccountData acc) =>
            s.Costs.Min(c => (c.Wallet ? acc.Wallet.Get(c.Id) : acc.Items.Get(c.Id)) / c.N);

        /// <summary>The vendor to buy from next: the first one in list order with a clover left now that stock pays for; null for none.</summary>
        public static Source Next(AccountData acc, IDictionary<string, int> traded, DateTime nowUtc) =>
            Sources.FirstOrDefault(s => Left(s, traded, nowUtc) > 0 && Payable(s, acc) > 0);

        /// <summary>
        /// The Today line: clovers held, each vendor's count this week, and a "Bought" button for the next one.
        /// Prices are paid from <paramref name="spare"/> (<see cref="Tracker.Spare"/>, default <paramref name="acc"/>).
        /// </summary>
        public static VendorLine Vendor(AccountData acc, IDictionary<string, int> traded, DateTime nowUtc, AccountData spare = null)
        {
            var pay = spare ?? acc;
            int Got(string k) => traded != null && traded.TryGetValue(k, out var n) ? n : 0;
            var parts = Sources.Select(s =>
            {
                var t = s.Label + " " + Math.Min(Got(WeekKey(s)), s.WeekCap) + "/" + s.WeekCap;
                return s.DayCap > 0 && Got(WeekKey(s)) < s.WeekCap ? t + " " + Loc.F("clovers.today", Math.Min(Got(DayKey(s, nowUtc)), s.DayCap), s.DayCap) : t;
            });
            var next = Next(pay, traded, nowUtc);
            return new VendorLine
            {
                Text = Loc.F("clovers.line", acc.Items.Get(Clover), string.Join(", ", parts)),
                Tip = string.Join("\n", Sources.Select(s => s.DayCap > 0
                        ? Loc.F("clovers.tip.capDay", s.Label, s.WhereLabel, s.WeekCap, s.DayCap)
                        : Loc.F("clovers.tip.cap", s.Label, s.WhereLabel, s.WeekCap)))
                    + "\n" + Loc.T("clovers.tip.noCap"),
                Button = next == null ? null : Loc.F("clovers.bought", next.Label),
                ButtonTip = next == null ? null : Loc.F("clovers.bought.tip", next.WhereLabel, Left(next, traded, nowUtc), Payable(next, pay)),
                Keys = next == null ? new string[0]
                    : next.DayCap > 0 ? new[] { WeekKey(next), DayKey(next, nowUtc) } : new[] { WeekKey(next) },
            };
        }
    }
}
