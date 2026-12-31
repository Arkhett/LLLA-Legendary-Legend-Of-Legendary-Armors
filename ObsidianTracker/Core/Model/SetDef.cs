// Definition of one set, read from the set's set.json.
// Used by the loader, the recipe tree, the theme and the Suffused tier 2 code.
using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

namespace LLLA.Core
{
    /// <summary>
    /// One set (Data/&lt;set&gt;/set.json): its name and which optional parts of the module it uses.
    /// Everything else is shared: a set differs by its data files, not by code.
    /// </summary>
    public class SetDef
    {
        /// <summary>Folder name under Data/ and in the module's save folder ("obsidian").</summary>
        public string Id = "obsidian";
        /// <summary>Shown in Settings and titles ("Obsidian Armor").</summary>
        public string Name = "Obsidian Armor";
        /// <summary>Brief name on the armor swap button when two armors are farmed at once ("Obsidian", "PvP"); the name when missing.</summary>
        public string Short;
        /// <summary><see cref="Short"/>, or <see cref="Name"/> when the data has none.</summary>
        public string ShortName => string.IsNullOrEmpty(Short) ? Name : Short;
        /// <summary>Word between weight and slot in a piece name ("Light Obsidian Helm").</summary>
        public string PieceWord = "Obsidian";
        /// <summary>Where a finished piece is made, and the note shown with it in the recipe tree.</summary>
        public string PieceWhere = "Mystic Forge", PieceNote = "The Mystic Forge makes the piece from the precursor and the gifts.";
        /// <summary>Optional parts this set uses: "map_gifts", "suffused", "variants", "api_today".</summary>
        public List<string> Features = new List<string>();
        /// <summary>True for sets that are no armor (runes, trinkets, back items): one req.json without weights, kept under <see cref="NoWeight"/>.</summary>
        public bool Weightless;
        /// <summary>True when the pieces start omitted and the player picks the wanted ones; the saved ticks then list those (see <see cref="OmitList.Omitted"/>).</summary>
        public bool PickPieces;
        /// <summary><see cref="Req.Weight"/> of a <see cref="Weightless"/> set, in the state, history and saved reads.</summary>
        public const string NoWeight = "All";
        /// <summary>Reads <see cref="Items"/> at their first use; the loader sets it for a set whose pieces are picked.</summary>
        [JsonIgnore] public Func<List<string>> ReadItems;
        private List<string> _items;
        /// <summary>The items of a set whose pieces are picked (<see cref="OmitList.Items"/>), each with a row of its own in the list of tracked sets; empty for other sets.</summary>
        [JsonIgnore] public List<string> Items => _items ?? (_items = ReadItems?.Invoke() ?? new List<string>());

        /// <summary>Window colours (UI Theme.Apply): name -> [r, g, b] or [r, g, b, opacity %]; empty = the Obsidian look.</summary>
        public Dictionary<string, int[]> Palette = new Dictionary<string, int[]>();

        /// <summary>Tier 2 skin data for the "suffused" feature; null when the set has none.</summary>
        public SuffusedDef Suffused;

        /// <summary>Other skin sets of the same legendary, for the "variants" feature; empty when the set has none.</summary>
        public List<VariantDef> Variants = new List<VariantDef>();
        /// <summary>Settings toggle label and description for the "variants" feature.</summary>
        public string VariantsLabel = "Variant skins", VariantsDescription = "";

        /// <summary><see cref="Name"/> in the language in use ("set.&lt;id&gt;.name" in the string table); the field stays English, as code compares it.</summary>
        [JsonIgnore] public string Label => Loc.Or("set." + Id + ".name", Name);
        /// <summary><see cref="ShortName"/> in the language in use.</summary>
        [JsonIgnore] public string ShortLabel => Loc.Or("set." + Id + ".short", ShortName);
        /// <summary><see cref="PieceWord"/> in the language in use; for a set without weights its short name, as its word is only "Legendary".</summary>
        [JsonIgnore] public string WordLabel => Weightless ? ShortLabel : Loc.Or("set." + Id + ".word", PieceWord);
        /// <summary><see cref="PieceNote"/> in the language in use.</summary>
        [JsonIgnore] public string NoteLabel => Loc.Or("set." + Id + ".note", PieceNote);
        /// <summary><see cref="VariantsLabel"/> in the language in use.</summary>
        [JsonIgnore] public string VariantsText => Loc.Or("set." + Id + ".variants", VariantsLabel);
        /// <summary><see cref="VariantsDescription"/> in the language in use.</summary>
        [JsonIgnore] public string VariantsTip => Loc.Or("set." + Id + ".variants.tip", VariantsDescription);

        /// <summary>True when the set has extra skins the "Suffused/variants" setting shows or hides.</summary>
        public bool HasVariantSkins => Has("suffused") || Has("variants");

        /// <summary>True when the set uses the optional part <paramref name="feature"/>.</summary>
        public bool Has(string feature) => Features.Contains(feature);

        /// <summary>Reads a set from JSON text; the default set when the text is empty.</summary>
        public static SetDef Parse(string json) => JsonConvert.DeserializeObject<SetDef>(json, Req.JsonSettings) ?? new SetDef();

        /// <summary>Reads a set from a stream holding set.json.</summary>
        public static SetDef Load(Stream stream)
        {
            using (var reader = new StreamReader(stream)) return Parse(reader.ReadToEnd());
        }

        /// <summary>The set used when set.json is missing: Obsidian with every feature on.</summary>
        public static SetDef Obsidian() => new SetDef { Features = { "map_gifts", "suffused", "api_today" } };
    }
}
