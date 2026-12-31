// Mapping from Gw2Sharp API models to the module's own Core types.
// Keeps Core free of Gw2Sharp types.
using System.Collections.Generic;
using System.Linq;
using Gw2Sharp.WebApi;
using Gw2Sharp.WebApi.V2.Models;
using LLLA.Core;

namespace LLLA.Api
{
    /// <summary>
    /// Turns Gw2Sharp models into Core's own types. Enums and flags keep the API's own strings (RawValue),
    /// so Core compares the text the API sends ("Light", "Weekly", "Armorsmith").
    /// </summary>
    internal static class Gw2Map
    {
        /// <summary>Adds currency amounts by currency id.</summary>
        public static void AddWallet(AccountData acc, IEnumerable<AccountCurrency> wallet)
        {
            foreach (var w in wallet ?? Enumerable.Empty<AccountCurrency>()) acc.Wallet[w.Id] = w.Value;
        }

        /// <summary>Adds material storage counts under the place "Material storage".</summary>
        public static void AddMaterials(AccountData acc, IEnumerable<AccountMaterial> materials)
        {
            foreach (var m in materials ?? Enumerable.Empty<AccountMaterial>()) acc.AddItem(m.Id, m.Count, "Material storage");
        }

        /// <summary>Adds the items of bank, shared or bag slots under <paramref name="place"/>; empty slots are null and skipped.</summary>
        public static void AddSlots(AccountData acc, IEnumerable<AccountItem> slots, string place)
        {
            foreach (var s in slots ?? Enumerable.Empty<AccountItem>())
                if (s != null) acc.AddItem(s.Id, s.Count, place);
        }

        /// <summary>Adds each character's bag items under the character's name, the item ids worn, and their crafting ratings.</summary>
        public static void AddCharacters(AccountData acc, IEnumerable<Character> characters)
        {
            foreach (var c in characters ?? Enumerable.Empty<Character>())
            {
                foreach (var e in c.Equipment ?? Enumerable.Empty<CharacterEquipmentItem>())
                    if (e != null) acc.Equipped.Add(e.Id);
                var name = c.Name ?? "Character";
                foreach (var b in c.Bags ?? Enumerable.Empty<CharacterInventoryBag>())
                    if (b != null) AddSlots(acc, b.Inventory, name);
                foreach (var cr in c.Crafting ?? Enumerable.Empty<CharacterCraftingDiscipline>())
                    acc.AddCrafting(cr.Discipline?.RawValue, cr.Rating);
            }
        }

        /// <summary>Adds mastery levels by mastery id and earned/spent mastery points by region.</summary>
        public static void AddMasteries(AccountData acc, IEnumerable<AccountMastery> masteries, AccountMasteryPoints points)
        {
            foreach (var m in masteries ?? Enumerable.Empty<AccountMastery>()) acc.Masteries[m.Id] = m.Level;
            foreach (var t in points?.Totals ?? Enumerable.Empty<AccountMasteryPointsRegion>())
                acc.MasteryTotals.Add(new MasteryTotal { Region = t.Region, Earned = t.Earned, Spent = t.Spent });
        }

        /// <summary>Achievement category: id, name and the achievement ids it lists.</summary>
        public static AchCategory Category(AchievementCategory x) => new AchCategory
        {
            Id = x.Id, Name = x.Name ?? "",
            AchievementIds = (x.Achievements ?? Enumerable.Empty<int>()).ToList(),
        };

        /// <summary>Achievement definition: id, name, flags and the count needed for its last tier.</summary>
        public static AchDef Achievement(Achievement x) => new AchDef
        {
            Id = x.Id, Name = x.Name,
            Flags = x.Flags?.List.Select(f => f.RawValue).ToList() ?? new List<string>(),
            LastTierCount = x.Tiers != null && x.Tiers.Count > 0 ? (int?)x.Tiers[x.Tiers.Count - 1].Count : null,
            Prerequisites = x.Prerequisites?.ToList(), LockedText = x.LockedText,
        };

        /// <summary>The account's progress on one achievement.</summary>
        public static AchProgress Progress(AccountAchievement x) => new AchProgress
        {
            Current = x.Current, Max = x.Max, Done = x.Done, Repeated = x.Repeated ?? 0, Bits = x.Bits?.ToList(), Unlocked = x.Unlocked,
        };

        /// <summary>Item details: name, armor weight class, icon, rarity and chat link.</summary>
        public static ItemInfo Item(Item x) => new ItemInfo
        {
            Id = x.Id, Name = x.Name, WeightClass = (x as ItemArmor)?.Details?.WeightClass?.RawValue,
            Icon = Url(x.Icon), Rarity = x.Rarity?.RawValue, ChatLink = x.ChatLink,
        };

        /// <summary>Trading post unit prices: highest buy order and lowest sell listing, null when there is none.</summary>
        public static Price Price(CommercePrices x) => new Price { Buy = Prices.Unit(x.Buys?.UnitPrice), Sell = Prices.Unit(x.Sells?.UnitPrice) };

        /// <summary>Absolute URL of a render service image, or null.</summary>
        public static string Url(RenderUrl u) => u.Url?.AbsoluteUri;
    }
}
