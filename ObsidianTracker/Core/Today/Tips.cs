// Tips of the Today tab: the tip data, the facts that select them and the text filling.
// Reads tips.json (a set's and the shared one); fed with facts by the Today tab.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace LLLA.Core
{
    /// <summary>One entry of a tips.json file: shown on the Today tab while its "when" fact holds.</summary>
    public class Tip
    {
        /// <summary>Tip id; Kind ("warn" marks a warning); name of the fact that must hold; text with {name} placeholders.</summary>
        public string Id, Kind, When, Text;
        /// <summary>True for a warning tip (Kind "warn").</summary>
        public bool IsWarning => Kind == "warn";
        /// <summary>Rows shown under the text, one per character (the materials-in-bags tips); null for none.</summary>
        [JsonIgnore] public List<BagRow> Rows;
    }

    /// <summary>One character's bags in a tip: the character and what it holds of the tracked materials, most first.</summary>
    public class BagRow
    {
        /// <summary>Character name.</summary>
        public string Character;
        /// <summary>The materials it holds, each with its set (for the icon and tooltip) and count.</summary>
        public List<(TrackerModel M, MaterialRow Mat, long Count)> Mats;
    }

    /// <summary>What is true right now, for picking tips: the names of the facts that hold, and the values their texts fill in.</summary>
    public class TipFacts
    {
        /// <summary>Names of the facts that hold; "always" always does.</summary>
        public HashSet<string> On = new HashSet<string> { "always" };
        /// <summary>Values for the {name} placeholders of tip texts.</summary>
        public Dictionary<string, string> Vars = new Dictionary<string, string>();
        /// <summary>Rows for the tips of a fact, by the fact's name (<see cref="Tip.Rows"/>).</summary>
        [JsonIgnore] public Dictionary<string, List<BagRow>> Rows = new Dictionary<string, List<BagRow>>();

        /// <summary>An independent copy.</summary>
        public TipFacts Copy() => new TipFacts { On = new HashSet<string>(On), Vars = new Dictionary<string, string>(Vars), Rows = new Dictionary<string, List<BagRow>>(Rows) };

        /// <summary>Marks <paramref name="fact" /> as holding and stores its placeholder values.</summary>
        public void Set(string fact, params (string Key, string Value)[] vars)
        {
            On.Add(fact);
            foreach (var (k, v) in vars) Vars[k] = v;
        }
    }

    /// <summary>Loads the tips and picks the ones to show.</summary>
    public static class Tips
    {
        /// <summary>Hours before the weekly reset in which the weekly notices appear (from Friday 07:30 UTC), hours before the daily reset for the daily tip; crafting rating at which a discipline is maxed.</summary>
        public const int WeeklyHours = 72, DailyHours = 3, CraftMax = 500;

        /// <summary>True from <see cref="WeeklyHours"/> before the weekly reset until it comes.</summary>
        public static bool WeeklyWindow(DateTime nowUtc) => (Time.NextWeeklyReset(nowUtc) - nowUtc).TotalHours < WeeklyHours;

        /// <summary>Weekly rows still open, counted like the Today pills (<see cref="Today.OpenIn"/>): to do or to tick by hand, tracked.</summary>
        public static List<TodayRow> WeeklyOpen(IEnumerable<TodayRow> rows) =>
            rows.Where(r => r.Task.Period == "Weekly" && (r.Status == TaskStatus.Pending || r.Status == TaskStatus.Check) && !r.Untracked && Today.Counts(r)).ToList();

        /// <summary>The weekly notice text, or null outside the window or with nothing open: time left and the open tasks by name.</summary>
        public static string WeeklyNotice(IList<TodayRow> rows, DateTime nowUtc)
        {
            var open = WeeklyOpen(rows);
            if (open.Count == 0 || !WeeklyWindow(nowUtc)) return null;
            return Loc.F("notice.weekly", Text.Until((Time.NextWeeklyReset(nowUtc) - nowUtc).TotalMilliseconds),
                string.Join(", ", open.Select(r => r.Task.Task)));
        }

        /// <summary>Reads the tips from a stream holding tips.json; empty when it holds nothing.</summary>
        public static List<Tip> Load(Stream s)
        {
            using (var r = new StreamReader(s))
                return JsonConvert.DeserializeObject<List<Tip>>(r.ReadToEnd()) ?? new List<Tip>();
        }

        /// <summary>The tips whose fact holds and that the user has not hidden, warnings first, texts filled in.</summary>
        public static List<Tip> Pick(IEnumerable<Tip> tips, TipFacts facts, ICollection<string> hidden) =>
            tips.Where(t => facts.On.Contains(t.When) && !hidden.Contains(t.Id))
                .OrderBy(t => t.IsWarning ? 0 : 1)
                .Select(t => new Tip { Id = t.Id, Kind = t.Kind, When = t.When, Text = Fill(t.Text, facts.Vars), Rows = facts.Rows.TryGetValue(t.When, out var rows) ? rows : null })
                .ToList();

        /// <summary>Replaces each {name} with its value; unknown names stay as they are.</summary>
        public static string Fill(string text, IDictionary<string, string> vars) =>
            vars.Aggregate(text ?? "", (s, kv) => s.Replace("{" + kv.Key + "}", kv.Value));

        /// <summary>Facts from the Today rows and the clock alone (reset warnings).</summary>
        public static void AddResets(TipFacts f, IList<TodayRow> rows, DateTime nowUtc, bool weekly = true)
        {
            int Left(string period) => Today.OpenIn(rows, period);
            var toWeekly = Time.NextWeeklyReset(nowUtc) - nowUtc;
            var toDaily = Time.NextDailyReset(nowUtc) - nowUtc;
            var open = WeeklyOpen(rows);
            if (weekly && open.Count > 0 && WeeklyWindow(nowUtc))
                f.Set("weeklyResetSoon", ("weeklyLeft", open.Count.ToString()), ("weeklyIn", Text.Until(toWeekly.TotalMilliseconds)),
                    ("weeklyTasks", string.Join(", ", open.Select(r => r.Task.Task))));
            if (Left("Daily") > 0 && toDaily.TotalHours < DailyHours)
                f.Set("dailyResetSoon", ("dailyLeft", Left("Daily").ToString()), ("dailyIn", Text.Until(toDaily.TotalMilliseconds)));
        }

        /// <summary>
        /// Facts that change only with the model: a piece ready to craft, gold, crafting level, finish date (resets and reminders are added each second).
        /// They cover every tracked set (<see cref="TrackerModel.All"/> of <paramref name="M"/>): a fact holds when it holds for one of them and names the
        /// first such set's piece or discipline; the gold gap adds up the sets' needs, and the bag list names each material once.
        /// Gold and bags also say which case holds: one tracked set or several, one character holding materials or several.
        /// </summary>
        public static TipFacts Facts(TrackerModel M)
        {
            var f = new TipFacts();
            var all = M.All.ToList();
            var ready = all.SelectMany(m => Views.Pieces(m).Select(p => (M: m, P: p))).FirstOrDefault(x => !x.P.Crafted && !x.P.Omitted && x.P.Pct >= 1);
            // with several sets tracked the slot alone does not say which legendary: the set goes first, as in the Shopping list title
            if (ready.P != null)
                f.Set("pieceReady", ("piece", (all.Count > 1 ? Words.WithWeight(Words.SetName(ready.M.Req), ready.M.Req) + " - " : "") + Words.Slot(ready.P.Piece.Slot)));
            var views = all.Select(m => (M: m, O: Views.Overview(m))).ToList();
            // each later set is built from what the sets before it leave, so their gold needs add up; the wallet is the account's (the first set's)
            var gap = views.Sum(v => v.O.GoldNeeded) - views[0].O.WalletGold;
            if (gap > 0)
            {
                f.Set("goldShort", ("goldGap", Text.N((long)Math.Ceiling(gap))));
                // a set whose pieces are picked counts each wanted piece or copy still to craft as a legendary of its own; an armor set with one left is one
                f.Set(all.Sum(m => { var left = m.Req.Pieces.Count(p => !m.Omitted.Contains(p.Slot) && !m.Crafted.Contains(p.Slot)); return m.Req.Set.PickPieces ? left : Math.Min(left, 1); }) > 1 ? "goldShortAll" : "goldShortOne");
            }
            var low = views.FirstOrDefault(v => !v.M.Req.Set.Weightless && v.O.CraftLevel < CraftMax);
            if (low.M != null) f.Set("craftLow", ("craft", low.O.CraftLevel.ToString()), ("discipline", Words.Craft(Views.Craft(low.M).Discipline) ?? Loc.Data("Crafting")));
            if (all.Select(Views.Timegates).Any(plan => !plan.FinishDays.HasValue && plan.Rows.Any(r => r.Mat.Left > 0))) f.Set("noFinishDate");
            // an account count is the same in every set that lists the material
            var bags = all.SelectMany(InBags).GroupBy(b => b.Name).Select(g => (Name: g.Key, Count: g.Max(b => b.Count))).OrderByDescending(b => b.Count).ToList();
            if (bags.Count == 0) return f;
            var count = ("bagCount", Text.N(bags.Sum(b => b.Count)));
            // the materials go under the text, a row per character (Tip.Rows)
            var chars = ByCharacter(all);
            var fact = chars.Count > 1 ? "matsInBags" : "matsInOneBag";
            f.Set(fact, count, ("character", chars[0].Character));
            f.Rows[fact] = chars;
            return f;
        }

        /// <summary>What each character holds of the materials <see cref="InBags"/> lists for <paramref name="all"/>, the fullest character first.</summary>
        private static List<BagRow> ByCharacter(IList<TrackerModel> all) =>
            all.SelectMany(M => Needed(M).Select(m => (M, Mat: m, Where: M.Acc.Where[m.Def.Id])))
               .GroupBy(x => x.Mat.Name).Select(g => g.First())
               .SelectMany(x => x.Where.Where(kv => !AccountPlaces.Contains(kv.Key) && kv.Value > 0).Select(kv => (Character: kv.Key, x.M, x.Mat, Count: kv.Value)))
               .GroupBy(x => x.Character)
               .OrderByDescending(g => g.Sum(x => x.Count))
               .Select(g => new BagRow { Character = g.Key, Mats = g.OrderByDescending(x => x.Count).Select(x => (x.M, x.Mat, (long)x.Count)).ToList() })
               .ToList();

        /// <summary>Places in <see cref="AccountData.Where"/> that are not a character's bags.</summary>
        public static readonly HashSet<string> AccountPlaces = new HashSet<string> { "Material storage", "Bank", "Shared slots" };

        /// <summary>
        /// Tracked item materials the armor still needs that sit in character bags, most first: the material's name and how many
        /// all characters hold. Info-only rows and wallet currencies are left out.
        /// </summary>
        public static List<(string Name, long Count)> InBags(TrackerModel M) =>
            Needed(M).Select(m => (m.Name, Count: M.Acc.Where[m.Def.Id].Where(kv => !AccountPlaces.Contains(kv.Key)).Sum(kv => kv.Value)))
                  .Where(x => x.Count > 0).OrderByDescending(x => x.Count).ToList();

        /// <summary>The item materials still needed that the account holds somewhere.</summary>
        private static IEnumerable<MaterialRow> Needed(TrackerModel M) =>
            M.Mats.Where(m => !m.Def.InfoOnly && m.Def.Kind == "item" && m.Need > 0 && M.Acc.Where.ContainsKey(m.Def.Id));
    }
}
