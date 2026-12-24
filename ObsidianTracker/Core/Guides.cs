// Data model and loading of the Guides tab content (guides.json): topics, tabs, sections, waypoints and item mentions.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace LLLA.Core
{
    /// <summary>
    /// The Guides tab content (embedded Data/guides.json): topics in groups, each with sub-tabs of sections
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
        /// same id, or a shared mention of an item the set already names, is left out. Either book may be null.
        /// </summary>
        public static GuideBook Merge(GuideBook set, GuideBook shared)
        {
            if (shared == null) return set;
            if (set == null) return shared;
            var ids = new HashSet<string>(set.Topics.ConvertAll(t => t.Id));
            var named = new HashSet<string>(set.Mentions.ConvertAll(m => (m.Kind ?? "item") + ":" + m.Id));
            return new GuideBook
            {
                Notice = string.IsNullOrEmpty(set.Notice) ? shared.Notice : set.Notice,
                Topics = set.Topics.Concat(shared.Topics.Where(t => !ids.Contains(t.Id))).ToList(),
                Mentions = set.Mentions.Concat(shared.Mentions.Where(m => !named.Contains((m.Kind ?? "item") + ":" + m.Id))).ToList(),
            };
        }

        /// <summary>
        /// The topic whose "guide" map covers material key <paramref name="key"/>, and the tab or section title to open
        /// ("" = the topic's start). Exact keys win over "prefix*" patterns; null when no guide covers it.
        /// "topic:&lt;id&gt;" opens that topic at its start (the Timegate tab's Arcanum rows).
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

    /// <summary>One guide topic: title, the materials it covers, items, links and sub-tabs.</summary>
    public class GuideTopic
    {
        /// <summary>Topic id; "topic:&lt;id&gt;" material keys open the topic by it.</summary>
        [JsonProperty("id")] public string Id;
        /// <summary>Topic title.</summary>
        [JsonProperty("title")] public string Title;
        /// <summary>Short name for the list on the left, when the title is too long for one line (else the title).</summary>
        [JsonProperty("menu")] public string Menu;
        /// <summary>The text for the list on the left: <see cref="Menu"/> when set, else <see cref="Title"/>.</summary>
        [JsonIgnore] public string MenuTitle => string.IsNullOrEmpty(Menu) ? Title : Menu;
        /// <summary>Header the topic is listed under on the left, e.g. "Time-gated".</summary>
        [JsonProperty("group")] public string Group;
        /// <summary>One-line description shown under the title and in the list tooltip.</summary>
        [JsonProperty("summary")] public string Summary;
        /// <summary>
        /// Materials this topic covers: req material key (or "prefix*") -> tab or section title to open, "" for the start.
        /// Drives the "Guide" button next to "Wiki" on the account tabs.
        /// </summary>
        [JsonProperty("guide")] public Dictionary<string, string> Guide = new Dictionary<string, string>();
        /// <summary>Items and currencies shown as icons for the whole topic.</summary>
        [JsonProperty("items")] public List<GuideItem> Items = new List<GuideItem>();
        /// <summary>Links to the original guides, shown as buttons under the title.</summary>
        [JsonProperty("links")] public List<GuideSource> Links = new List<GuideSource>();
        /// <summary>Sub-tabs of the topic.</summary>
        [JsonProperty("tabs")] public List<GuideTab> Tabs = new List<GuideTab>();

        /// <summary>A "guide" key matches a material key exactly, or by prefix when it ends in "*".</summary>
        public static bool Matches(string pattern, string key) =>
            pattern.EndsWith("*") ? key.StartsWith(pattern.Substring(0, pattern.Length - 1), StringComparison.Ordinal) : pattern == key;

        /// <summary>Tab index and section (null = whole tab) for an anchor: a tab title first, then a section title; (0, null) if none.</summary>
        public int FindAnchor(string anchor, out GuideSection section)
        {
            section = null;
            var tabs = Tabs;
            if (string.IsNullOrEmpty(anchor)) return 0;
            var ti = tabs.FindIndex(t => string.Equals(t.Title, anchor, StringComparison.OrdinalIgnoreCase));
            if (ti >= 0) return ti;
            for (var i = 0; i < tabs.Count; i++)
            {
                section = tabs[i].Sections.Find(x => string.Equals(x.Title, anchor, StringComparison.OrdinalIgnoreCase));
                if (section != null) return i;
            }
            return 0;
        }
    }

    /// <summary>A sub-tab of a topic: a title and its sections.</summary>
    public class GuideTab
    {
        /// <summary>Tab title.</summary>
        [JsonProperty("title")] public string Title;
        /// <summary>Sections of the tab.</summary>
        [JsonProperty("sections")] public List<GuideSection> Sections = new List<GuideSection>();
    }

    /// <summary>One section of a tab: text or numbered steps, items, waypoints and an optional image.</summary>
    public class GuideSection
    {
        /// <summary>Section title.</summary>
        [JsonProperty("title")] public string Title;
        /// <summary>Paragraph text of the section.</summary>
        [JsonProperty("text")] public string Text;
        /// <summary>Step texts, numbered in order.</summary>
        [JsonProperty("steps")] public List<string> Steps = new List<string>();
        /// <summary>Items shown as icons in the section.</summary>
        [JsonProperty("items")] public List<GuideItem> Items = new List<GuideItem>();
        /// <summary>Waypoints of the section.</summary>
        [JsonProperty("wps")] public List<GuideWp> Wps = new List<GuideWp>();
        /// <summary>Path under ref/, e.g. "guides/skywatch.jpg"; the numbered markers are listed in <see cref="Wps"/>.</summary>
        [JsonProperty("image")] public string Image;
        /// <summary>Caption under the image, also in its tooltip.</summary>
        [JsonProperty("image_note")] public string ImageNote;
        /// <summary>Starts folded; the title toggles it.</summary>
        [JsonProperty("collapsed")] public bool Collapsed;
        /// <summary>Recipe the image was drawn from; the module ignores it.</summary>
        [JsonProperty("map_image")] public GuideMapImage MapImage;
    }

    /// <summary>Recipe for a map image: official tiles of one map (or an overview of several) with numbered markers.</summary>
    public class GuideMapImage
    {
        /// <summary>Output file name of the image.</summary>
        [JsonProperty("file")] public string File;
        /// <summary>Map id.</summary>
        [JsonProperty("map")] public int Map;
        /// <summary>Continent id.</summary>
        [JsonProperty("continent")] public int Continent = 1;
        /// <summary>Map floor; null when not set.</summary>
        [JsonProperty("floor")] public int? Floor;
        /// <summary>Tile zoom level; null when not set.</summary>
        [JsonProperty("zoom")] public int? Zoom;
        /// <summary>"map" (whole map), "markers" (crop around the markers) or "rect" (see <see cref="Rect"/>).</summary>
        [JsonProperty("bounds")] public string Bounds;
        /// <summary>Crop rectangle used with bounds "rect".</summary>
        [JsonProperty("rect")] public List<int> Rect;
        /// <summary>true: draw lines between the markers in number order; a list of marker numbers: only those, in that order.</summary>
        [JsonProperty("route")] public Newtonsoft.Json.Linq.JToken Route;
        /// <summary>Overview image: these maps are outlined and named on a wide view.</summary>
        [JsonProperty("overview")] public List<int> Overview;
    }

    /// <summary>An item or wallet currency shown as an icon; name, icon, rarity and chat link come from the public API (kept in Data/shared/items.json).</summary>
    public class GuideItem
    {
        /// <summary>Item or currency id.</summary>
        [JsonProperty("id")] public int Id;
        /// <summary>"item" (default) or "currency".</summary>
        [JsonProperty("kind")] public string Kind;
        /// <summary>Display name; filled from the item catalog when left out.</summary>
        [JsonProperty("name")] public string Name;
        /// <summary>Icon address; filled from the item catalog when left out.</summary>
        [JsonProperty("icon")] public string Icon;
        /// <summary>Chat link code; filled from the item catalog when left out.</summary>
        [JsonProperty("chat_link")] public string ChatLink;
        /// <summary>Item rarity from the API ("Exotic", "Ascended", ...): the colour of the name; empty for currencies.</summary>
        [JsonProperty("rarity")] public string Rarity;
        /// <summary>Extra line in the item tooltip.</summary>
        [JsonProperty("note")] public string Note;
    }

    /// <summary>An item the guide texts name: the written forms to look for (name, plural, short names), drawn with a small icon.</summary>
    public class GuideMention : GuideItem
    {
        /// <summary>Written forms to look for; the item name when empty.</summary>
        [JsonProperty("forms")] public List<string> Forms = new List<string>();
        /// <summary>Next words that make the name mean something else ("Laurel Merchant").</summary>
        [JsonProperty("not_before")] public List<string> NotBefore = new List<string>();
    }

    /// <summary>A place: waypoint button, optional NPC, cost and limit, and its marker number on the section image.</summary>
    public class GuideWp
    {
        /// <summary>Marker number on the section image; 0 when the section has no image.</summary>
        [JsonProperty("n")] public int N;
        /// <summary>Waypoint name.</summary>
        [JsonProperty("name")] public string Name;
        /// <summary>Waypoint chat link.</summary>
        [JsonProperty("code")] public string Code;
        /// <summary>Extra line under the waypoint name.</summary>
        [JsonProperty("note")] public string Note;
        /// <summary>NPC; shown as the heading instead of the waypoint name when set.</summary>
        [JsonProperty("npc")] public string Npc;
        /// <summary>Cost text shown with the heading.</summary>
        [JsonProperty("cost")] public string Cost;
        /// <summary>Limit text shown with the heading.</summary>
        [JsonProperty("limit")] public string Limit;
        /// <summary>Map id, when it differs from the section image's map.</summary>
        [JsonProperty("map")] public int? Map;
        /// <summary>Continent coordinates of the marker; without it the marker sits on the waypoint.</summary>
        [JsonProperty("coord")] public List<double> Coord;
    }

    /// <summary>A link to an original guide: title, site, author, URL and last update.</summary>
    public class GuideSource
    {
        /// <summary>Guide title, shown in the button tooltip.</summary>
        [JsonProperty("title")] public string Title;
        /// <summary>Site name; the button label.</summary>
        [JsonProperty("site")] public string Site;
        /// <summary>Author, shown in the button tooltip.</summary>
        [JsonProperty("author")] public string Author;
        /// <summary>Address the button opens.</summary>
        [JsonProperty("url")] public string Url;
        /// <summary>Date the original was last updated, as written; shown in the button tooltip.</summary>
        [JsonProperty("updated")] public string Updated;
    }
}
