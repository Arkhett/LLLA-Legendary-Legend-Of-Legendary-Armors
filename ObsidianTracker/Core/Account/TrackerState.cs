// State kept between refreshes (state.json): history, day snapshots and ticks of one set; what all sets share is in SharedState.
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace LLLA.Core
{
    /// <summary>
    /// What the module remembers between refreshes (state.json): the counts at the first refresh after daily reset,
    /// a refresh history for pace estimates, one snapshot per day for the History tab, and manual Done/Skip ticks.
    /// Prices, vendor trades, done deals, the farming log, the day baseline and the Extractor clock belong to the account: they live in <see cref="Shared"/>.
    /// </summary>
    public class TrackerState
    {
        /// <summary>Most refresh entries kept in <see cref="History"/>: a safety cap, <see cref="Thin"/> keeps far fewer.</summary>
        public const int MaxHistory = 500;
        /// <summary>Hours with one entry each, then days with one entry each, in <see cref="History"/>.</summary>
        private const int HourlyHours = 24, DailyDays = 15;

        /// <summary>True when state.json is there but could not be read (locked by another program): this progress is empty and must not be saved over it.</summary>
        [JsonIgnore] public bool Unreadable;

        /// <summary>The records all tracked sets share (shared.json); one of its own until the session hands out its store (<see cref="SharedState.Adopt"/>).</summary>
        [JsonIgnore] public SharedState Shared = new SharedState();

        /// <summary>What a state.json of an older version kept of the <see cref="Shared"/> records; null in newer files. Merged in by <see cref="SharedState.Adopt"/>.</summary>
        [JsonIgnore] internal SharedState Legacy;
        private SharedState Old => Legacy ?? (Legacy = new SharedState());
        // Read from older files, never written: these records now live in shared.json.
        [JsonProperty("days")] private Dictionary<string, DayState> OldDays { set => Old.Days = value; }
        [JsonProperty("prices")] private Dictionary<string, Dictionary<string, long>> OldPrices { set => Old.Prices = value; }
        [JsonProperty("trades")] private Dictionary<string, int> OldTrades { set => Old.Trades = value; }
        [JsonProperty("trades_week")] private string OldTradesWeek { set => Old.TradesWeek = value; }
        [JsonProperty("weekly_deals")] private List<ProvisionerShop.DoneDeal> OldWeeklyDeals { set => Old.WeeklyDeals = value; }
        [JsonProperty("daily_deals")] private List<ProvisionerShop.DoneDeal> OldDailyDeals { set => Old.DailyDeals = value; }
        [JsonProperty("deals_week")] private string OldDealsWeek { set => Old.DealsWeek = value; }
        [JsonProperty("deals_day")] private string OldDealsDay { set => Old.DealsDay = value; }
        [JsonProperty("deals_ms")] private long OldDealsMs { set => Old.DealsMs = value; }
        [JsonProperty("farm")] private FarmLog OldFarm { set => Old.Farm = value; }
        [JsonProperty("conv")] private Dictionary<string, int> OldConv { set => Old.Conv = value; }
        [JsonProperty("conv_week")] private string OldConvWeek { set => Old.ConvWeek = value; }
        [JsonProperty("conv_last_ms")] private long OldConvLastMs { set => Old.ConvLastMs = value; }

        /// <summary>An older file read on its own, not handed a store yet, keeps showing its records.</summary>
        [System.Runtime.Serialization.OnDeserialized]
        private void Loaded(System.Runtime.Serialization.StreamingContext context)
        {
            if (Legacy != null) Shared = Legacy;
        }

        /// <summary>UTC day "yyyy-MM-dd" -> that day's baseline; only the current day is kept (in <see cref="Shared"/>).</summary>
        [JsonIgnore] public Dictionary<string, DayState> Days { get => Shared.Days; set => Shared.Days = value; }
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
        /// <summary>Keys of the materials the user untracked on the Timegate Plan: shown at the bottom of its list, still counted everywhere.</summary>
        public HashSet<string> TimegateLast = new HashSet<string>();

        /// <summary>
        /// Vendor trades counted by hand (the API shows no vendor limits), valid only for <see cref="TradesWeek"/>: key -> trades this week,
        /// and key + "@" + UTC day -> trades that day for vendors with a daily cap (see <see cref="VendorLine"/>).
        /// </summary>
        [JsonIgnore] public Dictionary<string, int> Trades { get => Shared.Trades; set => Shared.Trades = value; }
        /// <summary>Week the <see cref="Trades"/> counts belong to.</summary>
        [JsonIgnore] public string TradesWeek { get => Shared.TradesWeek; set => Shared.TradesWeek = value; }

        /// <summary>This week's vendor trade counts; counts from an earlier week are dropped at weekly reset.</summary>
        public IDictionary<string, int> TradesFor(DateTime nowUtc) =>
            TradesWeek == Convergences.Week(nowUtc) ? Trades : new Dictionary<string, int>();

        /// <summary>One trade done: adds 1 to each key (a vendor's weekly key, and its day key when it has a daily cap).</summary>
        public void Trade(IEnumerable<string> keys, DateTime nowUtc)
        {
            var week = Convergences.Week(nowUtc);
            if (TradesWeek != week) { Trades = new Dictionary<string, int>(); TradesWeek = week; }
            var trades = new Dictionary<string, int>(Trades);   // a new one: another set's model may be reading the old one
            foreach (var k in keys) trades[k] = trades.Get(k) + 1;
            Trades = trades;
        }

        /// <summary>Purchases marked done in the "Efficient trading" window: weekly tabs, valid only for <see cref="DealsWeek"/>.</summary>
        [JsonIgnore] public List<ProvisionerShop.DoneDeal> WeeklyDeals { get => Shared.WeeklyDeals; set => Shared.WeeklyDeals = value; }
        /// <summary>The same for the daily vendors and the materials, valid only for <see cref="DealsDay"/>.</summary>
        [JsonIgnore] public List<ProvisionerShop.DoneDeal> DailyDeals { get => Shared.DailyDeals; set => Shared.DailyDeals = value; }
        /// <summary>Week the <see cref="WeeklyDeals"/> belong to.</summary>
        [JsonIgnore] public string DealsWeek { get => Shared.DealsWeek; set => Shared.DealsWeek = value; }
        /// <summary>UTC day of the <see cref="DailyDeals"/>.</summary>
        [JsonIgnore] public string DealsDay { get => Shared.DealsDay; set => Shared.DealsDay = value; }
        /// <summary>Unix ms of the last mark set or cleared.</summary>
        [JsonIgnore] public long DealsMs { get => Shared.DealsMs; set => Shared.DealsMs = value; }

        /// <summary>The purchases marked done that still count: weekly ones until weekly reset, the others until daily reset.</summary>
        public List<ProvisionerShop.DoneDeal> DealsFor(DateTime nowUtc) =>
            WeeklyNow(nowUtc).Concat(DailyNow(nowUtc)).ToList();

        private IEnumerable<ProvisionerShop.DoneDeal> WeeklyNow(DateTime nowUtc) =>
            DealsWeek == Convergences.Week(nowUtc) && WeeklyDeals != null ? WeeklyDeals : Enumerable.Empty<ProvisionerShop.DoneDeal>();

        private IEnumerable<ProvisionerShop.DoneDeal> DailyNow(DateTime nowUtc) =>
            DealsDay == Time.UtcDay(nowUtc) && DailyDeals != null ? DailyDeals : Enumerable.Empty<ProvisionerShop.DoneDeal>();

        /// <summary>
        /// Marks a purchase done until its reset (<paramref name="weekly"/> or daily), or clears the mark of that vendor and item.
        /// Marks from before the reset are dropped.
        /// </summary>
        public void MarkDeal(bool weekly, ProvisionerShop.Deal deal, bool done, DateTime nowUtc)
        {
            var vendor = deal.Vendor?.Key;
            var list = (weekly ? WeeklyNow(nowUtc) : DailyNow(nowUtc)).ToList();   // a new list: the UI may be reading the old one
            var old = list.FirstOrDefault(d => d.Vendor == vendor && d.Id == deal.Offer.Id);
            if (old != null) list.Remove(old);
            if (done)
                list.Add(new ProvisionerShop.DoneDeal
                {
                    Vendor = vendor, Id = deal.Offer.Id, Trades = deal.Trades + (old?.Trades ?? 0), Copper = deal.Copper + (old?.Copper ?? 0),
                    // the held units it used, saved so a new window or a restart still holds them back until a newer read
                    Spent = deal.Spent + (old?.Spent ?? 0), SpentMs = deal.Spent > 0 ? Time.ToUnixMs(nowUtc) : old?.SpentMs ?? 0,
                    SpentFrom = old != null && old.Spent > 0 ? old.SpentFrom : deal.SpentFrom,
                });
            if (weekly) { WeeklyDeals = list; DealsWeek = Convergences.Week(nowUtc); }
            else { DailyDeals = list; DealsDay = Time.UtcDay(nowUtc); }
            DealsMs = Time.ToUnixMs(nowUtc);
        }

        /// <summary>UTC day -> material key -> buy-order price in copper (see <see cref="PriceHistory"/>).</summary>
        [JsonIgnore] public Dictionary<string, Dictionary<string, long>> Prices { get => Shared.Prices; set => Shared.Prices = value; }

        /// <summary>Pieces announced on screen as ready to craft, "Weight:Slot" (see <see cref="Announce.NewlyReady"/>).</summary>
        public HashSet<string> ReadyShown = new HashSet<string>();

        /// <summary>The farming session log (Start / Stop on the Today tab).</summary>
        [JsonIgnore] public FarmLog Farm { get => Shared.Farm; set => Shared.Farm = value; }

        /// <summary>Turns notifications of a Today task on or off.</summary>
        public void SetNotify(string taskId, bool on)
        {
            if (on) Notify.Add(taskId); else Notify.Remove(taskId);
        }

        /// <summary>Untracks a material on the Timegate Plan (its row moves to the bottom), or tracks it again.</summary>
        public void SetTimegateLast(string key, bool last)
        {
            // A new set each time: a model may share the old one.
            var keys = new HashSet<string>(TimegateLast ?? new HashSet<string>());
            if (last) keys.Add(key); else keys.Remove(key);
            TimegateLast = keys;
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
        /// The progress the same set in another weight is built on: a copy, so this weight's day baselines stay as they are, but
        /// with the shared <see cref="ReadyShown"/>, <see cref="PieceSeen"/> and <see cref="Shared"/>. The keys of the first two start with the
        /// weight, and what the other weight adds has to last until the next refresh.
        /// </summary>
        public TrackerState ForOtherWeight()
        {
            var copy = JsonConvert.DeserializeObject<TrackerState>(JsonConvert.SerializeObject(this, Req.JsonSettings), Req.JsonSettings);
            copy.ReadyShown = ReadyShown;
            copy.PieceSeen = PieceSeen;
            copy.Shared = Shared;
            return copy;
        }

        /// <summary>Takes the pace history and day snapshots that a model built on <paramref name="copy"/> (<see cref="ForOtherWeight"/>) recorded there.</summary>
        public void TakeBack(TrackerState copy)
        {
            History = copy.History;
            Daily = copy.Daily;
        }

        /// <summary>
        /// Starts a new day's baseline on the first refresh after reset, and appends this refresh to the history.
        /// </summary>
        public void Record(string day, IDictionary<string, long> snapshot, IEnumerable<MaterialRow> mats, double gold, DateTime nowUtc,
            string weight = null, IEnumerable<string> crafted = null, string after = "")
        {
            Shared.RecordBaseline(day, snapshot);
            var v = new Dictionary<string, long>();
            foreach (var m in mats) v[m.Key] = m.Got;   // made parts held included (see MaterialRow.Got)
            var entry = new HistoryEntry { T = Time.ToUnixMs(nowUtc), V = v, Gold = gold, Weight = weight, Crafted = crafted?.ToList(), After = after };
            // A new list each time: the UI thread may be reading the old one.
            History = Thin(History, entry.T, TimegateSince).Append(entry).ToList();
            if (History.Count > MaxHistory) History = History.Skip(History.Count - MaxHistory).ToList();
        }

        /// <summary>
        /// The entries worth keeping, so the history covers the 14 days the pace looks back: per weight and place in the list of sets the first of each hour for a day,
        /// then the first of each UTC day, none over 15 days old. The first entry since the last timegate reset always stays: the pace starts from it.
        /// </summary>
        private static IEnumerable<HistoryEntry> Thin(IEnumerable<HistoryEntry> entries, long nowMs, long since)
        {
            var seen = new HashSet<string>();
            foreach (var h in entries)
            {
                var hours = (nowMs - h.T) / 3600000.0;
                if (hours > DailyDays * 24) continue;
                var at = Time.FromUnixMs(h.T);
                var kind = h.Weight + "|" + h.After + "|";
                var firstOfDay = seen.Add(kind + Time.UtcDay(at));
                var firstOfHour = seen.Add(kind + Time.UtcDay(at) + "|" + at.Hour);
                var firstSince = h.T >= since && seen.Add(kind + "since");
                if (firstOfDay || firstSince || (firstOfHour && hours <= HourlyHours)) yield return h;
            }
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
        /// <summary>The sets that took materials first at that refresh (<see cref="TrackerModel.After"/>); null in entries saved without it.</summary>
        public string After;
    }
}
