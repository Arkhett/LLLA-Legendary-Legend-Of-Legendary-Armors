// UI colour palettes: the default per set and the user's overrides, stored as one string.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace LLLA.Core
{
    /// <summary>
    /// "Customize colors" (Settings): per legendary, the user's colours over the set's own palette (set.json, Obsidian when left out).
    /// Overrides are stored as one string, "set:key=RRGGBB,key=RRGGBB;set/item:...". A legendary is an armor set, or one item of a set
    /// whose pieces are picked: a colour comes from its own entry, else its set's, else the set's palette. An override changes the colour
    /// and keeps the default opacity of a see-through surface.
    /// </summary>
    public static class Palette
    {
        /// <summary>The Obsidian look as set.json values (name -> [r, g, b] or [r, g, b, opacity %]); the same as UI Theme's start values.</summary>
        public static readonly Dictionary<string, int[]> Obsidian = new Dictionary<string, int[]>
        {
            ["accent"] = new[] { 196, 160, 255 }, ["title"] = new[] { 236, 228, 255 }, ["text"] = new[] { 226, 222, 236 },
            ["muted"] = new[] { 150, 142, 168 }, ["head"] = new[] { 165, 150, 200 },
            ["shade"] = new[] { 10, 6, 18, 62 }, ["card"] = new[] { 22, 12, 36, 70 }, ["row_alt"] = new[] { 18, 10, 30, 55 },
            ["hover"] = new[] { 168, 110, 255, 12 }, ["edge"] = new[] { 168, 110, 255, 28 }, ["track"] = new[] { 6, 3, 12, 80 },
            ["line"] = new[] { 168, 110, 255, 25 },
        };

        /// <summary>The colours the Settings tab lets the user change: key, and the palette names it sets (the first gives the default). Label and tooltip: <see cref="Label"/>, <see cref="Tip"/>.</summary>
        public static readonly (string Key, string[] Targets)[] Editable =
        {
            ("accent", new[] { "accent" }),
            ("title", new[] { "title" }),
            ("text", new[] { "text" }),
            ("muted", new[] { "muted" }),
            ("head", new[] { "head" }),
            ("shade", new[] { "shade" }),
            ("card", new[] { "card", "row_alt" }),
            ("glow", new[] { "edge", "line", "hover" }),
        };

        /// <summary>The label of an editable colour.</summary>
        public static string Label(string key) => Loc.T("palette." + key);
        /// <summary>The tooltip of an editable colour: what it paints.</summary>
        public static string Tip(string key) => Loc.T("palette." + key + ".tip");

        /// <summary>The set's palette with nothing changed: Obsidian values under the set's own.</summary>
        public static Dictionary<string, int[]> Default(SetDef set)
        {
            var p = Obsidian.ToDictionary(kv => kv.Key, kv => (int[])kv.Value.Clone());
            if (set?.Palette != null)
                foreach (var kv in set.Palette)
                    if (kv.Value != null && kv.Value.Length >= 3) p[kv.Key] = (int[])kv.Value.Clone();
            return p;
        }

        /// <summary>The id of a legendary's colours: the set's, or "set/item" for one item of a set whose pieces are picked.</summary>
        public static string Id(string setId, string item) => item == null ? setId : setId + "/" + item;

        /// <summary>The user's colour of one key: the item's, else the set's; null when neither has one.</summary>
        private static string Own(Dictionary<string, Dictionary<string, string>> all, string setId, string item, string key)
        {
            foreach (var id in new[] { Id(setId, item), setId })
                if (all.TryGetValue(id, out var mine) && mine.TryGetValue(key, out var hex) && TryHex(hex, out _)) return hex;
            return null;
        }

        /// <summary>The palette to apply for <paramref name="set"/> (and its item <paramref name="item"/>): its default with the user's colours from <paramref name="stored"/>.</summary>
        public static Dictionary<string, int[]> Merge(SetDef set, string stored, string item = null)
        {
            var p = Default(set);
            if (set == null) return p;
            var all = Parse(stored);
            foreach (var e in Editable)
            {
                if (!TryHex(Own(all, set.Id, item, e.Key), out var rgb)) continue;
                foreach (var t in e.Targets)
                {
                    var old = p.TryGetValue(t, out var v) ? v : new[] { 0, 0, 0 };
                    p[t] = old.Length > 3 ? new[] { rgb[0], rgb[1], rgb[2], old[3] } : rgb;
                }
            }
            return p;
        }

        /// <summary>Hex of one editable colour for <paramref name="set"/> (and its item <paramref name="item"/>): the user's, else the default.</summary>
        public static string Current(SetDef set, string stored, string key, string item = null)
        {
            var hex = set == null ? null : Own(Parse(stored), set.Id, item, key);
            if (hex != null) return hex.ToUpperInvariant();
            var e = Editable.First(x => x.Key == key);
            return Hex(Default(set)[e.Targets[0]]);
        }

        /// <summary><paramref name="stored"/> with one colour of <paramref name="setId"/> (<see cref="Id"/>) set (null or "" = back to the default).</summary>
        public static string With(string stored, string setId, string key, string hex)
        {
            var all = Parse(stored);
            if (!all.TryGetValue(setId, out var mine)) all[setId] = mine = new Dictionary<string, string>();
            if (string.IsNullOrEmpty(hex) || !TryHex(hex, out var rgb)) mine.Remove(key); else mine[key] = Hex(rgb);
            return Format(all);
        }

        /// <summary><paramref name="stored"/> with every colour of one set or item (<see cref="Id"/>) back to the default.</summary>
        public static string Reset(string stored, string setId)
        {
            var all = Parse(stored);
            all.Remove(setId);
            return Format(all);
        }

        /// <summary>
        /// <paramref name="stored"/> with <paramref name="item"/> of <paramref name="setId"/> back to the set's default. Colours stored for the
        /// whole set (before 1.2.0 a picked set had one palette) move to its other <paramref name="items"/> first, so they keep their look.
        /// </summary>
        public static string ResetItem(string stored, string setId, string item, IEnumerable<string> items)
        {
            var all = Parse(stored);
            if (all.TryGetValue(setId, out var old))
            {
                foreach (var other in items.Where(x => x != item))
                {
                    if (!all.TryGetValue(Id(setId, other), out var mine)) all[Id(setId, other)] = mine = new Dictionary<string, string>();
                    foreach (var kv in old) if (!mine.ContainsKey(kv.Key)) mine[kv.Key] = kv.Value;
                }
                all.Remove(setId);
            }
            all.Remove(Id(setId, item));
            return Format(all);
        }

        /// <summary>Reads the stored string into <see cref="Id"/> -> (colour key -> hex).</summary>
        public static Dictionary<string, Dictionary<string, string>> Parse(string stored)
        {
            var all = new Dictionary<string, Dictionary<string, string>>();
            foreach (var entry in (stored ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var i = entry.LastIndexOf(':');   // an item's name can hold a colon ("Ring: Conflux"), its colours cannot
                if (i <= 0) continue;
                var mine = new Dictionary<string, string>();
                foreach (var pair in entry.Substring(i + 1).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var j = pair.IndexOf('=');
                    if (j > 0) mine[pair.Substring(0, j)] = pair.Substring(j + 1);
                }
                all[entry.Substring(0, i)] = mine;
            }
            return all;
        }

        private static string Format(Dictionary<string, Dictionary<string, string>> all) =>
            string.Join(";", all.Where(kv => kv.Value.Count > 0).OrderBy(kv => kv.Key)
                .Select(kv => kv.Key + ":" + string.Join(",", kv.Value.OrderBy(x => x.Key).Select(x => x.Key + "=" + x.Value))));

        /// <summary>"RRGGBB" for [r, g, b] (uppercase); "000000" for null or a short array.</summary>
        public static string Hex(int[] rgb) => rgb == null || rgb.Length < 3 ? "000000" : rgb[0].ToString("X2") + rgb[1].ToString("X2") + rgb[2].ToString("X2");

        /// <summary>"RRGGBB" or "#RRGGBB" to [r, g, b].</summary>
        public static bool TryHex(string hex, out int[] rgb)
        {
            rgb = null;
            var h = (hex ?? "").Trim().TrimStart('#');
            if (h.Length != 6 || !int.TryParse(h, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v)) return false;
            rgb = new[] { (v >> 16) & 255, (v >> 8) & 255, v & 255 };
            return true;
        }
    }
}
