// Map currency shortfalls and the one-line advice on which map to farm and what spare currency buys.
using System.Collections.Generic;
using System.Linq;

namespace LLLA.Core
{
    /// <summary>
    /// Secrets of the Obscure map currencies: 250 of each per Gift of Persistence, and 250 buys a Case / Pouch / Clot from the
    /// map's Astral Ward vendors. Ranks the maps by currency still short (unopened Large / Extra-Large ones counted) and says
    /// which one to farm and pick from a Hero's Choice chest, and where spare currency can buy a short Case / Pouch / Clot.
    /// </summary>
    public static class MapCurrency
    {
        /// <summary>Currency needed per Gift of Persistence or per Case / Pouch / Clot.</summary>
        public const int PerItem = 250;

        /// <summary>Currency material key, map, the item 250 of it buys, and that item's material key.</summary>
        public static readonly (string Key, string Map, string Item, string ItemKey)[] Maps =
        {
            ("static", "Skywatch", "Case of Captured Lightning", "lightning"),
            ("stardust", "Amnytas", "Pouch of Stardust", "pouch"),
            ("gasp", "Inner Nayos", "Clot of Congealed Screams", "clot"),
        };

        /// <summary>Currency short once unopened containers are counted (0 when covered).</summary>
        public static long Short(MaterialRow r) => r == null ? 0 : System.Math.Max(0, r.Left - r.Pending);

        /// <summary>Currency beyond the whole set's need (also with "farm only this piece"), unopened containers included; with <paramref name="of"/>, also beyond what the later sets need (<see cref="Surplus.SpareOf"/>).</summary>
        public static long Spare(MaterialRow r, TrackerModel of = null) => r == null ? 0 : System.Math.Max(0, Surplus.SpareOf(r, of));

        /// <summary>One line: currency short per map, the map to farm first, and spare currency that buys a short Case / Pouch / Clot. <paramref name="of"/> as in <see cref="Spare"/>.</summary>
        public static string Line(IList<MaterialRow> mats, TrackerModel of = null)
        {
            MaterialRow Row(string key) => mats.FirstOrDefault(m => m.Key == key);
            var rows = Maps.Select(x => (Map: Loc.Or("mapcurrency.map." + x.Key, x.Map), x.Item, Cur: Row(x.Key), Got: Row(x.ItemKey))).Where(x => x.Cur != null).ToList();
            if (rows.Count == 0) return "";
            var shorts = rows.Select(x => x.Map + " " + (Short(x.Cur) == 0 ? Loc.T("views.done") : Text.N(Short(x.Cur))));
            var worst = rows.OrderByDescending(x => Short(x.Cur)).First();
            var head = Loc.F("mapcurrency.short", string.Join(", ", shorts));
            var farm = Short(worst.Cur) == 0 ? Loc.T("mapcurrency.covered") : Loc.F("mapcurrency.farm", worst.Map);
            var buys = rows.Where(x => x.Got != null && x.Got.Left > 0 && Spare(x.Cur, of) >= PerItem)
                .Select(x => System.Math.Min(x.Got.Left, Spare(x.Cur, of) / PerItem) + " " + Loc.F("mapcurrency.fromSpare", Names.Of(x.Item), x.Cur.Name)).ToList();
            return head + "  |  " + farm + (buys.Count > 0 ? Loc.F("mapcurrency.buy", string.Join(", ", buys)) : "");
        }
    }
}
