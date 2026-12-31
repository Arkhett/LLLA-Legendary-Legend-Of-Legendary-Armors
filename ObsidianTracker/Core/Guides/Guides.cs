// Loads the Guides tab content (guides.json) and finds the topic that covers a material.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace LLLA.Core
{
    /// <summary>
    /// The Guides tab content (a set's embedded guides.json and the shared one): topics in groups, each with sub-tabs of sections
    /// in paraphrase, plus waypoints, item icons, map images (ref/guides/) and links to the original guides.
    /// </summary>
    public class GuideBook
    {
        /// <summary>Group of the topics that come first, as guides.json names it.</summary>
        public const string StartGroup = "Start here";
        /// <summary>Text shown at the top of the Guides tab.</summary>
        [JsonProperty("notice")] public string Notice;
        /// <summary>Topics in display order.</summary>
        [JsonProperty("topics")] public List<GuideTopic> Topics = new List<GuideTopic>();
        /// <summary>Items named in the guide texts; <see cref="ItemMentions"/> finds them there.</summary>
        [JsonProperty("mentions")] public List<GuideMention> Mentions = new List<GuideMention>();

        /// <summary>Reads one guides.json and fills the name, icon, rarity and chat link its items leave out from <paramref name="catalog"/>.</summary>
        public static GuideBook Load(Stream s, ItemCatalog catalog)
        {
            GuideBook book;
            using (var r = new StreamReader(s))
                book = JsonConvert.DeserializeObject<GuideBook>(r.ReadToEnd());
            if (book == null) return null;
            catalog = catalog ?? ItemCatalog.Empty;
            foreach (var m in book.Mentions) catalog.Fill(m);
            foreach (var t in book.Topics)
            {
                foreach (var i in t.Items) catalog.Fill(i);
                foreach (var tab in t.Tabs)
                    foreach (var sec in tab.Sections)
                        foreach (var i in sec.Items) catalog.Fill(i);
            }
            return book;
        }

        /// <summary>
        /// Drops the topics whose "guide" map covers none of <paramref name="materials"/> (a set's material keys), so a shared
        /// topic like Provisioner Tokens shows only for sets that need it. Topics without a "guide" map stay.
        /// </summary>
        public void KeepFor(ICollection<string> materials) =>
            Topics = Topics.Where(t => t.Guide.Count == 0 || t.Guide.Keys.Any(g => materials.Any(k => GuideTopic.Matches(g, k)))).ToList();

        /// <summary>
        /// A set's guides with the shared ones (Data/shared/guides.json) after them. The set wins: a shared topic with the
        /// same id, or a shared mention of an item the set already names, is left out. A set topic marked "adapts" only changes the
        /// shared one with its id (<see cref="GuideTopic.Adapt"/>). Either book may be null.
        /// </summary>
        public static GuideBook Merge(GuideBook set, GuideBook shared)
        {
            if (shared == null) return set;
            foreach (var t in shared.Topics) t.Shared = true;
            if (set == null) return shared;
            foreach (var t in shared.Topics)
            {
                var adapted = set.Topics.Find(x => x.Id == t.Id && x.Adapts);
                t.Adapt(adapted);
                t.Shared = adapted == null;
            }
            var own = set.Topics.Where(t => !t.Adapts).ToList();
            var ids = new HashSet<string>(own.ConvertAll(t => t.Id));
            var named = new HashSet<string>(set.Mentions.ConvertAll(m => (m.Kind ?? "item") + ":" + m.Id));
            return new GuideBook
            {
                Notice = string.IsNullOrEmpty(set.Notice) ? shared.Notice : set.Notice,
                Topics = own.Concat(shared.Topics.Where(t => !ids.Contains(t.Id))).ToList(),
                Mentions = set.Mentions.Concat(shared.Mentions.Where(m => !named.Contains((m.Kind ?? "item") + ":" + m.Id))).ToList(),
            };
        }

        /// <summary>
        /// <see cref="ForMaterial(string, out string)"/> for a row of set <paramref name="set"/> in the merged guides: the row's own
        /// topics first, then its set's, then the shared ones; another set's topics are not looked at.
        /// </summary>
        public GuideTopic ForMaterial(string key, string set, string row, out string anchor) =>
            new GuideBook { Topics = Topics.Where(t => t.Set == null || t.Set == set).OrderBy(t => t.Owner == row ? 0 : t.Set == set ? 1 : 2).ToList() }
                .ForMaterial(key, out anchor);

        /// <summary>
        /// The topic whose "guide" map covers material key <paramref name="key"/>, and the tab or section title to open
        /// ("" = the topic's start). Exact keys win over "prefix*" patterns; null when no guide covers it.
        /// "topic:&lt;id&gt;" opens that topic at its start (the unlock and collection rows of the Requirements and Pieces tabs).
        /// </summary>
        public GuideTopic ForMaterial(string key, out string anchor)
        {
            anchor = null;
            if (string.IsNullOrEmpty(key)) return null;
            if (key.StartsWith("topic:", StringComparison.Ordinal))
            {
                anchor = "";
                return Topics.Find(t => t.Id == key.Substring(6));
            }
            foreach (var exact in new[] { true, false })
                foreach (var t in Topics)
                    foreach (var g in t.Guide)
                        if (exact ? g.Key == key : GuideTopic.Matches(g.Key, key) && g.Key.EndsWith("*"))
                        {
                            anchor = g.Value ?? "";
                            return t;
                        }
            return null;
        }
    }
}
