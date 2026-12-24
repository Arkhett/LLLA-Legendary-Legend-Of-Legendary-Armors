// State kept between refreshes (state.json): day baselines, history, ticks, trades and the farming log.
using System;
using System.Collections.Generic;
using System.Linq;

namespace LLLA.Core
{
    /// <summary>
    /// What the module remembers between refreshes (state.json): the counts at the first refresh after daily reset,
    /// a refresh history for pace estimates, one snapshot per day for the History tab, and manual Done/Skip ticks.
    /// </summary>
    public class TrackerState
    {
        /// <summary>Most refresh entries kept in <see cref="History"/>.</summary>
        public const int MaxHistory = 500;

        /// <summary>UTC day "yyyy-MM-dd" -> that day's baseline; only the current day is kept.</summary>
        public Dictionary<string, DayState> Days = new Dictionary<string, DayState>();
        /// <summary>Refresh history for pace estimates, oldest first.</summary>
        public List<HistoryEntry> History = new List<HistoryEntry>();
        /// <summary>One snapshot per reset day and armor weight (History tab); at most <see cref="MaxDays"/> per weight.</summary>
        public List<DaySnapshot> Daily = new List<DaySnapshot>();
        /// <summary>Most day snapshots kept per weight.</summary>
        public const int MaxDays = 366;
        /// <summary>The stored tick values. They are in saved files: never translated or renamed.</summary>
        public const string TickDone = "Done", TickSkip = "Skip";
        /// <summary>Task id -> <see cref="TickDone"/> or <see cref="TickSkip"/>, valid only for <see cref="TicksDay"/>.</summary>
        public Dictionary<string, string> Ticks = new Dictionary<string, string>();
        /// <summary>UTC day the <see cref="Ticks"/> belong to.</summary>
        public string TicksDay;
        /// <summary>Today task ids with notifications on; kept across resets.</summary>
        public HashSet<string> Notify = new HashSet<string>();
        /// <summary>Today task ids turned off with Skip; kept across resets until Undo turns the task back on.</summary>
        public HashSet<string> Skipped = new HashSet<string>();
        /// <summary>Unix ms of the last "Reset timegate progress": the Timegate Plan's pace ignores refreshes before it (0 = never reset).</summary>
        public long TimegateSince;

        /// <summary>Convergence id -> weekly count last seen from the API, valid only for <see cref="ConvWeek"/> (see <see cref="Convergences"/>).</summary>
        public Dictionary<string, int> Conv = new Dictionary<string, int>();
        /// <summary>Week the <see cref="Conv"/> counts belong to.</summary>
        public string ConvWeek;
        /// <summary>Unix ms of the last convergence seen (or the Extractor button): the Extractor buff runs 6 h from it.</summary>
        public long ConvLastMs;

        /// <summary>
        /// A refresh read convergence <paramref name="id"/> at <paramref name="count"/> this week. A rise over the last count seen means
        /// a convergence was just done: the Extractor clock starts. Returns true when the state changed (save it).
        /// </summary>
        public bool SeeConv(string id, int count, DateTime nowUtc)
        {
            var week = Convergences.Week(nowUtc);
            var changed = false;
            if (ConvWeek != week) { Conv.Clear(); ConvWeek = week; changed = true; }
            var seen = Conv.TryGetValue(id, out var n);
            if (seen && n == count) return changed;
            // The first reading of a week is only a baseline: use the Extractor button for a convergence done before it.
            if (seen && count > n) ConvLastMs = Time.ToUnixMs(nowUtc);
            Conv[id] = count;
            return true;
        }

        /// <summary>When the Extractor buff from the last counted convergence ends; null when it has run out.</summary>
        public DateTime? ExtractorUntil(DateTime nowUtc)
        {
            if (ConvLastMs == 0) return null;
            var until = Time.FromUnixMs(ConvLastMs) + Convergences.Extractor;
            return until > nowUtc ? until : (DateTime?)null;
        }

