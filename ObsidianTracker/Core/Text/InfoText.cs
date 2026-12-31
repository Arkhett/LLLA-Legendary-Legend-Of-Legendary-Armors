// Splits one-line summaries into heads and lists for the "More info" panels.
using System.Collections.Generic;
using System.Linq;

namespace LLLA.Core
{
    /// <summary>One piece of an info line: a plain sentence, or a head ("Incursions") with its list of items.</summary>
    public class InfoPart
    {
        /// <summary>Head is the text before a list; Plain is the sentence when the part has no list.</summary>
        public string Head = "", Plain = "";
        /// <summary>The list items; empty for a plain sentence.</summary>
        public List<string> Items = new List<string>();
        /// <summary>True when the part has list items.</summary>
        public bool IsList => Items.Count > 0;
    }

    /// <summary>
    /// Splits the one-line summaries (Provisioner, Clovers, Surplus, BuyVsCraft, ...) into readable pieces for the "More info" panels:
    /// " | " starts a new piece; "Head: a, b, c" or "text (a, b, c)" with 3 or more items becomes a head and a list.
    /// Commas inside brackets stay in their item.
    /// </summary>
    public static class InfoText
    {
        /// <summary>Fewest items for a part to become a head with a list.</summary>
        public const int MinListItems = 3;

        /// <summary>Splits <paramref name="line"/> into parts; empty for a null or blank line.</summary>
        public static List<InfoPart> Split(string line)
        {
            var output = new List<InfoPart>();
            foreach (var raw in TopLevel(line ?? "", '|'))
            {
                var part = raw.Trim();
                if (part == "") continue;
                output.Add(Parse(part));
            }
            return output;
        }

        private static InfoPart Parse(string part)
        {
            var colon = TopLevelIndex(part, ':');
            if (colon > 0)
            {
                var items = TopLevel(part.Substring(colon + 1), ',').Select(s => s.Trim()).Where(s => s != "").ToList();
                if (items.Count >= MinListItems) return new InfoPart { Head = part.Substring(0, colon).Trim(), Items = items };
            }
            var open = part.IndexOf('(');
            if (open > 0 && part.EndsWith(")"))
            {
                var items = TopLevel(part.Substring(open + 1, part.Length - open - 2), ',').Select(s => s.Trim()).Where(s => s != "").ToList();
                if (items.Count >= MinListItems) return new InfoPart { Head = part.Substring(0, open).Trim(), Items = items };
            }
            return new InfoPart { Plain = part };
        }

        /// <summary>Splits on <paramref name="sep"/> outside round and square brackets.</summary>
        public static List<string> TopLevel(string s, char sep)
        {
            var output = new List<string>();
            int depth = 0, start = 0;
            for (var i = 0; i < s.Length; i++)
            {
                var c = s[i];
                if (c == '(' || c == '[') depth++;
                else if ((c == ')' || c == ']') && depth > 0) depth--;
                else if (c == sep && depth == 0)
                {
                    output.Add(s.Substring(start, i - start));
                    start = i + 1;
                }
            }
            output.Add(s.Substring(start));
            return output;
        }

        private static int TopLevelIndex(string s, char c)
        {
            var depth = 0;
            for (var i = 0; i < s.Length; i++)
            {
                if (s[i] == '(' || s[i] == '[') depth++;
                else if ((s[i] == ')' || s[i] == ']') && depth > 0) depth--;
                else if (s[i] == c && depth == 0) return i;
            }
            return -1;
        }

        /// <summary>Columns for a list: short items three across, medium two, long ones one per line.</summary>
        public static int Columns(IEnumerable<string> items)
        {
            var longest = items.Select(i => i.Length).DefaultIfEmpty(0).Max();
            return longest <= 26 ? 3 : longest <= 44 ? 2 : 1;
        }
    }
}
