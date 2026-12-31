// Finds item names in guide text so the Guides tab can draw an icon before each one.
using System;
using System.Collections.Generic;
using System.Linq;

namespace LLLA.Core
{
    /// <summary>One piece of guide text: plain words (Item is null), or an item name with the item it names.</summary>
    public struct TextRun
    {
        /// <summary>The words of the run.</summary>
        public string Text;
        /// <summary>The item the text names; null for plain words.</summary>
        public GuideMention Item;
        /// <summary>Builds a run from its text and the optional item it names.</summary>
        public TextRun(string text, GuideMention item = null) { Text = text; Item = item; }
    }

    /// <summary>
    /// Finds item names in guide text, so the Guides tab can draw an icon before each one.
    /// Any case, whole words only, longest form first ("Pile of Crystalline Dust" before "Crystalline Dust").
    /// </summary>
    public class ItemMentions
    {
        private readonly List<(string Form, GuideMention Item)> _forms;

        /// <summary>Builds the matcher from the mentions' written forms (the item name when a mention lists none).</summary>
        public ItemMentions(IEnumerable<GuideMention> mentions)
        {
            _forms = (mentions ?? Enumerable.Empty<GuideMention>())
                .SelectMany(m => (m.Forms.Count > 0 ? m.Forms : new List<string> { m.Name })
                    .Where(f => !string.IsNullOrEmpty(f)).Select(f => (f, m)))
                .OrderByDescending(x => x.f.Length).ToList();
        }

        /// <summary>The text cut into runs; a single plain run when it names no item.</summary>
        public List<TextRun> Split(string text)
        {
            var runs = new List<TextRun>();
            if (string.IsNullOrEmpty(text)) return runs;
            var plain = 0;
            for (var i = 0; i < text.Length; i++)
            {
                if (i > 0 && IsWord(text[i - 1])) continue;
                var hit = Match(text, i);
                if (hit.Item == null) continue;
                if (i > plain) runs.Add(new TextRun(text.Substring(plain, i - plain)));
                runs.Add(new TextRun(text.Substring(i, hit.Form.Length), hit.Item));
                i += hit.Form.Length - 1;
                plain = i + 1;
            }
            if (plain < text.Length) runs.Add(new TextRun(text.Substring(plain)));
            return runs;
        }

        private (string Form, GuideMention Item) Match(string text, int at)
        {
            foreach (var x in _forms)
            {
                var end = at + x.Form.Length;
                if (end > text.Length || string.Compare(text, at, x.Form, 0, x.Form.Length, StringComparison.OrdinalIgnoreCase) != 0) continue;
                if (end < text.Length && IsWord(text[end])) continue;
                if (NextWordIs(text, end, x.Item.NotBefore)) continue;
                return x;
            }
            return default;
        }

        private static bool NextWordIs(string text, int from, List<string> words)
        {
            if (words == null || words.Count == 0) return false;
            while (from < text.Length && text[from] == ' ') from++;
            var to = from;
            while (to < text.Length && IsWord(text[to])) to++;
            var next = text.Substring(from, to - from);
            return words.Any(w => string.Equals(w, next, StringComparison.OrdinalIgnoreCase));
        }

        private static bool IsWord(char c) => char.IsLetterOrDigit(c) || c == '\'';
    }
}
