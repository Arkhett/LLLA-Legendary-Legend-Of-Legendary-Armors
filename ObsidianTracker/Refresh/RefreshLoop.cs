// Reads the account from the GW2 API on a worker thread and hands the result to the UI thread.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Blish_HUD;
using Blish_HUD.Modules.Managers;
using Gw2Sharp.WebApi.V2.Models;
using LLLA.Api;
using LLLA.Core;
using LLLA.Sets;
using Newtonsoft.Json;

namespace LLLA.Refresh
{
    /// <summary>
    /// One account read at a time: checks the key, reads the account, builds the model and saves progress, all on a worker
    /// thread. The UI thread picks the results up from the Pending properties and clears them; nothing here touches a control.
    /// </summary>
    internal sealed class RefreshLoop
    {
        private static readonly Logger Logger = Logger.GetLogger(typeof(RefreshLoop));

        /// <summary>How often the account is read while the window is open.</summary>
        public static readonly TimeSpan AutoRefresh = TimeSpan.FromMinutes(5);
        /// <summary>Retry pace right after the daily reset, until the API shows the new day.</summary>
        public static readonly TimeSpan DayRetry = TimeSpan.FromMinutes(1);
        /// <summary>The API permissions a read needs (PvP is optional and asked for separately).</summary>
        public static readonly TokenPermission[] Needed =
        {
            TokenPermission.Account, TokenPermission.Inventories, TokenPermission.Characters,
            TokenPermission.Progression, TokenPermission.Unlocks, TokenPermission.Wallet,
        };

        private readonly SetSession _session;
        private readonly Gw2ApiManager _api;
        private readonly Func<bool> _hasModel;
        private readonly Func<ArmorWeight> _weight;
        private readonly Func<string> _firstPiece;
        private readonly Func<string, string, HashSet<string>> _omitted;

        /// <summary>
        /// A loop over <paramref name="session"/>'s set. The functions give the UI-side choices a read needs: whether a model
        /// is shown, the picked weight, the "Farm first" slot and the omitted slots of a set and weight.
        /// </summary>
        public RefreshLoop(SetSession session, Gw2ApiManager api, Func<bool> hasModel, Func<ArmorWeight> weight,
            Func<string> firstPiece, Func<string, string, HashSet<string>> omitted)
        {
            _session = session;
            _api = api;
            _hasModel = hasModel;
            _weight = weight;
            _firstPiece = firstPiece;
            _omitted = omitted;
        }

        /// <summary>The static API data cache file (cache.json), kept between starts.</summary>
        public string CachePath;

        private volatile bool _stopped;
        // Blish's blocked-web-access notice was shown: once per session, not on every 5-minute retry.
        private bool _httpNoticeShown;
        private int _running, _rerun;
        private long _lastRunTicks = DateTime.MinValue.Ticks;

        /// <summary>When the last read started or ended; the auto refresh counts from it.</summary>
        public DateTime LastRefreshUtc
        {
            get => new DateTime(Interlocked.Read(ref _lastRunTicks), DateTimeKind.Utc);
            private set => Interlocked.Exchange(ref _lastRunTicks, value.Ticks);
        }

        private volatile TrackerModel _pendingModel;
        private volatile AccountSnapshot _pendingTimes;
        private volatile string _pendingMessage;
        private volatile bool _pendingFailNotice;
        private volatile ApiHealth.Facts _apiFacts;
        private int _apiGen;

        /// <summary>A model built by a read, for the UI thread to show; null when none is waiting.</summary>
        public TrackerModel PendingModel { get => _pendingModel; set => _pendingModel = value; }
        /// <summary>The pending model's API times (data age, renewals); picked up with it.</summary>
        public AccountSnapshot PendingTimes { get => _pendingTimes; set => _pendingTimes = value; }
        /// <summary>A text for every account tab (no key, loading, failure); null when none is waiting.</summary>
        public string PendingMessage { get => _pendingMessage; set => _pendingMessage = value; }
        /// <summary>A read failed while older numbers are shown; the UI thread tells the user.</summary>
        public bool PendingFailNotice { get => _pendingFailNotice; set => _pendingFailNotice = value; }
        /// <summary>What the last read saw of the API (key, permissions, PvP read, failure).</summary>
        public ApiHealth.Facts ApiFacts => _apiFacts;
        /// <summary>Counts changes of <see cref="ApiFacts"/>, so the views redraw them only when they change.</summary>
        public int ApiGen => Volatile.Read(ref _apiGen);

        /// <summary>True while a read runs (the window shows a spinner).</summary>
        public bool Running => Volatile.Read(ref _running) == 1;

