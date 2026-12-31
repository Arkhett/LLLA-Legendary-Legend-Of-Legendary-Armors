// The entries of guides.json: topics, tabs, sections, map images, items, waypoints and sources.
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace LLLA.Core
{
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
        /// <summary>True on a set's topic that only changes the summary and some section texts of the shared topic with its id.</summary>
        [JsonProperty("adapts")] public bool Adapts;
        /// <summary>With <see cref="Adapts"/>: section title of the shared topic -> the text that section shows for the set.</summary>
        [JsonProperty("texts")] public Dictionary<string, string> Texts = new Dictionary<string, string>();

        /// <summary>True on a topic of the shared file that no set adapted (<see cref="GuideBook.Merge"/>).</summary>
        [JsonIgnore] public bool Shared;
        /// <summary>In the merged guides of several legendaries (<see cref="GuideShelf"/>): the set the topic is of (null = shared), the
        /// tracked row whose colour it takes (null = none) and the header it is listed under. All null in one set's guides.</summary>
        [JsonIgnore] public string Set, Owner, Section;
        /// <summary><see cref="Id"/>, with the set in front in the merged guides, where two sets may use the same one.</summary>
        [JsonIgnore] public string Uid => Set == null ? Id : Set + "/" + Id;
        /// <summary>The header of the main menu sub-item that opens the topic.</summary>
        [JsonIgnore] public string Head => Section ?? Group;

        /// <summary>A copy for the merged guides; the sections are the same objects, so they stay folded as they were.</summary>
        public GuideTopic In(string set, string owner, string section)
        {
            var t = (GuideTopic)MemberwiseClone();
            t.Set = set;
            t.Owner = owner;
            t.Section = section;
            return t;
        }

        /// <summary>Written only when set (Newtonsoft looks these up by name).</summary>
        public bool ShouldSerializeAdapts() => Adapts;
        /// <summary>Written only when there are any.</summary>
        public bool ShouldSerializeTexts() => Texts.Count > 0;

        /// <summary>Takes the summary and the section texts of <paramref name="set"/>, a set's topic marked "adapts"; null changes nothing.</summary>
        public void Adapt(GuideTopic set)
        {
            if (set == null) return;
            Summary = set.Summary ?? Summary;
            foreach (var s in Tabs.SelectMany(t => t.Sections))
                if (set.Texts.TryGetValue(s.Title ?? "", out var text)) s.Text = text;
        }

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
