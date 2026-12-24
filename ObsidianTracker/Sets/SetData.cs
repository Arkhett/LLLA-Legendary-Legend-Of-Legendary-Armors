// Reads the data files embedded in the module: one folder per armor set under Data/, plus Data/shared.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Blish_HUD;
using LLLA.Core;

namespace LLLA.Sets
{
    /// <summary>
    /// The embedded data of each armor set (Data/&lt;set&gt;/...) and the shared files every set adds to its own.
    /// A missing or broken file never stops the module: each loader logs it and returns an empty or default value.
    /// </summary>
    internal static class SetData
    {
        private static readonly Logger Logger = Logger.GetLogger(typeof(SetData));

        /// <summary>The sets in menu order; the first one is the default. Each needs Data/&lt;id&gt;/set.json in the module.</summary>
        public static readonly string[] SetOrder = { "obsidian", "envoy", "ardent", "triumphant" };

        /// <summary>Every set whose set.json is embedded, in <see cref="SetOrder"/>.</summary>
        public static List<SetDef> AvailableSets()
        {
            var names = typeof(SetData).Assembly.GetManifestResourceNames();
            return SetOrder.Where(id => names.Contains(ModuleIds.DataResource + id + ".set.json")).Select(LoadSet).ToList();
        }

        /// <summary>An embedded data file of one set (Data/&lt;set&gt;/&lt;file&gt;); null when it is missing.</summary>
        public static Stream Resource(string set, string file) =>
            typeof(SetData).Assembly.GetManifestResourceStream(ModuleIds.DataResource + set + "." + file);

        /// <summary>The data of one set and weight; null when that weight has no data in the module.</summary>
        public static Req LoadReq(string set, ArmorWeight weight)
        {
            Req req;
            using (var s = Resource(set, "req.json"))
                req = s == null ? null : Req.Load(s, weight.ToString());
            if (req != null)
            {
                req.Set = LoadSet(set);
                DataText.Translate(req);
            }
            return req;
        }

        /// <summary>The set's set.json; the Obsidian defaults when it is missing or broken.</summary>
        public static SetDef LoadSet(string set)
        {
            try
            {
                using (var s = Resource(set, "set.json"))
                    return s == null ? SetDef.Obsidian() : DataText.Translate(SetDef.Load(s));
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "Could not read set.json.");
                return SetDef.Obsidian();
            }
        }

        /// <summary>Crafting and Mystic Forge recipes for the Craft &amp; Forge tab: the set's recipes.json plus Data/shared/recipes.json
        /// (Mystic Clover and other recipes every set uses); a file that is missing or broken adds nothing.</summary>
        public static RecipeBook LoadRecipes(string set)
        {
            var book = ReadRecipes(set);
            book.Merge(ReadRecipes("shared"));
            return book;
        }

        private static RecipeBook ReadRecipes(string set)
        {
            try
            {
                using (var s = Resource(set, "recipes.json"))
                using (var r = s == null ? null : new StreamReader(s))
                    return r == null ? new RecipeBook() : RecipeBook.Parse(r.ReadToEnd());
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, $"Could not read {set}/recipes.json.");
                return new RecipeBook();
            }
        }

        /// <summary>
        /// The Guides tab content: the set's guides.json plus the Data/shared/guides.json topics that cover one of the set's
        /// materials (the Provisioner Tokens topic only for sets that need tokens); null when neither file is there or readable.
        /// </summary>
        public static GuideBook LoadGuides(string set)
        {
            var catalog = LoadItemCatalog();
            var shared = LoadGuideFile("shared", catalog);
            var keys = LoadReq(set, ArmorWeight.Light)?.Materials.Select(m => m.Key).ToList();
            if (shared != null && keys != null) shared.KeepFor(keys);
            return GuideBook.Merge(LoadGuideFile(set, catalog), shared);
        }

        /// <summary>The item details of Data/shared/items.json; empty when the file is missing or broken.</summary>
        private static ItemCatalog LoadItemCatalog()
        {
            try
            {
                using (var s = Resource("shared", "items.json"))
                    return s == null ? ItemCatalog.Empty : ItemCatalog.Load(s);
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "Could not read shared/items.json.");
                return ItemCatalog.Empty;
            }
        }

        /// <summary>One embedded guides.json (a set's or "shared"); null when it is missing or broken.</summary>
        private static GuideBook LoadGuideFile(string folder, ItemCatalog catalog)
        {
            try
            {
                using (var s = Resource(folder, "guides.json"))
                    return s == null ? null : GuideBook.Load(s, catalog);
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "Could not read " + folder + "/guides.json.");
                return null;
            }
        }

        /// <summary>The Today tab notices of one set: Data/shared/tips.json, then the set's own tips.json; a file that is missing or broken adds nothing.</summary>
        public static List<Tip> LoadTips(string set) => ReadTips("shared").Concat(ReadTips(set)).ToList();

        private static List<Tip> ReadTips(string folder)
        {
            try
            {
                using (var s = Resource(folder, "tips.json"))
                    return s == null ? new List<Tip>() : DataText.Translate(Tips.Load(s));
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "Could not read " + folder + "/tips.json.");
                return new List<Tip>();
            }
        }
    }
}
