// Tips of the Today tab: the tip data, the facts that select them and the text filling.
// Reads Data/tips.json; fed with facts by the Today tab.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace LLLA.Core
{
    /// <summary>One entry of Data/tips.json: shown on the Today tab while its "when" fact holds.</summary>
    public class Tip
    {
        /// <summary>Tip id; Kind ("warn" marks a warning); name of the fact that must hold; text with {name} placeholders.</summary>
        public string Id, Kind, When, Text;
        /// <summary>True for a warning tip (Kind "warn").</summary>
        public bool IsWarning => Kind == "warn";
    }

    /// <summary>What is true right now, for picking tips: the names of the facts that hold, and the values their texts fill in.</summary>
    public class TipFacts
    {
        /// <summary>Names of the facts that hold; "always" always does.</summary>
        public HashSet<string> On = new HashSet<string> { "always" };
        /// <summary>Values for the {name} placeholders of tip texts.</summary>
        public Dictionary<string, string> Vars = new Dictionary<string, string>();

        /// <summary>An independent copy.</summary>
        public TipFacts Copy() => new TipFacts { On = new HashSet<string>(On), Vars = new Dictionary<string, string>(Vars) };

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

        /// <summary>Weekly rows still to do: pending and tracked.</summary>
        public static List<TodayRow> WeeklyOpen(IEnumerable<TodayRow> rows) =>
            rows.Where(r => r.Task.Period == "Weekly" && r.Status == TaskStatus.Pending && !r.Untracked).ToList();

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
                .Select(t => new Tip { Id = t.Id, Kind = t.Kind, When = t.When, Text = Fill(t.Text, facts.Vars) })
                .ToList();

        /// <summary>Replaces each {name} with its value; unknown names stay as they are.</summary>
        public static string Fill(string text, IDictionary<string, string> vars) =>
            vars.Aggregate(text ?? "", (s, kv) => s.Replace("{" + kv.Key + "}", kv.Value));

        /// <summary>Facts from the Today rows and the clock alone (reset warnings).</summary>
        public static void AddResets(TipFacts f, IList<TodayRow> rows, DateTime nowUtc, bool weekly = true)
        {
            int Left(string period) => rows.Count(r => r.Task.Period == period && r.Status == TaskStatus.Pending);
            var toWeekly = Time.NextWeeklyReset(nowUtc) - nowUtc;
            var toDaily = Time.NextDailyReset(nowUtc) - nowUtc;
            var open = WeeklyOpen(rows);
            if (weekly && open.Count > 0 && WeeklyWindow(nowUtc))
                f.Set("weeklyResetSoon", ("weeklyLeft", open.Count.ToString()), ("weeklyIn", Text.Until(toWeekly.TotalMilliseconds)),
                    ("weeklyTasks", string.Join(", ", open.Select(r => r.Task.Task))));
            if (Left("Daily") > 0 && toDaily.TotalHours < DailyHours)
                f.Set("dailyResetSoon", ("dailyLeft", Left("Daily").ToString()), ("dailyIn", Text.Until(toDaily.TotalMilliseconds)));
        }

        /// <summary>Facts that change only with the model: a piece ready to craft, gold, crafting level, finish date (resets and reminders are added each second).</summary>
        public static TipFacts Facts(TrackerModel M)
        {
            var f = new TipFacts();
            var ready = Views.Pieces(M).FirstOrDefault(p => !p.Crafted && !p.Omitted && p.Pct >= 1);
            if (ready != null) f.Set("pieceReady", ("piece", Words.Slot(ready.Piece.Slot)));
            var o = Views.Overview(M);
            if (o.GoldNeeded > o.WalletGold) f.Set("goldShort", ("goldGap", Text.N((long)Math.Ceiling(o.GoldNeeded - o.WalletGold))));
            if (o.CraftLevel < CraftMax) f.Set("craftLow", ("craft", o.CraftLevel.ToString()), ("discipline", Words.Craft(Views.Craft(M).Discipline) ?? Loc.Data("Crafting")));
            if (!Views.Timegates(M).BottleneckDays.HasValue) f.Set("noFinishDate");
            var bags = InBags(M);
            if (bags.Count > 0)
                f.Set("matsInBags", ("bagCount", Text.N(bags.Sum(b => b.Count))),
                    ("bagItems", string.Join(", ", bags.Take(3).Select(b => Text.N(b.Count) + " " + b.Name)) + (bags.Count > 3 ? ", ..." : "")));
            return f;
        }

        /// <summary>Places in <see cref="AccountData.Where"/> that are not a character's bags.</summary>
        public static readonly HashSet<string> AccountPlaces = new HashSet<string> { "Material storage", "Bank", "Shared slots" };

        /// <summary>
        /// Tracked item materials the armor still needs that sit in character bags, most first: the material's name and how many
        /// all characters hold. Info-only rows and wallet currencies are left out.
        /// </summary>
        public static List<(string Name, long Count)> InBags(TrackerModel M) =>
            M.Mats.Where(m => !m.Def.InfoOnly && m.Def.Kind == "item" && m.Need > 0 && M.Acc.Where.ContainsKey(m.Def.Id))
                  .Select(m => (m.Name, Count: M.Acc.Where[m.Def.Id].Where(kv => !AccountPlaces.Contains(kv.Key)).Sum(kv => kv.Value)))
                  .Where(x => x.Count > 0).OrderByDescending(x => x.Count).ToList();
    }
}
