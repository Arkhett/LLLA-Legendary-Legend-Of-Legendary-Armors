// Game names in the client's language for text that only has the English name (recipe parts, vendor lines, achievements).
using System;
using System.Collections.Generic;

namespace LLLA.Core
{
    /// <summary>
    /// Looks up the client language's name of an item, currency or achievement by id or by its English name. Filled from
    /// <see cref="Catalog.LocalNames"/> with every account read; empty in English. For display only: code matches English names.
    /// </summary>
    public static class Names
    {
        // Replaced as a whole, never changed in place: a refresh fills it on a background thread while the window reads it.
        private static volatile Dictionary<string, string> _shown = Empty();

        private static Dictionary<string, string> Empty() => new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Forgets every name (module start: the language may have changed).</summary>
        public static void Clear() => _shown = Empty();

        /// <summary>Adds the names <paramref name="cat"/> has in the client's language, by id and by the English name.</summary>
        public static void Use(Catalog cat, Req req)
        {
            var local = cat?.LocalNames;
            if (local == null || local.Count == 0) return;
            var all = new Dictionary<string, string>(_shown, StringComparer.OrdinalIgnoreCase);
            foreach (var kv in local) all[kv.Key] = kv.Value;
            void Add(string english, string key)
            {
                if (!string.IsNullOrEmpty(english) && local.TryGetValue(key, out var name) && !string.IsNullOrEmpty(name)) all[english] = name;
            }
            foreach (var a in cat.AchDefs.Values) Add(a.Name, "ach:" + a.Id);
            foreach (var i in cat.Items.Values) Add(i.Name, "item:" + i.Id);
            foreach (var m in req.Materials) Add(m.Name, m.Kind + ":" + m.Id);
            _shown = all;
        }

        /// <summary>The name shown for <paramref name="english"/>: the client's, else the data text's translation, else itself.</summary>
        public static string Of(string english) => Find(english) ?? Loc.Data(english);

        /// <summary>The name shown for item <paramref name="id"/>, else for <paramref name="english"/>.</summary>
        public static string Item(int id, string english) => Find("item:" + id) ?? Of(english);

        /// <summary>The name shown for achievement <paramref name="id"/>, else for <paramref name="english"/>.</summary>
        public static string Achievement(int id, string english) => Find("ach:" + id) ?? Of(english);

        /// <summary>The name for a key or English name; null when there is none.</summary>
        public static string Find(string key) => !string.IsNullOrEmpty(key) && _shown.TryGetValue(key, out var name) && !string.IsNullOrEmpty(name) ? name : null;
    }
}
