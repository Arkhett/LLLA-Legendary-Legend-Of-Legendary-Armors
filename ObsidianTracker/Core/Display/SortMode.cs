// The "Sort" button cycle shared by the Pieces, Materials and History tabs.
using System;
using System.Collections.Generic;
using System.Linq;

namespace LLLA.Core
{
    /// <summary>
    /// The "Sort" button's cycle, shared by the Pieces (inside each piece), Materials and History tabs:
    /// Groups (the tab's own order) -> Gathered up -> Gathered down -> Cost up -> Cost down -> Name -> Groups again.
    /// With <see cref="WithPrice"/> (Materials tab), Current price up and down come right after Groups.
    /// Ties keep the tab's own order.
    /// </summary>
    public sealed class SortMode
    {
        /// <summary>Mode values; <c>Count</c> is the number of modes.</summary>
        public const int Groups = 0, GatheredUp = 1, GatheredDown = 2, CostUp = 3, CostDown = 4, Name = 5, PriceUp = 6, PriceDown = 7, Count = 8;

        private static readonly int[] Plain = { Groups, GatheredUp, GatheredDown, CostUp, CostDown, Name };
        private static readonly int[] Priced = { Groups, PriceUp, PriceDown, GatheredUp, GatheredDown, CostUp, CostDown, Name };

        /// <summary>The current mode, one of the constants.</summary>
        public int Mode = Groups;

        /// <summary>True where the list has trading post prices: the cycle then has the Current price modes.</summary>
        public bool WithPrice;

        /// <summary>Moves to the next mode; after Name it returns to Groups.</summary>
        public void Next()
        {
            var order = WithPrice ? Priced : Plain;
            Mode = order[(Array.IndexOf(order, Mode) + 1) % order.Length];
        }

        /// <summary>Button text without the arrow: "Sort: Groups", "Sort: Gathered", "Sort: Cost", "Sort: Current price", "Sort: Name".</summary>
        public string Label => Loc.F("sort.label", Mode == Groups ? Loc.T("sort.groups") : Mode <= GatheredDown ? Loc.T("sort.gathered")
            : Mode <= CostDown ? Loc.T("sort.cost") : Mode == Name ? Loc.T("sort.name") : Loc.T("sort.price"));

        /// <summary>True for ascending, false for descending, null for Groups and Name (no direction).</summary>
        public bool? Up => Mode == GatheredUp || Mode == CostUp || Mode == PriceUp ? true
            : Mode == GatheredDown || Mode == CostDown || Mode == PriceDown ? false : (bool?)null;

        /// <summary>
        /// <paramref name="rows"/> (already in the tab's own order) sorted by the current mode:
        /// <paramref name="gathered"/> is the share held (0-1), <paramref name="cost"/> the gold still to buy,
        /// <paramref name="price"/> today's price against the usual one (see <see cref="PriceHistory.Deviation"/>; null goes last both ways).
        /// </summary>
        public List<T> Apply<T>(IEnumerable<T> rows, Func<T, double> gathered, Func<T, double> cost, Func<T, string> name, Func<T, double?> price = null)
        {
            switch (Mode)
            {
                case GatheredUp: return rows.OrderBy(gathered).ToList();
                case GatheredDown: return rows.OrderByDescending(gathered).ToList();
                case CostUp: return rows.OrderBy(cost).ToList();
                case CostDown: return rows.OrderByDescending(cost).ToList();
                // by the alphabet of the language in use, so an accented first letter stays with its letter
                case Name: return rows.OrderBy(r => name(r) ?? "", StringComparer.Create(Loc.Culture, true)).ToList();
                case PriceUp:
                case PriceDown:
                    if (price == null) return rows.ToList();
                    var keyed = rows.Select(r => (Row: r, P: price(r))).ToList();
                    var known = keyed.Where(k => k.P.HasValue);
                    var sorted = Mode == PriceUp ? known.OrderBy(k => k.P.Value) : known.OrderByDescending(k => k.P.Value);
                    return sorted.Concat(keyed.Where(k => !k.P.HasValue)).Select(k => k.Row).ToList();
                default: return rows.ToList();
            }
        }
    }
}
