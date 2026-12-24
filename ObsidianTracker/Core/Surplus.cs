// Surplus: materials held beyond the set's need, their sell value and the conversions that use them.
// Used by the Materials tab and the Today tab.
using System.Collections.Generic;
using System.Linq;

namespace LLLA.Core
{
    /// <summary>
    /// Materials held beyond what the remaining pieces need (unopened containers counted): what is spare, what the tradable
    /// spare sells for at buy-order prices, and the conversions that turn spare into something still short.
    /// Spare is always measured against the whole set (<see cref="MaterialRow.SetNeed"/>), also with "farm only this piece".
    /// </summary>
    public static class Surplus
    {
        /// <summary>One spare material.</summary>
        public class Row
        {
            /// <summary>The material row.</summary>
            public MaterialRow Mat;
            /// <summary>The spare amount.</summary>
            public long Spare;
            /// <summary>Gold the tradable spare sells for.</summary>
            public double SellGold;
        }

        /// <summary>Spare per material, most valuable first, then by amount; info-only rows are left out.</summary>
        public static List<Row> Rows(IEnumerable<MaterialRow> mats) =>
            mats.Where(m => !m.Def.InfoOnly && m.SetNeed > 0 && m.Have + m.Pending > m.SetNeed)
                .Select(m =>
                {
                    var spare = m.Have + m.Pending - m.SetNeed;
                    return new Row { Mat = m, Spare = spare, SellGold = m.Tradable && (m.Order ?? m.Buy) is long o ? spare * o / 10000.0 : 0 };
                })
                .OrderByDescending(r => r.SellGold).ThenByDescending(r => r.Spare).ToList();

        /// <summary>One line: the spare amounts (top <paramref name="max"/>), their sell value, then the conversions; "" when nothing is spare.</summary>
        public static string Line(IList<MaterialRow> mats, int max = 6)
        {
            var rows = Rows(mats);
            if (rows.Count == 0) return "";
            var list = rows.Take(max).Select(r => Text.N(r.Spare) + " " + r.Mat.Name).ToList();
            if (rows.Count > max) list.Add(Loc.F("surplus.more", rows.Count - max));
            var gold = rows.Sum(r => r.SellGold);
            var text = Loc.F("surplus.line", string.Join(", ", list)) + (gold >= 1 ? Loc.F("surplus.sells", Text.N((long)gold)) : "");
            var conv = MapCurrency.Maps
                .Select(x => (x.Item, Cur: rows.FirstOrDefault(r => r.Mat.Key == x.Key)))
                .Where(x => x.Cur != null && x.Cur.Spare >= MapCurrency.PerItem)
                .Select(x => x.Cur.Spare / MapCurrency.PerItem + " " + Names.Of(x.Item)).ToList();
            return conv.Count > 0 ? text + Loc.F("surplus.buys", string.Join(", ", conv)) : text;
        }
    }
}