        /// <summary>No read starts after this; one already running drops its result.</summary>
        public void Stop() => _stopped = true;

        /// <summary>
        /// Runs one read on a worker thread unless one is already running. With <paramref name="rerun"/> (weight or set change),
        /// a running read starts another one as soon as it ends instead of the change waiting for the next auto refresh.
        /// </summary>
        public void Start(bool rerun = false)
        {
            if (_stopped) return;
            if (rerun) Interlocked.Exchange(ref _rerun, 1);
            if (Interlocked.CompareExchange(ref _running, 1, 0) != 0) return;
            Interlocked.Exchange(ref _rerun, 0);
            // Set before the run so a failing API is retried at the auto-refresh pace, not every second.
            LastRefreshUtc = DateTime.UtcNow;
            Task.Run(async () =>
            {
                try { await RunAsync(); }
                finally
                {
                    Interlocked.Exchange(ref _running, 0);
                    if (Interlocked.Exchange(ref _rerun, 0) == 1) Start();
                }
            });
        }

        private void SetApiFacts(ApiHealth.Facts facts)
        {
            _apiFacts = facts;
            Interlocked.Increment(ref _apiGen);
        }

        private async Task RunAsync()
        {
            var facts = new ApiHealth.Facts { ReadsPvp = _session.Req?.ReadsPvp ?? false };
            if (!_api.HasPermissions(new[] { TokenPermission.Account }))
            {
                facts.NoKey = true;
                SetApiFacts(facts);
                PendingMessage = "No API access yet. In Blish HUD settings > API Keys, add a key for the account of the character you are playing, then log in to that character.";
                return;
            }
            facts.Missing = Needed.Where(p => !_api.HasPermissions(new[] { p })).Select(p => p.ToString().ToLowerInvariant()).ToList();
            if (facts.Missing.Count > 0 || !_api.HasPermissions(Needed))
            {
                SetApiFacts(facts);
                PendingMessage = "The API key lacks a permission. Create a key with account, characters, inventories, progression, unlocks and wallet, then allow them for this module.";
                return;
            }

            var gen = Volatile.Read(ref _session.WeightGen);
            var req = _session.Req;
            var second = _session.SecondReq;
            if (req == null)
            {
                PendingMessage = _session.MissingText(_weight());
                return;
            }

            try
            {
                if (!_hasModel())
                    PendingMessage = "Reading your account for " + req.Weight.ToLowerInvariant() + " armor...\n"
                        + "The GW2 API renews account data every 5 minutes, so the first read can take a while.";
                var cache = StaticCache.Load(CachePath, DateTime.UtcNow);
                var pvp = (req.ReadsPvp || second?.ReadsPvp == true) && _api.HasPermissions(new[] { TokenPermission.Pvp });
                facts.PvpAllowed = pvp;
                var snap = await new AccountReader(_api.Gw2ApiClient, cache).ReadAsync(req, pvp, second);
                if (_stopped) return;
                facts.PvpFailed = snap.Account?.Pvp?.Failed == true;
                SetApiFacts(facts);
                cache.Save();

                TrackerModel model;
                lock (_session.Lock)
                {
                    // The set changed while this ran: _session.State belongs to the other set; leave it alone.
                    if (gen != Volatile.Read(ref _session.WeightGen)) return;
                    model = Tracker.Build(req, snap.Account, snap.Catalog, snap.Plan, _session.State, DateTime.UtcNow, TimeZoneInfo.Local, _firstPiece(), _omitted(req.Set.Id, req.Weight));
                    if (second != null && snap.Plan2 != null) model.Second = BuildSecond(model, second, snap);
                    _session.SaveState();
                }
                LastRefreshUtc = DateTime.UtcNow;
                // The weight changed while this ran: the model is for another weight, and the rerun reads the current one.
                if (gen != Volatile.Read(ref _session.WeightGen)) return;
                PendingTimes = snap;
                PendingModel = model;
                SaveRead(req, snap);
            }
            catch (UnauthorizedAccessException ex)
            {
                // Security software can block writes to the module folder; Blish tells the user how to allow it.
                Logger.Warn(ex, "Could not save cache.json or state.json.");
                Blish_HUD.Debug.Contingency.NotifyFileSaveAccessDenied(_session.StateFile, "saving the tracker's progress");
                PendingMessage = "Could not save to the module folder: it is blocked (see the Blish HUD message).";
            }
            catch (Exception ex)
            {
                // Warn, not Error: API outages must not reach Blish's error reporting.
                Logger.Warn(ex, "Update failed.");
                // A firewall or security program blocking Blish's web access: Blish tells the user how to allow it.
                if (!_httpNoticeShown && HttpBlocked(ex))
                {
                    _httpNoticeShown = true;
                    Blish_HUD.Debug.Contingency.NotifyHttpAccessDenied("reading the Guild Wars 2 API");
                }
                var rejected = ex is Gw2Sharp.WebApi.Exceptions.InvalidAccessTokenException || ex is Gw2Sharp.WebApi.Exceptions.AuthorizationRequiredException;
                facts.LastFail = ex is Gw2Sharp.WebApi.Exceptions.TooManyRequestsException ? ApiHealth.Fail.Busy
                    : rejected ? ApiHealth.Fail.KeyRejected : ApiHealth.Fail.Other;
                SetApiFacts(facts);
                PendingMessage = facts.LastFail == ApiHealth.Fail.Busy ? "The GW2 API is busy. Try Update in a minute."
                    : rejected ? ApiHealth.KeyRejectedText
                    : "Could not read the GW2 API. Try Update in a minute.";
                if (_hasModel()) PendingFailNotice = true;
            }
        }