        /// <summary>
        /// Vendor trades counted by hand (the API shows no vendor limits), valid only for <see cref="TradesWeek"/>: key -> trades this week,
        /// and key + "@" + UTC day -> trades that day for vendors with a daily cap (see <see cref="VendorLine"/>).
        /// </summary>
        public Dictionary<string, int> Trades = new Dictionary<string, int>();
        /// <summary>Week the <see cref="Trades"/> counts belong to.</summary>
        public string TradesWeek;

        /// <summary>This week's vendor trade counts; counts from an earlier week are dropped at weekly reset.</summary>
        public IDictionary<string, int> TradesFor(DateTime nowUtc) =>
            TradesWeek == Convergences.Week(nowUtc) ? Trades : new Dictionary<string, int>();

        /// <summary>One trade done: adds 1 to each key (a vendor's weekly key, and its day key when it has a daily cap).</summary>
        public void Trade(IEnumerable<string> keys, DateTime nowUtc)
        {
            var week = Convergences.Week(nowUtc);
            if (TradesWeek != week) { Trades = new Dictionary<string, int>(); TradesWeek = week; }
            foreach (var k in keys) Trades[k] = Trades.Get(k) + 1;
        }

        /// <summary>
        /// Vendor caps belong to the account, not the set: on a set switch the new set takes the trades counted under the old one.
        /// A later week replaces this one's counts; the same week keeps the higher count per key.
        /// </summary>
        public void TakeTrades(TrackerState from)
        {
            if (string.IsNullOrEmpty(from.TradesWeek) || string.CompareOrdinal(from.TradesWeek, TradesWeek ?? "") < 0) return;
            if (from.TradesWeek != TradesWeek) { Trades = new Dictionary<string, int>(from.Trades); TradesWeek = from.TradesWeek; return; }
            foreach (var kv in from.Trades) Trades[kv.Key] = Math.Max(Trades.Get(kv.Key), kv.Value);
        }

        /// <summary>UTC day -> material key -> buy-order price in copper (see <see cref="PriceHistory"/>).</summary>
        public Dictionary<string, Dictionary<string, long>> Prices = new Dictionary<string, Dictionary<string, long>>();

        /// <summary>Pieces announced on screen as ready to craft, "Weight:Slot" (see <see cref="Announce.NewlyReady"/>).</summary>
        public HashSet<string> ReadyShown = new HashSet<string>();

        /// <summary>The farming session log (Start / Stop on the Today tab).</summary>
        public FarmLog Farm = new FarmLog();

        /// <summary>Turns notifications of a Today task on or off.</summary>
        public void SetNotify(string taskId, bool on)
        {
            if (on) Notify.Add(taskId); else Notify.Remove(taskId);
        }

        /// <summary>
        /// Ticks that apply on <paramref name="day"/>: that day's Done ticks (dropped at reset) and "Skip" for every task in
        /// <see cref="Skipped"/> (kept across resets).
        /// </summary>
        public IDictionary<string, string> TicksFor(string day)
        {
            var ticks = TicksDay == day ? new Dictionary<string, string>(Ticks) : new Dictionary<string, string>();
            foreach (var id in Skipped ?? new HashSet<string>()) ticks[id] = TickSkip;
            return ticks;
        }

        /// <summary>
        /// Sets the manual tick of a task: "Done" for <paramref name="day"/> only, "Skip" until cleared; an empty value clears
        /// both. Done ticks of another day are dropped.
        /// </summary>
        public void SetTick(string day, string taskId, string value)
        {
            if (TicksDay != day) { Ticks = new Dictionary<string, string>(); TicksDay = day; }
            if (Skipped == null) Skipped = new HashSet<string>();
            Ticks.Remove(taskId);
            Skipped.Remove(taskId);
            if (value == TickSkip) Skipped.Add(taskId);
            else if (!string.IsNullOrEmpty(value)) Ticks[taskId] = value;
        }

