// Text layout and turn-taking of the on-screen notices.
using System;
using System.Collections.Generic;
using System.Linq;

namespace LLLA.Core
{
    /// <summary>
    /// Breaks a notice into pages that fit Blish HUD's notice box. The box has a fixed size, does not wrap and cuts what
    /// sticks out: long lines at both sides, many lines at the top and bottom.
    /// </summary>
    public static class NoticePages
    {
        /// <summary>Widest line in pixels: the box is 1024 wide, minus a small margin.</summary>
        public const int MaxWidth = 1000;
        /// <summary>Most lines on one page: the box is 256 high and a line of its font takes 40.</summary>
        public const int MaxLines = 6;

        /// <summary><paramref name="text"/> as pages, nothing left out. A row (up to a line break) stays on one page when it fits on one.</summary>
        public static List<string> Of(string text, Func<string, float> width)
        {
            var pages = new List<List<string>> { new List<string>() };
            foreach (var row in (text ?? "").Replace("\r", "").Split('\n'))
            {
                var lines = Lines(row, width);
                if (pages.Last().Count > 0 && lines.Count <= MaxLines && pages.Last().Count + lines.Count > MaxLines) pages.Add(new List<string>());
                foreach (var line in lines)
                {
                    if (pages.Last().Count == MaxLines) pages.Add(new List<string>());
                    pages.Last().Add(line);
                }
            }
            return pages.Select(p => string.Join("\n", p)).Where(p => p.Trim() != "").ToList();
        }

        /// <summary>One row broken at spaces; a single word wider than a line is broken inside.</summary>
        private static List<string> Lines(string row, Func<string, float> width)
        {
            var lines = new List<string>();
            var line = "";
            foreach (var part in row.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var word = part;
                var next = line == "" ? word : line + " " + word;
                if (width(next) <= MaxWidth) { line = next; continue; }
                if (line != "") lines.Add(line);
                while (word.Length > 1 && width(word) > MaxWidth)
                {
                    var n = word.Length - 1;
                    while (n > 1 && width(word.Substring(0, n)) > MaxWidth) n--;
                    lines.Add(word.Substring(0, n));
                    word = word.Substring(n);
                }
                line = word;
            }
            lines.Add(line);
            return lines;
        }
    }

    /// <summary>
    /// Shows notice pages one after another: Blish HUD draws notices shown together over each other. Safe to use from any thread.
    /// </summary>
    public sealed class NoticeQueue
    {
        // The fade in and out around the seconds a notice stays.
        private static readonly TimeSpan Fade = TimeSpan.FromSeconds(0.5);

        private readonly object _lock = new object();
        private readonly List<(string Text, int Seconds, string Key)> _waiting = new List<(string, int, string)>();
        private string _shown;
        private DateTime _busyUntil = DateTime.MinValue;

        /// <summary>Adds pages at the end. With a <paramref name="key"/>, pages still waiting under the same key are dropped first.</summary>
        public void Add(IEnumerable<string> pages, int seconds, string key = null)
        {
            lock (_lock)
            {
                if (key != null) _waiting.RemoveAll(w => w.Key == key);
                _waiting.AddRange(pages.Select(p => (p, seconds, key)));
            }
        }

        /// <summary>
        /// For the answer to a click: the first page to show at once, before anything waiting (the other pages come next).
        /// Null while the same text is still on screen.
        /// </summary>
        public string Now(IList<string> pages, int seconds, DateTime nowUtc)
        {
            lock (_lock)
            {
                if (pages.Count == 0 || (nowUtc < _busyUntil && _shown == pages[0])) return null;
                _waiting.InsertRange(0, pages.Skip(1).Select(p => (p, seconds, (string)null)));
                return Start(pages[0], seconds, nowUtc);
            }
        }

        /// <summary>The next page once the one on screen is gone; false when there is nothing to show yet.</summary>
        public bool Next(DateTime nowUtc, out string text, out int seconds)
        {
            lock (_lock)
            {
                text = null;
                seconds = 0;
                if (_waiting.Count == 0 || nowUtc < _busyUntil) return false;
                seconds = _waiting[0].Seconds;
                text = Start(_waiting[0].Text, seconds, nowUtc);
                _waiting.RemoveAt(0);
                return true;
            }
        }

        /// <summary>Forgets everything waiting.</summary>
        public void Clear() { lock (_lock) _waiting.Clear(); }

        private string Start(string text, int seconds, DateTime nowUtc)
        {
            var end = nowUtc + TimeSpan.FromSeconds(seconds) + Fade;
            if (end > _busyUntil) _busyUntil = end;
            return _shown = text;
        }
    }
}
