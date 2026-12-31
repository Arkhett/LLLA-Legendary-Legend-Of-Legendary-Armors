// The colour of each tracked legendary for "Unify all tracked legendary tabs", stored as one string.
using System;
using System.Collections.Generic;
using System.Linq;

namespace LLLA.Core
{
    /// <summary>
    /// One colour per row of the tracked list, so rows of different legendaries can be told apart on a tab that shows them all. A row takes
    /// the first free colour of <see cref="List"/> and keeps it when it moves; the user can pick another. Stored as "set/Weight/item=RRGGBB;...".
    /// </summary>
    public static class RowColors
    {
        /// <summary>The automatic colours, the easiest to tell apart first; none is close to the green, amber, red and blue of a status.</summary>
        public static readonly string[] List =
        {
            "B07CFF", "2FD6C3", "FF7AC8", "C08A5E", "6F78E0", "C6E048", "E0C8FF", "3E9E9A", "C2508F", "F2E3B3",
            "7A5CC8", "9FE8E0", "FFB8DE", "9A6B3F", "5563C9", "8FA32E", "D05CF0", "B9C4D6", "8E3F78", "B8AC78",
            "5E3FA0", "17A398", "E88FB0", "C98B8B", "B3BCFF", "E6F09A", "7F8CA0", "A78BB8",
        };

        /// <summary>Reads the stored string into row key -> "RRGGBB"; broken entries are left out.</summary>
        public static Dictionary<string, string> Parse(string stored)
        {
            var all = new Dictionary<string, string>();
            foreach (var e in (stored ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var i = e.LastIndexOf('=');
                if (i > 0 && Palette.TryHex(e.Substring(i + 1), out var rgb)) all[e.Substring(0, i)] = Palette.Hex(rgb);
            }
            return all;
        }

        private static string Write(Dictionary<string, string> all) => string.Join(";", all.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => x.Key + "=" + x.Value));

        /// <summary>
        /// <paramref name="stored"/> with a colour for each of <paramref name="keys"/> (<see cref="TrackedSet.Key"/>): one no tracked row has, while
        /// there is any. Rows no longer tracked keep theirs for when they come back.
        /// </summary>
        public static string Fill(string stored, IEnumerable<string> keys)
        {
            var all = Parse(stored);
            var rows = keys.Distinct().ToList();
            foreach (var key in rows.Where(k => !all.ContainsKey(k)))
            {
                var used = new HashSet<string>(rows.Where(all.ContainsKey).Select(k => all[k]));
                all[key] = List.FirstOrDefault(c => !used.Contains(c)) ?? List[rows.IndexOf(key) % List.Length];
            }
            return Write(all);
        }

        /// <summary><paramref name="stored"/> with the user's colour for one row.</summary>
        public static string With(string stored, string key, string hex)
        {
            var all = Parse(stored);
            if (Palette.TryHex(hex, out var rgb)) all[key] = Palette.Hex(rgb);
            return Write(all);
        }

        /// <summary>The colour of a row as [r, g, b]; the first of <see cref="List"/> when it has none stored.</summary>
        public static int[] Of(string stored, string key)
        {
            Palette.TryHex(Parse(stored).TryGetValue(key ?? "", out var hex) ? hex : List[0], out var rgb);
            return rgb;
        }
    }
}
