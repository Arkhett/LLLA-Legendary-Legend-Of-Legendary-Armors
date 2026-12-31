// Provisioner Tokens bought through the trading post: the cheapest gear and materials each vendor takes.
// The vendor data is embedded; the listings are read when the "Efficient trading" window opens.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace LLLA.Core
{
    /// <summary>
    /// The provisioners that take tradable items (embedded Data/shared/provisioners.json) and the cheapest way to pay them:
    /// the weekly weapon tabs, the daily vendors' gear, and the materials the daily vendors rotate.
    /// </summary>
    public static class ProvisionerShop
    {
        /// <summary>One accepted trade: item id, English name, how many of it one trade takes and the tokens it gives.</summary>
        public class Offer
        {
            /// <summary>Item id.</summary>
            public int Id;
            /// <summary>English item name.</summary>
            public string Name = "";
            /// <summary>Items per trade, and tokens per trade.</summary>
            public int Qty = 1, Tokens = 1;
        }

        /// <summary>One vendor tab with its trade limit.</summary>
        public class Vendor
        {
            /// <summary>Text key parts of the vendor and the map; vendor name, map name, waypoint code (null when unknown) and tab name (null when there is only one).</summary>
            public string Npc, MapKey, Name, Map, Wp, Tab;
            /// <summary>Trades allowed per week (weekly tabs) or day (daily vendors).</summary>
            public int Trades = 1;
            /// <summary>The gear it takes.</summary>
            public List<Offer> Offers = new List<Offer>();
            /// <summary>Names the tab in the saved "Done" marks: never translated.</summary>
            public string Key => Npc + "|" + MapKey + "|" + Tab;
            /// <summary>The vendor without its tab: the tabs of one vendor share its waypoint and its group in the list.</summary>
            public string Place => Npc + "|" + MapKey;
            /// <summary>Vendor name in the language in use.</summary>
            public string NameLabel => Loc.Or("provisioner." + Npc + ".vendor", Name);
            /// <summary>Map name in the language in use.</summary>
            public string MapLabel => Loc.Or("provisioner." + MapKey + ".map", Map);
            /// <summary>Tab name in the language in use; null when there is only one.</summary>
            public string TabLabel => Tab == null ? null : Loc.Or(TabKey, Tab);
            /// <summary>Text key of the tab name: "SCAR Camp" -> "provisioner.tab.scarcamp".</summary>
            internal string TabKey => "provisioner.tab." + Tab.Replace(" ", "").ToLowerInvariant();
        }

        /// <summary>Everything the vendors take.</summary>
        public class Book
        {
            /// <summary>Weekly weapon tabs, and daily vendors.</summary>
            public List<Vendor> Weekly = new List<Vendor>(), Daily = new List<Vendor>();
            /// <summary>The materials every daily vendor rotates; it shows a few of them each day.</summary>
            public List<Offer> Materials = new List<Offer>();

            /// <summary>Every item id to look up.</summary>
            public List<int> Ids() => Weekly.Concat(Daily).SelectMany(v => v.Offers).Concat(Materials).Select(o => o.Id).Distinct().ToList();
        }

        /// <summary>One sell listing: price of one in copper, and how many.</summary>
        public class Listing
        {
            /// <summary>Unit price in copper, and units listed.</summary>
            public long Price, Count;
        }

        /// <summary>One trading post read: sell listings, highest buy order and item details, each by item id.</summary>
        public class Market
        {
            /// <summary>Sell listings.</summary>
            public Dictionary<int, List<Listing>> Sells = new Dictionary<int, List<Listing>>();
            /// <summary>Highest buy order in copper; no entry when there is none.</summary>
            public Dictionary<int, long> Orders = new Dictionary<int, long>();
            /// <summary>Name in the client's language, icon and rarity; empty when they could not be read.</summary>
            public Dictionary<int, ItemInfo> Items = new Dictionary<int, ItemInfo>();
        }

        /// <summary>One purchase: what to buy, for which vendor and how many trades.</summary>
        public class Deal
        {
            /// <summary>The vendor; null for the materials all daily vendors share.</summary>
            public Vendor Vendor;
            /// <summary>What to buy.</summary>
            public Offer Offer;
            /// <summary>Trades it pays for.</summary>
            public int Trades;
            /// <summary>Copper for all of them.</summary>
            public long Copper;
            /// <summary>The units bought, as unit price and count; empty for a purchase read back from a done mark.</summary>
            public List<Listing> Units = new List<Listing>();
            /// <summary>Marked done by hand until the next reset; amount and price stay as they were then.</summary>
            public bool Done;
            /// <summary>
            /// Held units this purchase used when it was marked done: they are gone from the bags, but the account counts show
            /// them until a read newer than the trade, so no open purchase takes them (see <see cref="SpentStill"/>).
            /// </summary>
            public long Spent;
            /// <summary>When those units were spent (the last "Done" that used some).</summary>
            public DateTime SpentUtc;
            /// <summary>The held count of the item before the first of them was spent: a read that shows fewer already has the trade in it.</summary>
            public long SpentFrom;
            /// <summary>Items to buy.</summary>
            public int Count => Trades * Offer.Qty;
            /// <summary>Tokens received.</summary>
            public int Tokens => Trades * Offer.Tokens;
            /// <summary>Copper per token.</summary>
            public double PerToken => (double)Copper / Tokens;

            /// <summary>
            /// Copper for the cheapest <paramref name="units"/> of <see cref="Count"/>: what is left to buy when the rest is already held.
            /// Without the units bought (a done mark) every unit costs the same share.
            /// </summary>
            public long CopperFor(long units)
            {
                if (units >= Count) return Copper;
                if (units <= 0) return 0;
                if (Units.Sum(u => u.Count) != Count) return Copper * units / Count;
                long copper = 0;
                foreach (var u in Units.OrderBy(u => u.Price))
                {
                    var n = Math.Min(units, u.Count);
                    copper += n * u.Price;
                    units -= n;
                    if (units == 0) break;
                }
                return copper;
            }
        }

        /// <summary>
        /// The cheapest purchases, each list with the open ones first and the done ones last, both grouped by vendor
        /// (<see cref="Vendor.Place"/>): the vendor with the cheapest token first, and inside a vendor the cheapest token first.
        /// </summary>
        public class Result
        {
            /// <summary>Weekly weapon tabs, daily vendors' gear, and one trade of each rotating material.</summary>
            public List<Deal> Weekly = new List<Deal>(), Daily = new List<Deal>(), Materials = new List<Deal>();

            /// <summary>
            /// Marks a purchase done or open again and moves only that row; the others keep their order. A done one goes to the end
            /// of its list; an open one goes back after the last open row of its vendor, or after all the open rows. The same item
            /// of the same vendor stays one row: it joins the one already on that side, which keeps its place.
            /// </summary>
            public void Mark(Deal deal, bool done)
            {
                foreach (var list in new[] { Weekly, Daily, Materials })
                {
                    if (!list.Contains(deal)) continue;
                    var same = list.FirstOrDefault(d => d != deal && d.Done == done && d.Vendor == deal.Vendor && d.Offer.Id == deal.Offer.Id);
                    deal.Done = done;
                    list.Remove(deal);
                    if (same != null)
                    {
                        same.Trades += deal.Trades;
                        same.Copper += deal.Copper;
                        same.Units.AddRange(deal.Units);
                        if (deal.Spent > 0)
                        {
                            if (same.Spent == 0) same.SpentFrom = deal.SpentFrom;   // else the count before the first one stays
                            if (deal.SpentUtc > same.SpentUtc) same.SpentUtc = deal.SpentUtc;
                        }
                        same.Spent += deal.Spent;
                    }
                    else if (done) list.Add(deal);
                    else list.Insert(OpenPlace(list, deal), deal);
                }
            }

            /// <summary>
            /// Where an open row goes back: inside its vendor's open rows by price per token, or, when the vendor has none, where
            /// its vendor would come among the open vendors; never among the done rows.
            /// </summary>
            private static int OpenPlace(List<Deal> list, Deal deal)
            {
                var open = list.Where(d => !d.Done).ToList();
                var place = deal.Vendor?.Place;
                if (open.Any(d => d.Vendor?.Place == place))
                {
                    var next = open.FirstOrDefault(d => d.Vendor?.Place == place && d.PerToken > deal.PerToken);
                    return next != null ? list.IndexOf(next) : list.FindLastIndex(d => !d.Done && d.Vendor?.Place == place) + 1;
                }
                var after = open.FirstOrDefault(d => d.Vendor?.Place != place && open.Where(x => x.Vendor?.Place == d.Vendor?.Place).Min(x => x.PerToken) > deal.PerToken);
                return after != null ? list.IndexOf(list.First(d => !d.Done && d.Vendor?.Place == after.Vendor?.Place)) : open.Count;
            }

            internal static void Sort(List<Deal> list)
            {
                IEnumerable<Deal> Grouped(IEnumerable<Deal> deals) => deals.GroupBy(d => d.Vendor?.Place)
                    .Select(g => g.OrderBy(d => d.PerToken).ToList())
                    .OrderBy(g => g[0].PerToken)
                    .SelectMany(g => g);
                var sorted = Grouped(list.Where(d => !d.Done)).Concat(Grouped(list.Where(d => d.Done))).ToList();
                list.Clear();
                list.AddRange(sorted);
            }
        }

        /// <summary>A purchase marked done, as saved: the vendor's <see cref="Vendor.Key"/> (null for a material), the item, the trades and the copper paid.</summary>
        public class DoneDeal
        {
            /// <summary>Vendor key; null for the materials all daily vendors share.</summary>
            public string Vendor;
            /// <summary>Item id, and trades done.</summary>
            public int Id, Trades;
            /// <summary>Copper for all of them.</summary>
            public long Copper;
            /// <summary>Held units the purchase used (<see cref="Deal.Spent"/>), when, in Unix ms, and the held count before (<see cref="Deal.SpentFrom"/>).</summary>
            public long Spent, SpentMs, SpentFrom;
        }

        /// <summary>The embedded vendor data, read once; empty when the file is missing or broken.</summary>
        public static Book Data => _data.Value;

        private static readonly Lazy<Book> _data = new Lazy<Book>(Load);

        private static Book Load()
        {
            try
            {
                using (var s = typeof(ProvisionerShop).Assembly.GetManifestResourceStream(ModuleIds.DataResource + "shared.provisioners.json"))
                using (var r = s == null ? null : new StreamReader(s))
                    return r == null ? new Book() : JsonConvert.DeserializeObject<Book>(r.ReadToEnd(), Req.JsonSettings) ?? new Book();
            }
            catch (JsonException)
            {
                return new Book();
            }
        }

        /// <summary>
        /// The cheapest purchases from the sell listings by item id. Gear bought for one vendor is gone for the next one, so two
        /// vendors never count the same listing. Each vendor stays within its trades; items without enough listings are left out.
        /// The purchases marked <paramref name="done"/> come last and use up their vendor's trades.
        /// With <paramref name="orders"/> (the highest buy order per item) every unit costs that order instead: an order waits to
        /// be filled but no listing runs out, and items without a buy order are left out.
        /// </summary>
        public static Result Plan(Book book, IDictionary<int, List<Listing>> sells, IReadOnlyCollection<DoneDeal> done = null,
            IDictionary<int, long> orders = null)
        {
            done = done ?? new DoneDeal[0];
            var stock = sells.ToDictionary(kv => kv.Key, kv => Copy(kv.Value));
            List<Listing> AtOrder(Offer o) => orders.TryGetValue(o.Id, out var unit) && unit > 0 ? new List<Listing> { new Listing { Price = unit, Count = o.Qty } } : null;
            // the units of one trade of an offer: from what is still listed, or at the buy order
            List<Listing> Price(Offer o) => orders == null ? Cheapest(stock.Get(o.Id), o.Qty) : AtOrder(o);
            void Use(Offer o) { if (orders == null) Take(stock[o.Id], o.Qty); }
            var r = new Result();
            foreach (var (vendors, list) in new[] { (book.Weekly, r.Weekly), (book.Daily, r.Daily) })
                foreach (var v in vendors)
                {
                    var made = Made(v, v.Offers, done.Where(d => d.Vendor == v.Key));
                    list.AddRange(made);
                    list.AddRange(Buy(v, v.Trades - made.Sum(d => d.Trades), Price, Use));
                }
            r.Materials.AddRange(Made(null, book.Materials, done.Where(d => d.Vendor == null)));
            foreach (var o in book.Materials.Where(o => r.Materials.All(d => d.Offer != o)).ToList())
                if ((orders == null ? Cheapest(sells.Get(o.Id), o.Qty) : AtOrder(o)) is List<Listing> units)
                    r.Materials.Add(new Deal { Offer = o, Trades = 1, Copper = Copper(units), Units = units });
            foreach (var list in new[] { r.Weekly, r.Daily, r.Materials }) Result.Sort(list);
            return r;
        }

        /// <summary>The done purchases of one vendor (or of the materials); a mark whose item the vendor does not take is left out.</summary>
        private static List<Deal> Made(Vendor v, List<Offer> offers, IEnumerable<DoneDeal> done) =>
            done.Select(d => new Deal { Vendor = v, Offer = offers.FirstOrDefault(o => o.Id == d.Id), Trades = d.Trades, Copper = d.Copper, Done = true,
                    Spent = d.Spent, SpentUtc = Time.FromUnixMs(d.SpentMs), SpentFrom = d.SpentFrom })
                .Where(d => d.Offer != null && d.Trades > 0).ToList();

        /// <summary>
        /// <paramref name="trades"/> trades with one vendor, each paid with the offer that is cheapest per token at that point; one
        /// deal per item. <paramref name="price"/> gives one trade's units (null when it cannot be bought), <paramref name="use"/> spends it.
        /// </summary>
        private static IEnumerable<Deal> Buy(Vendor v, int trades, Func<Offer, List<Listing>> price, Action<Offer> use)
        {
            var deals = new List<Deal>();
            for (var i = 0; i < trades; i++)
            {
                Offer best = null;
                List<Listing> bestUnits = null;
                long bestPrice = 0;
                foreach (var o in v.Offers)
                {
                    if (!(price(o) is List<Listing> units)) continue;
                    var c = Copper(units);
                    if (best != null && c * best.Tokens >= bestPrice * o.Tokens) continue;
                    best = o;
                    bestUnits = units;
                    bestPrice = c;
                }
                if (best == null) break;
                use(best);
                var deal = deals.FirstOrDefault(d => d.Offer == best);
                if (deal == null) deals.Add(deal = new Deal { Vendor = v, Offer = best });
                deal.Trades++;
                deal.Copper += bestPrice;
                deal.Units.AddRange(bestUnits);
            }
            return deals;
        }

        /// <summary>
        /// The units the purchases still need when <paramref name="held"/> (item counts in the account) already covers some: an
        /// open purchase takes from the held items first, in list order; a done one takes nothing, and what it used
        /// (<see cref="Deal.Spent"/>) is off the counts while they are from <paramref name="heldUtc"/> before the trade could show.
        /// </summary>
        public static Dictionary<Deal, long> Held(Result plan, IDictionary<int, long> held, DateTime heldUtc)
        {
            var left = held == null ? new Dictionary<int, long>() : new Dictionary<int, long>(held);
            var all = plan.Weekly.Concat(plan.Materials).Concat(plan.Daily).ToList();
            foreach (var g in all.Where(d => d.Done && SpentStill(d, heldUtc)).GroupBy(d => d.Offer.Id))
            {
                // what the counts already lack since the first of these trades is gone from them: only the rest is taken off
                var rows = g.OrderBy(d => d.SpentUtc).ToList();
                var gone = Math.Max(0, rows[0].SpentFrom - left.Get(g.Key));
                foreach (var d in rows)
                {
                    left[g.Key] = left.Get(g.Key) - Math.Max(0, d.Spent - gone);
                    gone = Math.Max(0, gone - d.Spent);
                }
            }
            var r = new Dictionary<Deal, long>();
            foreach (var d in all.Where(d => !d.Done))
            {
                var n = Math.Min(left.Get(d.Offer.Id), d.Count);
                if (n <= 0) continue;
                r[d] = n;
                left[d.Offer.Id] -= n;
            }
            return r;
        }

        /// <summary>How long the API may still return account counts from before a trade (its inventory cache).</summary>
        public static readonly TimeSpan ApiCache = TimeSpan.FromMinutes(5);

        /// <summary>
        /// The held units a done purchase used are still in counts read at <paramref name="heldUtc"/>: a read from before the
        /// trade, a saved one or one the API cache may hold. Only a read later than that leaves them out by itself; inside it,
        /// <see cref="Held"/> still frees what a read already shows gone (<see cref="Deal.SpentFrom"/>).
        /// </summary>
        public static bool SpentStill(Deal d, DateTime heldUtc) => d.Spent > 0 && heldUtc <= d.SpentUtc + ApiCache;

        private static List<Listing> Copy(IEnumerable<Listing> listings) =>
            (listings ?? Enumerable.Empty<Listing>()).Where(l => l.Price > 0 && l.Count > 0).OrderBy(l => l.Price)
                .Select(l => new Listing { Price = l.Price, Count = l.Count }).ToList();

        /// <summary>The cheapest <paramref name="n"/> units, as unit price and count; null when fewer are listed.</summary>
        private static List<Listing> Cheapest(IEnumerable<Listing> listings, long n)
        {
            var r = new List<Listing>();
            foreach (var l in Copy(listings))
            {
                var units = Math.Min(n, l.Count);
                r.Add(new Listing { Price = l.Price, Count = units });
                n -= units;
                if (n == 0) return r;
            }
            return null;
        }

        private static long Copper(IEnumerable<Listing> units) => units.Sum(u => u.Price * u.Count);

        /// <summary>Removes the cheapest <paramref name="n"/> units.</summary>
        private static void Take(List<Listing> listings, long n)
        {
            foreach (var l in listings)
            {
                var units = Math.Min(n, l.Count);
                l.Count -= units;
                n -= units;
            }
        }
    }
}