        /// <summary>
        /// True when the failure is the one Blish's docs give for blocked web access: HRESULT -2147467259 (E_FAIL, also every
        /// socket error) anywhere in the exception's inner chain.
        /// </summary>
        private static bool HttpBlocked(Exception ex)
        {
            const int AccessBlocked = -2147467259;
            for (var e = ex; e != null; e = e.InnerException)
            {
                if (e.HResult == AccessBlocked) return true;
                if (e is AggregateException agg && agg.InnerExceptions.Any(HttpBlocked)) return true;
            }
            return false;
        }

        /// <summary>Worker thread, after a good read: keep it for the next start or switch. A failed write only costs that.</summary>
        private void SaveRead(Req req, AccountSnapshot snap)
        {
            try
            {
                var saved = new SavedAccount { Set = req.Set.Id, Weight = req.Weight, DataUtc = snap.DataUtc, Account = snap.Account, Catalog = snap.Catalog, Plan = snap.Plan };
                StateStore.WriteAtomic(_session.SavedPath(req.Set.Id, req.Weight), saved.ToJson());
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "Could not save the account read.");
            }
        }

        /// <summary>
        /// "Farm more than one legendary armor": the second armor's model from the same read, built from what the first armor
        /// leaves (<see cref="Tracker.Reserve"/>). The same set in another weight shares one state.json: its model is built on a
        /// copy, so the first armor's day baselines stay as they are, and only its day of History is written back. Call under the lock.
        /// </summary>
        private TrackerModel BuildSecond(TrackerModel first, Req second, AccountSnapshot snap)
        {
            Tracker.Focus(first, null);
            var acc = Tracker.Reserve(snap.Account, first);
            var shared = _session.SecondShared;
            var state = shared ? JsonConvert.DeserializeObject<TrackerState>(JsonConvert.SerializeObject(_session.State, Req.JsonSettings), Req.JsonSettings) : _session.SecondState;
            var model = Tracker.Build(second, acc, snap.Catalog, snap.Plan2, state, DateTime.UtcNow, TimeZoneInfo.Local, null, _omitted(second.Set.Id, second.Weight));
            Tracker.Focus(model, null);
            model.IsSecond = true;
            if (shared)
            {
                _session.State.RecordDay(History.Snapshot(model));
                model.Days = History.Days(_session.State.Daily, second.Weight);
            }
            return model;
        }

        /// <summary>
        /// With no model yet: builds one from the saved read and hands it over, so the tabs fill at once while the API is
        /// read again. It is built on a copy of the progress, so saved numbers never reach the history or the since-reset
        /// baseline; the live model replaces it when the read ends.
        /// </summary>
        public void ShowSaved()
        {
            var req = _session.Req;
            if (req == null || _hasModel()) return;
            try
            {
                var path = _session.SavedPath(_session.Id, req.Weight);
                if (!System.IO.File.Exists(path)) return;
                var saved = SavedAccount.FromJson(System.IO.File.ReadAllText(path), _session.Id, req.Weight);
                if (saved == null) return;
                TrackerModel model;
                lock (_session.Lock)
                {
                    var copy = JsonConvert.DeserializeObject<TrackerState>(JsonConvert.SerializeObject(_session.State, Req.JsonSettings), Req.JsonSettings);
                    model = Tracker.Build(req, saved.Account, saved.Catalog, saved.Plan, copy, DateTime.UtcNow, TimeZoneInfo.Local, _firstPiece(), _omitted(req.Set.Id, req.Weight));
                }
                model.Saved = true;
                PendingTimes = new AccountSnapshot { DataUtc = saved.DataUtc };
                PendingModel = model;
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "Could not show the saved account read.");
            }
        }
    }
}
