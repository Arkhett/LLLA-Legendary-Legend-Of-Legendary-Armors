// Plain data holders for what one refresh reads from the account and the game API.
// Filled by the API reader; read by the tracker and the views.
using System;
using System.Collections.Generic;

namespace LLLA.Core
{
    /// <summary>Everything read from the player's account in one refresh.</summary>
    public class AccountData
    {
        /// <summary>Amount per wallet currency id (id 1 is coins, in copper).</summary>
        public Dictionary<int, long> Wallet = new Dictionary<int, long>();
        /// <summary>Item counts summed over material storage, bank, shared slots and every character's bags.</summary>
        public Dictionary<int, long> Items = new Dictionary<int, long>();
        /// <summary>The same counts split by place: "Material storage", "Bank", "Shared slots" or a character name.</summary>
        public Dictionary<int, Dictionary<string, long>> Where = new Dictionary<int, Dictionary<string, long>>();
        /// <summary>Highest rating per crafting discipline over all characters.</summary>
        public Dictionary<string, int> Crafting = new Dictionary<string, int>();
        /// <summary>Mastery id -> level reached as the API reports it (the first level is 0).</summary>
        public Dictionary<int, int> Masteries = new Dictionary<int, int>();
        /// <summary>Mastery points earned and spent per region.</summary>
        public List<MasteryTotal> MasteryTotals = new List<MasteryTotal>();
        /// <summary>Item ids unlocked in the Legendary Armory.</summary>
        public List<int> ArmoryIds = new List<int>();
        /// <summary>Copies held in the Legendary Armory by item id; an id only in <see cref="ArmoryIds"/> (data saved without counts) has one.</summary>
        public Dictionary<int, int> ArmoryCounts = new Dictionary<int, int>();

        /// <summary>Copies of the item in the Legendary Armory; 0 when it is not unlocked there.</summary>
        public int ArmoryCount(int id) => ArmoryCounts.TryGetValue(id, out var n) && n > 0 ? n : ArmoryIds.Contains(id) ? 1 : 0;

        /// <summary>Item ids worn by any character, every equipment tab included; not in <see cref="Items"/>, so nothing counts them as materials.</summary>
        public HashSet<int> Equipped = new HashSet<int>();
        /// <summary>Map chests the account has opened (/v2/account/mapchests).</summary>
        public List<string> MapChests = new List<string>();
        /// <summary>Wardrobe skins the account has unlocked (/v2/account/skins).</summary>
        public HashSet<int> Skins = new HashSet<int>();
        /// <summary>Ranked league standing of the latest season played (/v2/pvp/standings); null when the optional pvp permission is not allowed.</summary>
        public PvpLeague Pvp;
        /// <summary>
        /// Trading post counts by item id: units in open buy orders, and units waiting for pickup; null when the optional tradingpost
        /// permission is not allowed. Shown only: nothing counts them as held.
        /// </summary>
        public Dictionary<int, long> OnOrder, ToCollect;
        /// <summary>Raid encounters killed since the weekly reset (/v2/account/raids); null when no task needs them or the read failed.</summary>
        public HashSet<string> Raids;

        /// <summary>Adds <paramref name="count"/> of item <paramref name="id"/> to <see cref="Items"/> and, when a place is given and the count is positive, to <see cref="Where"/>; id 0 is ignored.</summary>
        public void AddItem(int id, long count, string place = null)
        {
            if (id == 0) return;
            Items[id] = Items.Get(id) + count;
            if (place == null || count <= 0) return;
            if (!Where.TryGetValue(id, out var at)) Where[id] = at = new Dictionary<string, long>();
            at[place] = at.Get(place) + count;
        }

        /// <summary>A copy that shares every field but <see cref="Items"/> and <see cref="Wallet"/>, which take the given counts (see <see cref="Tracker.Spare"/>).</summary>
        public AccountData WithCounts(Dictionary<int, long> items, Dictionary<int, long> wallet)
        {
            var a = (AccountData)MemberwiseClone();
            a.Items = items;
            a.Wallet = wallet;
            return a;
        }

        /// <summary>Keeps the highest rating seen for a crafting discipline.</summary>
        public void AddCrafting(string discipline, int rating) => Crafting[discipline] = Math.Max(Crafting.Get(discipline), rating);
    }

    /// <summary>Mastery points of one region.</summary>
    public class MasteryTotal
    {
        /// <summary>Region name.</summary>
        public string Region;
        /// <summary>Mastery points earned in the region.</summary>
        public int Earned;
        /// <summary>Mastery points spent in the region.</summary>
        public int Spent;
    }
    /// <summary>Ranked standing in the running 5v5 season, else in the latest one played.</summary>
    public class PvpLeague
    {
        /// <summary>Every pip earned.</summary>
        public int TotalPoints;
        /// <summary>League division.</summary>
        public int Division;
        /// <summary>Tier within the division.</summary>
        public int Tier;
        /// <summary>Repeat chests opened.</summary>
        public int Repeats;
        /// <summary>True when there is no standing for the season yet.</summary>
        public bool NoGames;
        /// <summary>True when the API read failed.</summary>
        public bool Failed;
        /// <summary>Season name.</summary>
        public string Season;
    }

