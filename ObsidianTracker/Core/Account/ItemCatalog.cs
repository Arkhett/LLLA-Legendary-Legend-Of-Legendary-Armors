// Item and currency details for the guides, loaded from embedded items.json.
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

namespace LLLA.Core
{
    /// <summary>
    /// The details of every item and currency the guides show (embedded Data/shared/items.json), one entry per kind and id.
    /// The guides files keep only the ids; <see cref="GuideBook.Load(Stream, ItemCatalog)"/> fills in the rest from here.
    /// </summary>
    public class ItemCatalog
    {
        private readonly Dictionary<string, GuideItem> _byKey = new Dictionary<string, GuideItem>();

        /// <summary>The catalog with no entries; guide items keep what their own file says.</summary>
        public static ItemCatalog Empty => new ItemCatalog();

        /// <summary>Reads items.json: a list of items with id, kind (omitted for items), name, icon, rarity and chat_link.</summary>
        public static ItemCatalog Load(Stream s)
        {
            var catalog = new ItemCatalog();
            using (var r = new StreamReader(s))
            {
                var list = JsonConvert.DeserializeObject<List<GuideItem>>(r.ReadToEnd());
                if (list != null)
                    foreach (var x in list) catalog._byKey[Key(x)] = x;
            }
            return catalog;
        }

        private static string Key(GuideItem x) => (x.Kind ?? "item") + ":" + x.Id;

        /// <summary>
        /// Fills the name, icon and chat link that <paramref name="item"/> leaves out; what the item already has stays.
        /// The rarity is filled for mentions only: they colour the name by it, the item rows of a section do not.
        /// </summary>
        public void Fill(GuideItem item)
        {
            if (item == null || !_byKey.TryGetValue(Key(item), out var c)) return;
            if (string.IsNullOrEmpty(item.Name)) item.Name = c.Name;
            if (string.IsNullOrEmpty(item.Icon)) item.Icon = c.Icon;
            if (item is GuideMention && string.IsNullOrEmpty(item.Rarity)) item.Rarity = c.Rarity;
            if (string.IsNullOrEmpty(item.ChatLink)) item.ChatLink = c.ChatLink;
        }
    }
}
