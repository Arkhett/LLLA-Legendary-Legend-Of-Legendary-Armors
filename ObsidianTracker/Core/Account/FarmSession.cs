// Farming sessions started and stopped by hand: material and gold gains between Start and a refresh.
using System;
using System.Collections.Generic;
using System.Linq;

namespace LLLA.Core
{
    /// <summary>
    /// A farming session started and stopped by hand: the tracked materials and wallet gold at Start, and at each refresh the
    /// gains since then (unopened containers counted), valued at buy-order prices, with gold per hour. Finished sessions are kept
    /// (the last <see cref="MaxRuns"/>, oldest first) in state.json; the 11th drops the oldest.
    /// </summary>
    public class FarmLog
    {
        /// <summary>How many finished sessions are kept.</summary>
        public const int MaxRuns = 10;
        /// <summary>Unix ms of Start; 0 when no session runs.</summary>
        public long StartMs;
        /// <summary>Kind and id of a material (<see cref="AllSets.FarmKeys"/>) -> count at Start (see <see cref="Counts"/>); sessions started before 1.2.0 keep the material key.</summary>
        public Dictionary<string, long> Start = new Dictionary<string, long>();
        /// <summary>Armor weight and slots crafted at Start; null in sessions started without them.</summary>
        public string StartWeight;
        /// <inheritdoc cref="StartWeight"/>
        public List<string> StartCrafted;
        /// <summary>Slots crafted at Start in every tracked set, by <see cref="TrackerModel.Key"/>; null in sessions started before it (they use <see cref="StartCrafted"/>).</summary>
        public Dictionary<string, List<string>> StartCraftedOf;
        /// <summary>Wallet copper at Start.</summary>
        public long StartCopper;
        /// <summary>Finished sessions, oldest first.</summary>
        public List<FarmRun> Runs = new List<FarmRun>();

        /// <summary>True while a session runs.</summary>
        public bool Running => StartMs != 0;

        /// <summary>When the log was last used: the running session's start or the last session's end (ms), 0 when never.</summary>
        public long LastMs => Math.Max(StartMs, Runs.Count == 0 ? 0 : Runs.Max(r => r.EndMs));

        /// <summary>Oldest account data a session may start or stop on.</summary>
        public static readonly TimeSpan MaxDataAge = TimeSpan.FromMinutes(15);

        /// <summary>True when the counts are live (not <paramref name="saved"/> from an earlier start) and under <see cref="MaxDataAge"/> old.</summary>
        public static bool CanToggle(bool saved, DateTime dataUtc, DateTime nowUtc) => !saved && nowUtc - dataUtc < MaxDataAge;

        /// <summary>Count per material at a refresh: held (made parts held included, see <see cref="MaterialRow.Got"/>) plus unopened containers.</summary>
        public static Dictionary<string, long> Counts(IEnumerable<MaterialRow> mats)
        {
            var list = mats.ToList();
            var keys = AllSets.FarmKeys(list);
            return Enumerable.Range(0, list.Count).ToDictionary(i => keys[i], i => list[i].Got + list[i].Pending);
        }

        /// <summary>Starts a session: records the material counts and wallet copper at <paramref name="nowUtc"/>.</summary>
        public void Begin(IEnumerable<MaterialRow> mats, long copper, DateTime nowUtc, string weight = null, IEnumerable<string> crafted = null)
        {
            StartMs = Time.ToUnixMs(nowUtc);
            Start = Counts(mats);
            StartCopper = copper;
            StartWeight = weight;
            StartCrafted = crafted?.ToList();
            StartCraftedOf = null;
        }

        /// <summary>Starts a session over every tracked set (<see cref="TrackerModel.All"/> of <paramref name="first"/>): the rows of <see cref="AllSets.FarmRows"/> and each set's crafted slots.</summary>
        public void Begin(TrackerModel first, long copper, DateTime nowUtc)
        {
            Begin(AllSets.FarmRows(first), copper, nowUtc, first.Req.Row, first.Crafted);
            StartCraftedOf = first.All.GroupBy(m => m.Key).ToDictionary(g => g.Key, g => g.First().Crafted?.ToList());
        }