    /// <summary>Game data looked up for one refresh: achievements, items and trading post prices.</summary>
    public class Catalog
    {
        /// <summary>Achievement categories, in API order.</summary>
        public List<AchCategory> Categories = new List<AchCategory>();
        /// <summary>Ids of today's achievements in the set's <see cref="Req.DailyCategories"/>; empty when it has none or the read failed.</summary>
        public HashSet<int> DailyIds = new HashSet<int>();
        /// <summary>Achievement definitions by id.</summary>
        public Dictionary<int, AchDef> AchDefs = new Dictionary<int, AchDef>();
        /// <summary>Account progress by achievement id.</summary>
        public Dictionary<int, AchProgress> AchProgress = new Dictionary<int, AchProgress>();
        /// <summary>Item details by id.</summary>
        public Dictionary<int, ItemInfo> Items = new Dictionary<int, ItemInfo>();
        /// <summary>Trading post prices by item id.</summary>
        public Dictionary<int, Price> Prices = new Dictionary<int, Price>();
        /// <summary>Icon URL per wallet currency id.</summary>
        public Dictionary<int, string> CurrencyIcons = new Dictionary<int, string>();
        /// <summary>When the prices were read, for prices kept from an earlier read; null when this read got them.</summary>
        public DateTime? OldPricesUtc;
        /// <summary>Item, currency and achievement names in the client's language for display ("item:id" / "wallet:id" / "ach:id" -> name); empty in English.</summary>
        public Dictionary<string, string> LocalNames = new Dictionary<string, string>();
    }

    /// <summary>Achievement category.</summary>
    public class AchCategory
    {
        /// <summary>Category id.</summary>
        public int Id;
        /// <summary>Category name.</summary>
        public string Name;
        /// <summary>Ids of the achievements in the category.</summary>
        public List<int> AchievementIds = new List<int>();
    }
    /// <summary>Achievement definition.</summary>
    public class AchDef
    {
        /// <summary>Achievement id.</summary>
        public int Id;
        /// <summary>Achievement name.</summary>
        public string Name;
        /// <summary>API flags (for example "Weekly").</summary>
        public List<string> Flags = new List<string>();
        /// <summary>Count of the last tier; null without tiers.</summary>
        public int? LastTierCount;
        /// <summary>Achievements to finish before this one opens; null when none.</summary>
        public List<int> Prerequisites;
        /// <summary>How an achievement with the "RequiresUnlock" flag is opened; the same text on those one item opens together.</summary>
        public string LockedText;
    }
    /// <summary>Account progress on one achievement.</summary>
    public class AchProgress
    {
        /// <summary>Current count.</summary>
        public long Current;
        /// <summary>Count needed; null when unknown.</summary>
        public long? Max;
        /// <summary>True when the achievement is complete.</summary>
        public bool Done;
        /// <summary>Number of repeated completions.</summary>
        public int Repeated;
        /// <summary>Indexes of the finished steps of an achievement in progress; null when the API lists none.</summary>
        public List<int> Bits;
        /// <summary>False while the account has not opened it; null when the API does not say.</summary>
        public bool? Unlocked;
    }
    /// <summary>Item details from the API.</summary>
    public class ItemInfo
    {
        /// <summary>Item id.</summary>
        public int Id;
        /// <summary>Item name.</summary>
        public string Name;
        /// <summary>Armor weight; null for other items.</summary>
        public string WeightClass;
        /// <summary>Icon URL.</summary>
        public string Icon;
        /// <summary>Rarity name.</summary>
        public string Rarity;
        /// <summary>Chat link code of the item.</summary>
        public string ChatLink;
    }
    /// <summary>Trading post prices in copper.</summary>
    public class Price
    {
        /// <summary>Highest buy order; null when there is none.</summary>
        public long? Buy;
        /// <summary>Lowest sell listing; null when there is none.</summary>
        public long? Sell;
    }

    /// <summary>Dictionary lookup that returns a default instead of throwing.</summary>
    internal static class DictExt
    {
        /// <summary>The value for <paramref name="key"/>, or <paramref name="dflt"/> when the key is null or missing.</summary>
        public static TV Get<TK, TV>(this IDictionary<TK, TV> d, TK key, TV dflt = default(TV)) =>
            key != null && d.TryGetValue(key, out var v) ? v : dflt;
    }
}
