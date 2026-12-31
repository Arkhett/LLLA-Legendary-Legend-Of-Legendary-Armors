// The module-wide choice between buy-order and instant-buy prices.
using System.Collections.Generic;

namespace LLLA.Core
{
    /// <summary>
    /// Which trading post price counts as "buy": the highest buy order (wait for it to fill) or the lowest sell listing
    /// (buy instantly). One switch for the whole module; every cost and total reads <see cref="MaterialRow.Buy"/>.
    /// </summary>
    public static class Prices
    {
        /// <summary>True: instant buy (sell listings). The module keeps it in step with its "InstantPrices" setting.</summary>
        public static bool Instant;

        /// <summary>Flips the module setting (set by the module; the UI switch calls it).</summary>
        public static System.Action Toggle;

        /// <summary>Raised after <see cref="Set"/> changes the mode (open windows redraw).</summary>
        public static event System.Action Changed;

        /// <summary>Switches the mode and raises <see cref="Changed"/> when it differs.</summary>
        public static void Set(bool instant)
        {
            if (Instant == instant) return;
            Instant = instant;
            Changed?.Invoke();
        }

        /// <summary>
        /// Copper one Spirit Shard counts as (the user's "Spirit Shard value" setting, 0 by default). Philosopher's Stones,
        /// 10 per shard, are priced from it in every promotion cost.
        /// </summary>
        public static double Shard { get; private set; }

        /// <summary>Sets <see cref="Shard"/> and raises <see cref="Changed"/> when it differs.</summary>
        public static void SetShard(double copper)
        {
            if (Shard == copper) return;
            Shard = copper;
            Changed?.Invoke();
        }

        /// <summary>"instant buy" or "buy order", for labels.</summary>
        public static string Word => Instant ? Loc.T("prices.word.instant") : Loc.T("prices.word.order");
        /// <summary>Plural form of <see cref="Word"/>.</summary>
        public static string Words => Instant ? Loc.T("prices.word.instant") : Loc.T("prices.words.order");

        /// <summary>A unit price as the API gives it: 0 means no order or listing, so it becomes null.</summary>
        public static long? Unit(long? price) => price > 0 ? price : null;

        /// <summary>The buy price for the current mode: the sell listing when instant (buy order if there is none), else the buy order.</summary>
        public static long? Pick(long? order, long? sell) => Instant ? sell ?? order : order;

        /// <summary>Sets every row's <see cref="MaterialRow.Buy"/> and gold left for the current mode.</summary>
        public static void Apply(IEnumerable<MaterialRow> rows)
        {
            if (rows == null) return;
            foreach (var r in rows)
            {
                r.Buy = Pick(r.Order, r.Sell);
                r.GoldLeft = r.Buy.HasValue && r.Buy != 0 && r.Left != 0 ? Text.Gold(r.Left * r.Buy.Value) : 0;
            }
        }
    }
}