        /// <summary>How long a piece seen outside the armory stays crafted: longer than the hour the API takes to renew the armory answer.</summary>
        private static readonly TimeSpan PieceMemory = TimeSpan.FromHours(2);
        /// <summary>"Weight:Slot" -> Unix ms a crafted piece was last seen outside the legendary armory (see <see cref="SeePiece"/>).</summary>
        public Dictionary<string, long> PieceSeen = new Dictionary<string, long>();

        /// <summary>
        /// True when the piece is seen outside the armory now, or was within <see cref="PieceMemory"/>: moving it into the armory
        /// leaves a gap until the API lists it there. Time-limited, so another account's pieces do not stay.
        /// </summary>
        public bool SeePiece(string weight, string slot, bool seen, DateTime nowUtc)
        {
            var key = weight + ":" + slot;
            var now = Time.ToUnixMs(nowUtc);
            if (seen) { PieceSeen[key] = now; return true; }
            if (!PieceSeen.TryGetValue(key, out var at)) return false;
            if (now - at <= PieceMemory.TotalMilliseconds) return true;
            PieceSeen.Remove(key);
            return false;
        }

        /// <summary>
        /// Starts a new day's baseline on the first refresh after reset, and appends this refresh to the history.
        /// </summary>
        public void Record(string day, IDictionary<string, long> snapshot, IEnumerable<MaterialRow> mats, double gold, DateTime nowUtc,
            string weight = null, IEnumerable<string> crafted = null)
        {
            if (!Days.ContainsKey(day)) Days = new Dictionary<string, DayState> { [day] = new DayState { Baseline = new Dictionary<string, long>(snapshot) } };
            var v = new Dictionary<string, long>();
            foreach (var m in mats) v[m.Key] = m.Got;   // made parts held included (see MaterialRow.Got)
            History.Add(new HistoryEntry { T = Time.ToUnixMs(nowUtc), V = v, Gold = gold, Weight = weight, Crafted = crafted?.ToList() });
            if (History.Count > MaxHistory) History = History.Skip(History.Count - MaxHistory).ToList();
        }

        /// <summary>
        /// Puts the snapshot in place of that day's earlier one (same weight), so each day keeps its last update.
        /// A replaced snapshot is never changed, only swapped: lists handed to the UI stay valid.
        /// </summary>
        public void RecordDay(DaySnapshot snap)
        {
            var list = Daily.Where(d => !(d.Day == snap.Day && d.Weight == snap.Weight)).ToList();
            list.Add(snap);
            var old = list.Where(d => d.Weight == snap.Weight).OrderByDescending(d => d.Day, StringComparer.Ordinal).Skip(MaxDays).ToList();
            Daily = list.Except(old).ToList();
        }

        /// <summary>The baseline counts of <paramref name="day"/>; empty when there are none.</summary>
        public IDictionary<string, long> BaselineFor(string day) =>
            Days.TryGetValue(day, out var d) && d.Baseline != null ? d.Baseline : new Dictionary<string, long>();
    }

    /// <summary>The baseline of one day.</summary>
    public class DayState
    {
        /// <summary>Counts by item and wallet key at the first refresh after reset.</summary>
        public Dictionary<string, long> Baseline = new Dictionary<string, long>();
    }

    /// <summary>One refresh in the history: time, held amount per material key, and gold.</summary>
    public class HistoryEntry
    {
        /// <summary>Unix time in milliseconds.</summary>
        public long T;
        /// <summary>Amount held per material key.</summary>
        public Dictionary<string, long> V = new Dictionary<string, long>();
        /// <summary>Gold in the wallet.</summary>
        public double Gold;
        /// <summary>Armor weight of the refresh and the slots crafted by then; null in entries saved without them.</summary>
        public string Weight;
        /// <inheritdoc cref="Weight"/>
        public List<string> Crafted;
    }
}
