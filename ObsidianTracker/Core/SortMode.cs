// The "Sort" button cycle shared by the Pieces, Materials and History tabs.
using System;
using System.Collections.Generic;
using System.Linq;

namespace LLLA.Core
{
    /// <summary>
    /// The "Sort" button's cycle, shared by the Pieces (inside each piece), Materials and History tabs:
    /// Groups (the tab's own order) -> Gathered up -> Gathered down -> Cost up -> Cost down -> Name -> Groups again.
    /// Ties keep the tab's own order.
    /// </summary>
    public sealed class SortMode
    {
        /// <summary>Mode values in cycle order; <c>Count</c> is the number of modes.</summary>
        public const int Groups = 0, GatheredUp = 1, GatheredDown = 2, CostUp = 3, CostDown = 4, Name = 5, Count = 6;

        /// <summary>The current mode, one of the constants.</summary>
        public int Mode = Groups;

        /// <summary>Moves to the next mode; after Name it returns to Groups.</summary>
        public void Next() => Mode = (Mode + 1) % Count;

        /// <summary>Button text without the arrow: "Sort: Groups", "Sort: Gathered", "Sort: Cost", "Sort: Name".</summary>
        public string Label => Loc.F("sort.label", Mode == Groups ? Loc.T("sort.groups") : Mode <= GatheredDown ? Loc.T("sort.gathered") : Mode <= CostDown ? Loc.T("sort.cost") : Loc.T("sort.name"));

        /// <summary>True for ascending, false for descending, null for Groups and Name (no direction).</summary>
        public bool? Up => Mode == GatheredUp || Mode == CostUp ? true : Mode == GatheredDown || Mode == CostDown ? false : (bool?)null;

        /// <summary>
        /// <paramref name="rows"/> (already in the tab's own order) sorted by the current mode:
        /// <paramref name="gathered"/> is the share held (0-1), <paramref name="cost"/> the gold still to buy.
        /// </summary>
        public List<T> Apply<T>(IEnumerable<T> rows, Func<T, double> gathered, Func<T, double> cost, Func<T, string> name)
        {
            switch (Mode)
            {
                case GatheredUp: return rows.OrderBy(gathered).ToList();
                case GatheredDown: return rows.OrderByDescending(gathered).ToList();
                case CostUp: return rows.OrderBy(cost).ToList();
                case CostDown: return rows.OrderByDescending(cost).ToList();
                case Name: return rows.OrderBy(r => name(r) ?? "", StringComparer.OrdinalIgnoreCase).ToList();
                default: return rows.ToList();
            }
        }
    }
}