        /// <summary>Ends the session and keeps its summary; null when none was running.</summary>
        public FarmRun End(IList<MaterialRow> mats, long copper, DateTime nowUtc, IDictionary<string, long> spent = null)
        {
            if (!Running) return null;
            var run = Measure(mats, copper, nowUtc, spent);
            Runs.Add(run);
            if (Runs.Count > MaxRuns) Runs = Runs.Skip(Runs.Count - MaxRuns).ToList();
            StartMs = 0;
            Start = new Dictionary<string, long>();
            return run;
        }

        /// <summary>
        /// Materials that went into pieces crafted since Start in any tracked set (key of <see cref="AllSets.FarmKeys"/> -> count): they stay
        /// gains of the session. A later set's material counts under the farm row of the same material (<see cref="Unified.IdOf"/>); one with no farm row is left out.
        /// </summary>
        public Dictionary<string, long> Spent(TrackerModel first)
        {
            var farmed = new HashSet<string>(AllSets.FarmKeys(AllSets.FarmRows(first)));
            var spent = new Dictionary<string, long>();
            // a session started without StartCraftedOf counts the first set's pieces only
            foreach (var m in StartCraftedOf == null ? new[] { first } : first.All)
            {
                var before = StartCraftedOf == null ? (StartWeight == first.Req.Row ? StartCrafted : null) : StartCraftedOf.TryGetValue(m.Key, out var had) ? had : null;
                foreach (var x in History.Spent(m, before, m.Crafted))
                    if (m.ByKey.TryGetValue(x.Key, out var row) && farmed.Contains(Unified.IdOf(row.Def)))
                        spent[Unified.IdOf(row.Def)] = spent.Get(Unified.IdOf(row.Def)) + x.Value;
            }
            return spent;
        }

        /// <summary>The running session's gains so far (materials that went up, wallet gold change) and their value.</summary>
        public FarmRun Measure(IList<MaterialRow> mats, long copper, DateTime nowUtc, IDictionary<string, long> spent = null)
        {
            var run = new FarmRun { StartMs = StartMs, EndMs = Time.ToUnixMs(nowUtc), Copper = copper - StartCopper };
            var keys = AllSets.FarmKeys(mats);
            for (var i = 0; i < mats.Count; i++)
            {
                var m = mats[i];
                var d = m.Got + m.Pending - (Start.TryGetValue(keys[i], out var s) || Start.TryGetValue(m.Key, out s) ? s : m.Got + m.Pending) + (spent?.Get(keys[i]) ?? 0);
                if (d <= 0) continue;
                run.Gains[m.Def.Name] = d;
                if (m.Tradable && (m.Order ?? m.Buy) is long o) run.ValueCopper += d * o;
            }
            return run;
        }
    }

    /// <summary>The result of one session: its time span, the wallet gold change and the material gains with their value.</summary>
    public class FarmRun
    {
        /// <summary>Unix ms of start and end; wallet copper change; buy-order value of the gains in copper.</summary>
        public long StartMs, EndMs, Copper, ValueCopper;
        /// <summary>Material name in English (as in the set data) -> amount gained.</summary>
        public Dictionary<string, long> Gains = new Dictionary<string, long>();

        /// <summary>Length of the session in hours.</summary>
        public double Hours => Math.Max(0, EndMs - StartMs) / 3600000.0;
        /// <summary>Gold gained plus the buy-order value of the materials gained.</summary>
        public double Gold => (Copper + ValueCopper) / 10000.0;
        /// <summary>Gold per hour; 0 for sessions under one minute.</summary>
        public double GoldPerHour => Hours < 1.0 / 60 ? 0 : Gold / Hours;

        /// <summary>"1h 05m: +120 Static Charge, +3 Glob of Ectoplasm (top 5) | 2.1g, 1.9 g/h".</summary>
        public string Summary(int max = 5)
        {
            var mins = (long)(Hours * 60);
            var gains = Gains.OrderByDescending(g => g.Value).Take(max).Select(g => "+" + Text.N(g.Value) + " " + Names.Of(g.Key)).ToList();
            if (Gains.Count > max) gains.Add(Loc.F("surplus.more", Gains.Count - max));
            return Text.Hours(mins) + ": " + (gains.Count == 0 ? Loc.T("farmsession.none") : string.Join(", ", gains))
                + "  |  " + Loc.F("farmsession.gold", Text.D(Gold, "0.0"), Text.D(GoldPerHour, "0.0"));
        }
    }
}
