// Material groups: the ids the data, the filters and the colours go by, and the label shown for each.
namespace LLLA.Core
{
    /// <summary>
    /// The material groups. The ids are the "group" values of req.json: code compares ids, only <see cref="Label"/> gives
    /// the text on screen.
    /// </summary>
    public static class MatGroup
    {
        /// <summary>The filter that shows every group; no material has it.</summary>
        public const string All = "All";
        /// <summary>Bought on the trading post; farmed; farmed with a daily or weekly limit; crafted.</summary>
        public const string Buy = "Buy", Farm = "Farm", Gated = "Farm (time-gated)", Craft = "Craft";

        /// <summary>The filter buttons in order: <see cref="All"/>, then every group.</summary>
        public static readonly string[] Filters = { All, Buy, Farm, Gated, Craft };

        /// <summary>Whether <paramref name="filter"/> shows a material of <paramref name="group"/> (null: a material the set does not track).</summary>
        public static bool Shows(string filter, string group) => filter == All || group == filter;

        /// <summary>The text of group <paramref name="id"/> in the language in use; an unknown id is shown as it is.</summary>
        public static string Label(string id)
        {
            switch (id)
            {
                case All: return Loc.T("group.all");
                case Buy: return Loc.T("group.buy");
                case Farm: return Loc.T("group.farm");
                case Gated: return Loc.T("group.gated");
                case Craft: return Loc.T("group.craft");
                default: return id;
            }
        }
    }
}
