// What all tracked sets share (shared.json): prices, vendor trades, done deals, the farming log, the day baseline, the amounts held per day
// and the Extractor clock.
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace LLLA.Core
{
    /// <summary>
    /// The account's records that belong to no set (shared.json): a set tracked later shows the prices and amounts of the materials
    /// it shares with the others from the first day. Every <see cref="TrackerState"/> of a session points at the same one
    /// (<see cref="TrackerState.Shared"/>); state.json files of older versions are merged in once (<see cref="Adopt"/>).
    /// </summary>
    public class SharedState
    {
        /// <summary>The file in the save folder, next to the set folders.</summary>
        public const string FileName = "shared.json";
        /// <summary>Most days kept in <see cref="Amounts"/>.</summary>
        public const int MaxAmountDays = TrackerState.MaxDays;

        /// <summary>True when shared.json is there but could not be read (locked by another program): it must not be saved over.</summary>
        [JsonIgnore] public bool Unreadable;

        /// <summary>UTC day -> material key -> buy-order price in copper (see <see cref="PriceHistory"/>).</summary>
        public Dictionary<string, Dictionary<string, long>> Prices = new Dictionary<string, Dictionary<string, long>>();
        /// <summary>UTC day of the last complete price history fill from DataWars2 (see <see cref="PriceFill"/>).</summary>
        public string PricesFilledDay;
        /// <summary>Vendor trades counted by hand (see <see cref="TrackerState.Trades"/>), valid only for <see cref="TradesWeek"/>.</summary>
        public Dictionary<string, int> Trades = new Dictionary<string, int>();
        /// <summary>Week the <see cref="Trades"/> counts belong to.</summary>
        public string TradesWeek;
        /// <summary>Purchases marked done (see <see cref="TrackerState.MarkDeal"/>): weekly ones, valid for <see cref="DealsWeek"/>, the others for <see cref="DealsDay"/>.</summary>
        public List<ProvisionerShop.DoneDeal> WeeklyDeals = new List<ProvisionerShop.DoneDeal>(), DailyDeals = new List<ProvisionerShop.DoneDeal>();
        /// <summary>Week of the <see cref="WeeklyDeals"/> and UTC day of the <see cref="DailyDeals"/>.</summary>
        public string DealsWeek, DealsDay;
        /// <summary>Unix ms of the last mark set or cleared.</summary>
        public long DealsMs;
        /// <summary>The farming session log (Start / Stop on the Today tab).</summary>
        public FarmLog Farm = new FarmLog();
        /// <summary>UTC day -> counts by item and wallet key at the first refresh after reset; only the current day is kept.</summary>
        public Dictionary<string, DayState> Days = new Dictionary<string, DayState>();
        /// <summary>UTC day -> the amounts the account held at that day's last refresh (see <see cref="AmountDay"/>).</summary>
        public Dictionary<string, AmountDay> Amounts = new Dictionary<string, AmountDay>();
        /// <summary>Sets whose day snapshots have been merged in (<see cref="Adopt"/>).</summary>
        public HashSet<string> Merged = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>Convergence id -> weekly count last seen from the API, valid only for <see cref="ConvWeek"/> (see <see cref="Convergences"/>).</summary>
        public Dictionary<string, int> Conv = new Dictionary<string, int>();
        /// <summary>Week the <see cref="Conv"/> counts belong to.</summary>
        public string ConvWeek;
        /// <summary>Unix ms of the last convergence seen (or the Extractor button): the Extractor buff runs 6 h from it.</summary>
        public long ConvLastMs;

        /// <summary>
        /// Sets whose state.json still holds records only this store has now (<see cref="Adopt"/> took them out of the progress): their
        /// state.json is saved only once shared.json is, so a save of shared.json that fails loses nothing.
        /// </summary>
        [JsonIgnore] public HashSet<string> Held = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>
        /// Makes <paramref name="state"/> (the progress of set <paramref name="set"/>) use this store. What its state.json kept of these
        /// records under an older version is merged in, each time it is there (merging again changes nothing); the first time a set comes,
        /// its day snapshots fill the amounts this store lacks, their keys turned into kind and id by <paramref name="idOf"/> (the set's
        /// material key -> <see cref="Unified.IdOf"/>, null for a key it does not know). Without <paramref name="idOf"/> no snapshot is taken.
        /// </summary>
        public void Adopt(string set, TrackerState state, Func<string, string> idOf = null)
        {
            if (state.Legacy != null)
            {
                Take(state.Legacy);
                Held.Add(set);
            }
            if (Merged.Add(set) && idOf != null) TakeDays(state.Daily, idOf);
            state.Legacy = null;
            state.Shared = this;
        }

        /// <summary>The material key -> kind and id (<see cref="Unified.IdOf"/>) of <paramref name="mats"/>; null for a key they do not have or give to two materials.</summary>
        public static Func<string, string> IdsOf(IEnumerable<Material> mats)
        {
            var ids = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var m in mats.Where(m => m?.Key != null))
            {
                var id = Unified.IdOf(m);
                ids[m.Key] = ids.TryGetValue(m.Key, out var had) && had != id ? null : id;
            }
            return key => ids.TryGetValue(key, out var id) ? id : null;
        }

        /// <summary>
        /// Merges <paramref name="from"/> in. Vendor caps and convergence counts: a later week replaces this one's counts, the same week keeps
        /// the higher count per key; the Extractor clock keeps the later start. The done marks and the farm log changed last win as a whole,
        /// so a cleared mark stays cleared. Prices: days and keys this store lacks are added. Amounts: days this store lacks are added; on a
        /// day both have, the later refresh wins and the other adds the keys it lacks. The day baseline: the newer day wins, the same day adds
        /// the keys this store lacks.
        /// </summary>
        public void Take(SharedState from)
        {
            if (from.Farm != null && from.Farm.LastMs > (Farm?.LastMs ?? 0))
            {
                Farm = from.Farm;
                from.Farm = new FarmLog();
            }
            if (from.DealsMs > DealsMs)
            {
                WeeklyDeals = from.WeeklyDeals;
                DailyDeals = from.DailyDeals;
                DealsWeek = from.DealsWeek;
                DealsDay = from.DealsDay;
                DealsMs = from.DealsMs;
            }
            TakeTrades(from);
            TakeConv(from);
            // trimmed before it is handed out: the UI thread may be reading the prices
            var prices = Union(Prices, from.Prices, (a, b) => Union(a, b, (x, y) => x));
            PriceHistory.Trim(prices);
            Prices = prices;
            if (string.CompareOrdinal(from.PricesFilledDay ?? "", PricesFilledDay ?? "") > 0) PricesFilledDay = from.PricesFilledDay;
            Amounts = Union(Amounts, from.Amounts, (a, b) => a.T >= b.T ? Joined(a, b) : Joined(b, a));
            TrimAmounts();
            var day = Last(from.Days?.Keys);
            var mine = Last(Days.Keys);
            if (day == null || (mine != null && string.CompareOrdinal(day, mine) < 0)) return;
            Days = day == mine
                ? new Dictionary<string, DayState> { [day] = new DayState { Baseline = Union(Days[day].Baseline ?? new Dictionary<string, long>(), from.Days[day].Baseline ?? new Dictionary<string, long>(), (x, y) => x) } }
                : new Dictionary<string, DayState> { [day] = from.Days[day] };
        }

        /// <summary>The amounts of <paramref name="later"/>, with the keys only <paramref name="earlier"/> has.</summary>
        private static AmountDay Joined(AmountDay later, AmountDay earlier) =>
            new AmountDay { T = later.T, Gold = later.Gold, V = Union(later.V, earlier.V, (x, y) => x) };

        private void TakeConv(SharedState from)
        {
            ConvLastMs = Math.Max(ConvLastMs, from.ConvLastMs);
            if (string.IsNullOrEmpty(from.ConvWeek) || string.CompareOrdinal(from.ConvWeek, ConvWeek ?? "") < 0) return;
            if (from.ConvWeek != ConvWeek) { Conv = new Dictionary<string, int>(from.Conv ?? new Dictionary<string, int>()); ConvWeek = from.ConvWeek; return; }
            var conv = new Dictionary<string, int>(Conv);
            foreach (var kv in from.Conv ?? new Dictionary<string, int>()) conv[kv.Key] = Math.Max(conv.TryGetValue(kv.Key, out var n) ? n : 0, kv.Value);
            Conv = conv;
        }

        private void TakeTrades(SharedState from)
        {
            if (string.IsNullOrEmpty(from.TradesWeek) || string.CompareOrdinal(from.TradesWeek, TradesWeek ?? "") < 0) return;
            if (from.TradesWeek != TradesWeek) { Trades = new Dictionary<string, int>(from.Trades); TradesWeek = from.TradesWeek; return; }
            var trades = new Dictionary<string, int>(Trades);
            foreach (var kv in from.Trades) trades[kv.Key] = Math.Max(trades.Get(kv.Key), kv.Value);
            Trades = trades;
        }

        /// <summary>
        /// Fills the amounts this store lacks from a set's day snapshots (state.json of an older version): per material the highest count of
        /// the set's weights, as the set listed first saw what the whole account held. A day this store has keeps its counts and gets only
        /// the materials it lacks. <paramref name="idOf"/> turns the set's material keys into kind and id; a key it does not know is left out.
        /// </summary>
        private void TakeDays(IEnumerable<DaySnapshot> daily, Func<string, string> idOf)
        {
            var add = new Dictionary<string, AmountDay>();
            foreach (var s in daily ?? Enumerable.Empty<DaySnapshot>())
            {
                if (s?.Day == null || s.V == null) continue;
                Amounts.TryGetValue(s.Day, out var had);
                if (!add.TryGetValue(s.Day, out var a))
                    add[s.Day] = a = had == null ? new AmountDay { T = s.T, Gold = s.Gold } : new AmountDay { T = had.T, Gold = had.Gold, V = new Dictionary<string, long>(had.V) };
                if (had == null && s.T > a.T) { a.T = s.T; a.Gold = s.Gold; }
                foreach (var kv in s.V)
                {
                    var id = idOf(kv.Key);
                    if (id != null && had?.V.ContainsKey(id) != true) a.V[id] = Math.Max(a.V.Get(id), kv.Value);
                }
            }
            var days = add.Where(kv => kv.Value.V.Count > 0).ToList();
            if (days.Count == 0) return;
            var amounts = new Dictionary<string, AmountDay>(Amounts);
            foreach (var kv in days) amounts[kv.Key] = kv.Value;
            Amounts = amounts;
            TrimAmounts();
        }

        /// <summary>
        /// Puts what one set read at this refresh into today's amounts: the counts of its materials <paramref name="mats"/> (<paramref name="counts"/>,
        /// by material key) replace those materials' (by kind and id, <see cref="Unified.IdOf"/>: "tickets" is another currency in another set),
        /// the other sets' stay. A new dictionary each time: the UI thread may be reading the old one.
        /// </summary>
        public void RecordAmounts(string day, long t, double gold, IEnumerable<Material> mats, IDictionary<string, long> counts)
        {
            var amounts = new Dictionary<string, AmountDay>(Amounts);
            var v = amounts.TryGetValue(day, out var old) ? new Dictionary<string, long>(old.V) : new Dictionary<string, long>();
            foreach (var m in mats)
                if (counts.TryGetValue(m.Key, out var n)) v[Unified.IdOf(m)] = n;
            amounts[day] = new AmountDay { T = t, Gold = gold, V = v };
            Amounts = amounts;
            TrimAmounts();
        }

        /// <summary>How many of <paramref name="m"/> the account held on day <paramref name="a"/>; false when that day has no count of it.</summary>
        public static bool TryAmount(AmountDay a, Material m, out long n) => a.V.TryGetValue(Unified.IdOf(m), out n);

        /// <summary>
        /// Amounts kept by material key (as test builds of 1.2.0 saved them) get kind and id keys: <paramref name="idOf"/> gives a key's kind
        /// and id over every set, null for one two sets give to different materials ("tickets"), whose counts are mixed and dropped.
        /// </summary>
        public void Rekey(Func<string, string> idOf)
        {
            if (!Amounts.Values.Any(a => a?.V != null && a.V.Keys.Any(IsMaterialKey))) return;
            var amounts = new Dictionary<string, AmountDay>();
            foreach (var kv in Amounts.Where(kv => kv.Value?.V != null))
            {
                var v = kv.Value.V.Where(x => !IsMaterialKey(x.Key)).ToDictionary(x => x.Key, x => x.Value);
                foreach (var x in kv.Value.V.Where(x => IsMaterialKey(x.Key)))
                    if (idOf(x.Key) is string id && !v.ContainsKey(id)) v[id] = x.Value;
                amounts[kv.Key] = new AmountDay { T = kv.Value.T, Gold = kv.Value.Gold, V = v };
            }
            Amounts = amounts;
        }

        // A kind and id key always has a colon (Unified.IdOf); a material key never does.
        private static bool IsMaterialKey(string key) => key.IndexOf(':') < 0;

        /// <summary>
        /// A refresh read convergence <paramref name="id"/> at <paramref name="count"/> this week. A rise over the last count seen means
        /// a convergence was just done: the Extractor clock starts. Returns true when the store changed (save it).
        /// </summary>
        public bool SeeConv(string id, int count, DateTime nowUtc)
        {
            var week = Convergences.Week(nowUtc);
            var changed = false;
            if (ConvWeek != week) { Conv = new Dictionary<string, int>(); ConvWeek = week; changed = true; }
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
        /// Starts a new day's baseline on the first refresh after reset; later in the day only keys not seen yet that day are added
        /// (a set tracked after reset), so the counts at reset stay.
        /// </summary>
        public void RecordBaseline(string day, IDictionary<string, long> snapshot)
        {
            if (!Days.TryGetValue(day, out var had)) { Days = new Dictionary<string, DayState> { [day] = new DayState { Baseline = new Dictionary<string, long>(snapshot) } }; return; }
            if (snapshot.Keys.All(had.Baseline.ContainsKey)) return;
            Days = new Dictionary<string, DayState> { [day] = new DayState { Baseline = Union(had.Baseline, new Dictionary<string, long>(snapshot), (x, y) => x) } };
        }

        /// <summary>A copy that shares nothing with this one: a model built on it never writes here.</summary>
        public SharedState Copy() =>
            JsonConvert.DeserializeObject<SharedState>(JsonConvert.SerializeObject(this, Req.JsonSettings), Req.JsonSettings);

        private void TrimAmounts()
        {
            if (Amounts.Count <= MaxAmountDays) return;
            var keep = Amounts.Keys.OrderByDescending(d => d, StringComparer.Ordinal).Take(MaxAmountDays).ToList();
            Amounts = keep.ToDictionary(d => d, d => Amounts[d]);
        }

        private static string Last(IEnumerable<string> days) => days?.OrderByDescending(d => d, StringComparer.Ordinal).FirstOrDefault();

        /// <summary>A new dictionary with every key of both; a key in both takes <paramref name="both"/>(mine, theirs).</summary>
        private static Dictionary<string, T> Union<T>(Dictionary<string, T> mine, Dictionary<string, T> theirs, Func<T, T, T> both)
        {
            var all = new Dictionary<string, T>(mine ?? new Dictionary<string, T>());
            foreach (var kv in theirs ?? new Dictionary<string, T>())
                all[kv.Key] = all.TryGetValue(kv.Key, out var had) ? both(had, kv.Value) : kv.Value;
            return all;
        }
    }

    /// <summary>The amounts the account held at one day's last refresh, for the materials of every set tracked that day.</summary>
    public class AmountDay
    {
        /// <summary>Unix time in milliseconds of the refresh.</summary>
        public long T;
        /// <summary>Gold in the wallet.</summary>
        public double Gold;
        /// <summary>
        /// Kind and id of a material (<see cref="Unified.IdOf"/>) -> how many of it the whole account holds (<see cref="TrackerModel.Raw"/>): no
        /// units inside made gifts and no further holdings counted for it, nothing taken by other sets. Days merged from a state.json of an older
        /// version hold that set's <see cref="DaySnapshot.V"/> instead, made gifts held included.
        /// </summary>
        public Dictionary<string, long> V = new Dictionary<string, long>();
    }
}
