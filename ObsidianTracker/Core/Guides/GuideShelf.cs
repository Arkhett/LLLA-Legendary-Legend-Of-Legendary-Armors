// The guides of the tracked legendaries: the picked one's, or all of them merged for "Unify all tracked legendary tabs".
using System;
using System.Collections.Generic;
using System.Linq;

namespace LLLA.Core
{
    /// <summary>
    /// One guide book per tracked set, and the merged one: the topics of each legendary under its name, then the shared topics that
    /// several of them use, once. Rows are named by <see cref="TrackerModel.Key"/>.
    /// </summary>
    public class GuideShelf
    {
        private readonly List<Req> _rows;
        private readonly Func<string, GuideBook> _load;
        private readonly Dictionary<string, GuideBook> _books = new Dictionary<string, GuideBook>();
        private GuideBook _all;

        /// <summary><paramref name="rows"/>: the data of the tracked rows in list order, at least one. <paramref name="load"/> reads one set's
        /// guides with the shared ones it needs, new objects at every call.</summary>
        public GuideShelf(IEnumerable<Req> rows, Func<string, GuideBook> load)
        {
            _rows = rows.ToList();
            _load = load;
        }

        private static string Key(Req r) => OmitList.Key(r.Set.Id, r.Row);
        private Req Row(string key) => _rows.Find(r => Key(r) == key) ?? _rows[0];

        private GuideBook Book(string set)
        {
            if (!_books.TryGetValue(set, out var book)) _books[set] = book = _load(set);
            return book;
        }

        /// <summary>Two weights of one set share its guides: merged guides need two sets, or two items of a gear set.</summary>
        private bool Merges => _rows.Select(r => r.Set.Id + "/" + r.Only).Distinct().Count() > 1;

        /// <summary>What the Guides tab shows: the merged guides with <paramref name="unify"/>, else those of the row <paramref name="pick"/>
        /// (the first when null or gone); null when they did not load.</summary>
        public GuideBook Shown(string pick, bool unify) => unify && Merges ? _all ?? (_all = Unite()) : Book(Row(pick).Set.Id);

        /// <summary>The item names of every tracked set's guides, for the small icons in texts; null when no guides loaded.</summary>
        public List<GuideMention> Mentions()
        {
            var books = _rows.Select(r => Book(r.Set.Id)).Where(b => b != null).Distinct().ToList();
            return books.Count == 0 ? null : books.SelectMany(b => b.Mentions).GroupBy(m => (m.Kind ?? "item") + ":" + m.Id).Select(g => g.First()).ToList();
        }

        /// <summary>
        /// The topic that covers <paramref name="key"/> for the row <paramref name="row"/>, in the guides shown when that row is picked;
        /// without a row the picked one is asked first, then the others. <paramref name="of"/> is the row it was found for. Null when none.
        /// </summary>
        public GuideTopic Find(string key, string row, string pick, bool unify, out string anchor, out string of)
        {
            var asked = row != null ? new[] { Row(row) } : new[] { Row(pick) }.Concat(_rows);
            foreach (var r in asked)
            {
                of = Key(r);
                anchor = null;
                var topic = Shown(of, unify)?.ForMaterial(key, r.Set.Id, of, out anchor);
                if (topic != null) return topic;
            }
            anchor = of = null;
            return null;
        }

        private GuideBook Unite()
        {
            var sets = _rows.Select(r => r.Set.Id).Distinct().Where(id => Book(id) != null).ToList();
            if (sets.Count == 0) return null;
            // how many of the sets use each shared topic
            var users = sets.SelectMany(id => Book(id).Topics.Where(t => t.Shared)).GroupBy(t => t.Id).ToDictionary(g => g.Key, g => g.Count());
            var topics = new List<GuideTopic>();
            foreach (var id in sets)
            {
                var rows = _rows.Where(r => r.Set.Id == id).ToList();
                var mine = Book(id).Topics.Where(t => !t.Shared || users[t.Id] == 1).ToList();
                var wholes = rows.Where(r => r.Only == null).GroupBy(Key).Select(g => g.First()).ToList();
                if (wholes.Count > 0)
                {
                    // two weights of one set share its guides: their header takes neither weight's row colour
                    var owner = wholes.Count == 1 ? Key(wholes[0]) : null;
                    topics.AddRange(mine.Select(t => t.In(t.Shared ? null : id, owner, Words.SetName(wholes[0], true))));
                    continue;
                }
                // one header per tracked item, then the set's: its general topics and those of the items not tracked
                foreach (var r in rows.GroupBy(r => r.Only).Select(g => g.First()))
                {
                    var own = mine.Where(t => IsOf(t, r.Only)).ToList();
                    topics.AddRange(own.Select(t => t.In(id, Key(r), Words.SetName(r, true))));
                    mine = mine.Except(own).ToList();
                }
                topics.AddRange(mine.Select(t => t.In(t.Shared ? null : id, null, rows[0].Set.ShortLabel)));
            }
            topics.AddRange(sets.SelectMany(id => Book(id).Topics.Where(t => t.Shared && users[t.Id] > 1))
                .GroupBy(t => t.Id).Select(g => g.First().In(null, null, Loc.T("unify.several"))));
            return new GuideBook
            {
                Notice = sets.Select(id => Book(id).Notice).FirstOrDefault(n => !string.IsNullOrEmpty(n)),
                Topics = topics,
                Mentions = Mentions(),
            };
        }

        /// <summary>A gear topic is named after its item ("aurora", "aurora-collection" for "Accessory: Aurora").</summary>
        private static bool IsOf(GuideTopic t, string item)
        {
            var colon = item.IndexOf(": ", StringComparison.Ordinal);
            var name = colon < 0 ? item : item.Substring(colon + 2);
            var words = "-" + new string(name.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray()) + "-";
            return !t.Shared && words.Contains("-" + t.Id.Replace("-collection", "") + "-");
        }
    }
}
