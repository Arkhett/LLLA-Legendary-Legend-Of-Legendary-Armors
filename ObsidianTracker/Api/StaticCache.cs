// Answers of the API that rarely change, kept in cache.json.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using LLLA.Core;

namespace LLLA.Api
{
    /// <summary>
    /// Achievement categories, achievement definitions, currency icons, item details and the last prices kept on disk (cache.json),
    /// dropped after three days so renamed or rebalanced entries come back fresh.
    /// </summary>
    internal sealed class StaticCache
    {
        private static readonly TimeSpan MaxAge = TimeSpan.FromDays(3);
        /// <summary>Bumped when the stored shape changes; a cache.json of another version is dropped.</summary>
        private const int CurrentVersion = 4;

        /// <summary>Shape version this cache was written with; see <see cref="CurrentVersion"/>.</summary>
        public int Version;
        /// <summary>When the cache was started, Unix milliseconds UTC.</summary>
        public long Created;
        /// <summary>All achievement categories; null until the first read.</summary>
        public List<AchCategory> Categories;
        /// <summary>Currency icon URLs by currency id; null until the first read.</summary>
        public Dictionary<int, string> CurrencyIcons;
        /// <summary>Achievement definitions by id.</summary>
        public Dictionary<int, AchDef> Achievements = new Dictionary<int, AchDef>();
        /// <summary>Item details by id.</summary>
        public Dictionary<int, ItemInfo> Items = new Dictionary<int, ItemInfo>();
        /// <summary>Language of <see cref="LocalNames"/> (a Gw2Sharp Locale name); null until a non-English read.</summary>
        public string LocalLang;
        /// <summary>Item, currency and achievement names in <see cref="LocalLang"/>, "item:id" / "wallet:id" / "ach:id" -> name.</summary>
        public Dictionary<string, string> LocalNames = new Dictionary<string, string>();
        /// <summary>Ids the API did not return, so they are not asked again.</summary>
        public HashSet<int> NoAchievement = new HashSet<int>(), NoItem = new HashSet<int>(), NoPrice = new HashSet<int>();

        /// <summary>Trading post prices of the last good price read, by item id; used when a later price read fails.</summary>
        public Dictionary<int, Price> LastPrices = new Dictionary<int, Price>();
        /// <summary>When <see cref="LastPrices"/> were read, Unix milliseconds UTC.</summary>
        public long LastPricesMs;

        [JsonIgnore] private string _path;

        /// <summary>Keeps the prices of a good read in place of the earlier ones.</summary>
        public void KeepPrices(Dictionary<int, Price> prices, DateTime nowUtc)
        {
            LastPrices = prices;
            LastPricesMs = Time.ToUnixMs(nowUtc);
        }

        /// <summary>
        /// The kept prices when they cover every one of <paramref name="ids"/> the trading post has, else null: an item left
        /// out would read as "not tradable".
        /// </summary>
        public Dictionary<int, Price> KeptPrices(IEnumerable<int> ids) =>
            LastPricesMs != 0 && ids.All(id => LastPrices.ContainsKey(id) || NoPrice.Contains(id)) ? LastPrices : null;

        /// <summary>Loads the cache at <paramref name="path"/>, or starts an empty one when it is missing, broken, of another version or too old.</summary>
        public static StaticCache Load(string path, DateTime nowUtc)
        {
            StaticCache c = null;
            try { if (File.Exists(path)) c = JsonConvert.DeserializeObject<StaticCache>(File.ReadAllText(path)); }
            catch (Exception) { c = null; } // a broken cache is only a slower refresh
            if (c == null || c.Version != CurrentVersion || nowUtc - Time.FromUnixMs(c.Created) > MaxAge)
                c = new StaticCache { Version = CurrentVersion, Created = Time.ToUnixMs(nowUtc) };
            c._path = path;
            return c;
        }

        /// <summary>Writes the cache back to the file it was loaded from.</summary>
        public void Save() => SafeFile.WriteAtomic(_path, JsonConvert.SerializeObject(this));
    }
}
