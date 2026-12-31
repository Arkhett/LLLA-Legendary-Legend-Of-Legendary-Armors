// Words the module stores, compares or gets from the data in English, and the text shown for each.
using System;
using System.Collections.Generic;
using System.Linq;

namespace LLLA.Core
{
    /// <summary>
    /// Labels for English words that are also ids: piece slots, weights, disciplines, strip colours, storage places, rarities.
    /// Code and saved settings keep the English word; only these methods give the text on screen. A word that is not listed
    /// (a character's name, a new API value) is shown as it is.
    /// </summary>
    public static class Words
    {
        /// <summary>Every listed word by group; the string table has a "word.group.id" text for each.</summary>
        public static readonly Dictionary<string, string[]> All = new Dictionary<string, string[]>
        {
            ["slot"] = new[] { "Helm", "Shoulders", "Chest", "Coat", "Gloves", "Leggings", "Boots", "Rune", "Sigil", "Relic" },
            ["weight"] = new[] { "Light", "Medium", "Heavy" },
            ["craft"] = new[] { "Armorsmith", "Artificer", "Chef", "Huntsman", "Jeweler", "Leatherworker", "Scribe", "Tailor", "Weaponsmith" },
            ["color"] = new[] { "Timing", "White", "Gold", "Violet", "Green", "Cyan", "Black", "Obsidian", "Navy", "Wine" },
            ["place"] = new[] { "Wallet", "Material storage", "Bank", "Shared slots", "Character bags and crafting", "Masteries", "Mastery points",
                                "Legendary armory", "Map chests", "Wardrobe skins", "Achievements" },
            ["rarity"] = new[] { "Junk", "Basic", "Fine", "Masterwork", "Rare", "Exotic", "Ascended", "Legendary" },
            ["piecetype"] = new[] { "might", "magic" },
            ["where"] = new[] { "Mystic Forge", "Mystic Forge (or Lyhr for 10 Ecto)", "Lyhr, Wizard's Tower" },
        };

        /// <summary>A piece slot ("Helm"), a slot of the set data ("Ring: Conflux"), or a numbered copy of either ("Rune 3").</summary>
        public static string Slot(string id)
        {
            var i = (id ?? "").LastIndexOf(' ');
            return i > 0 && int.TryParse(id.Substring(i + 1), out _) ? OneSlot(id.Substring(0, i)) + id.Substring(i) : OneSlot(id);
        }
        private static string OneSlot(string id) => All["slot"].Contains(id) ? Of("slot", id) : Loc.Data(id);
        /// <summary>An armor weight on its own ("Light").</summary>
        public static string Weight(string id) => Of("weight", id);
        /// <summary><paramref name="name"/> of a set with the weight of <paramref name="req"/> after it, when the set has weights.</summary>
        public static string WithWeight(string name, Req req) => req.Set.Weightless ? name : name + " (" + Weight(req.Weight) + ")";
        /// <summary>The set's name, or the item's when only one item of the set is tracked (<see cref="Req.Only"/>); <paramref name="brief"/> takes the set's short name.</summary>
        public static string SetName(Req req, bool brief = false)
        {
            var item = req.Only == null ? null : OmitList.CopiesOf(req, req.Only).FirstOrDefault();
            return item != null ? Names.Item(item.ItemId, item.Name) : brief ? req.Set.ShortLabel : req.Set.Label;
        }
        /// <summary>A crafting discipline ("Tailor").</summary>
        public static string Craft(string id) => Of("craft", id);
        /// <summary>A comma-separated list of disciplines.</summary>
        public static string Crafts(string ids) => string.Join(", ", (ids ?? "").Split(new[] { ", " }, StringSplitOptions.None).Select(Craft));
        /// <summary>A colour of the HUD strip.</summary>
        public static string Color(string id) => Of("color", id);
        /// <summary>A place items are kept in, or a part of the account data the API gives; a character's name stays as it is.</summary>
        public static string Place(string id) => Of("place", id);
        /// <summary>An item rarity.</summary>
        public static string Rarity(string id) => Of("rarity", id);
        /// <summary>The kind of a piece ("might", "magic").</summary>
        public static string PieceType(string id) => Of("piecetype", id);
        /// <summary>Where a part is made: the Mystic Forge texts, else the translation of the set data's text.</summary>
        public static string Where(string text) => All["where"].Contains(text) ? Of("where", text) : Loc.Data(text);

        /// <summary>The string table key of a word: its letters and digits, lower case.</summary>
        public static string Key(string group, string id) =>
            "word." + group + "." + new string(id.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

        private static string Of(string group, string id)
        {
            if (string.IsNullOrEmpty(id)) return id;
            return Loc.Or(Key(group, id), id);
        }
    }
}
