// Trading post listings for the "Efficient trading" window, read when it opens.
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Gw2Sharp.WebApi;
using LLLA.Core;

namespace LLLA.Api
{
    /// <summary>Reads the listings and the details of everything the provisioners take.</summary>
    internal static class ProvisionerReader
    {
        private static readonly Blish_HUD.Logger Logger = Blish_HUD.Logger.GetLogger(typeof(ProvisionerReader));

        /// <summary>
        /// The sell listings at this moment, the highest buy order per item (left out when there is none), and the items by id
        /// (name in the client's language, icon, rarity). A failed listings read throws; without the item details the rows keep
        /// their English names.
        /// </summary>
        public static async Task<ProvisionerShop.Market> ReadAsync(IGw2WebApiClient api)
        {
            var ids = ProvisionerShop.Data.Ids();
            var listings = await api.V2.Commerce.Listings.ManyAsync(ids).ConfigureAwait(false);
            var sells = listings.ToDictionary(x => x.Id,
                x => x.Sells.Select(l => new ProvisionerShop.Listing { Price = l.UnitPrice, Count = l.Quantity }).ToList());
            var orders = listings.Where(x => x.Buys.Any()).ToDictionary(x => x.Id, x => (long)x.Buys.Max(l => l.UnitPrice));
            var items = new Dictionary<int, ItemInfo>();
            try
            {
                foreach (var i in await api.V2.Items.ManyAsync(ids).ConfigureAwait(false)) items[i.Id] = Gw2Map.Item(i);
            }
            catch (System.Exception e)
            {
                Logger.Warn(e, "Item details could not be read; the English names stay");
            }
            return new ProvisionerShop.Market { Sells = sells, Orders = orders, Items = items };
        }
    }
}
