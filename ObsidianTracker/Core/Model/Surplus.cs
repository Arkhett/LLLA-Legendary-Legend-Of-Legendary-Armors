// Surplus: materials held beyond the set's need, their sell value and the conversions that use them.
// Used by the Materials tab.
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

        /// <summary>
        /// Spare per material, most valuable first, then by amount; info-only rows are left out. With <paramref name="of"/>, the model of
        /// <paramref name="mats"/>, the sets after it in the list take their share first: each is built from what the ones before it leave
        /// (<see cref="Tracker.BuildAll"/>), so the last of them with the material holds what is spare for all.
        /// </summary>
        public static List<Row> Rows(IEnumerable<MaterialRow> mats, TrackerModel of = null)
        {
            return mats.Where(m => !m.Def.InfoOnly && m.SetNeed > 0 && m.Have + m.Pending > m.SetNeed)
                .Select(m =>
                {
                    var spare = SpareOf(m, of);
                    return new Row { Mat = m, Spare = spare, SellGold = m.Tradable && (m.Order ?? m.Buy) is long o ? spare * o / 10000.0 : 0 };
                })
                .Where(r => r.Spare > 0)
                .OrderByDescending(r => r.SellGold).ThenByDescending(r => r.Spare).ToList();
        }

        /// <summary>
        /// Have + unopened - the whole set's need of <paramref name="m"/>; with <paramref name="of"/>, the model of <paramref name="m"/>, capped by
        /// what the last later set with the same material has spare (see <see cref="Rows"/>). Below 0 when short.
        /// </summary>
        public static long SpareOf(MaterialRow m, TrackerModel of = null)
        {
            var spare = m.Have + m.Pending - m.SetNeed;
            if (of == null) return spare;
            var id = Unified.IdOf(m.Def);
            var last = of.First.All.SkipWhile(x => x != of).Skip(1).Reverse()
                .Select(x => x.Mats.FirstOrDefault(r => !r.Def.InfoOnly && Unified.IdOf(r.Def) == id)).FirstOrDefault(r => r != null);
            return last == null ? spare : System.Math.Min(spare, System.Math.Max(0, last.Have + last.Pending - last.SetNeed));
        }

        /// <summary>One line: the spare amounts (top <paramref name="max"/>), their sell value, then the conversions; "" when nothing is spare. <paramref name="of"/> as in <see cref="Rows"/>.</summary>
        public static string Line(IList<MaterialRow> mats, int max = 6, TrackerModel of = null)
        {
            var rows = Rows(mats, of);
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
