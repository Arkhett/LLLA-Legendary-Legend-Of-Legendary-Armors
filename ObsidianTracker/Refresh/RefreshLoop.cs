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

namespace LLLA.Refresh
{
    /// <summary>
    /// One account read at a time: checks the key, reads the account, builds the model and saves progress, all on a worker
    /// thread. The UI thread picks the results up from the Pending properties and clears them; nothing here touches a control.
    /// </summary>
    internal sealed partial class RefreshLoop
    {
        private static readonly Logger Logger = Logger.GetLogger(typeof(RefreshLoop));

        /// <summary>How often the account is read, with the window open or closed (the API's cache time).</summary>
        public static readonly TimeSpan AutoRefresh = TimeSpan.FromMinutes(5);
        /// <summary>Retry pace right after the daily reset, until the API shows the new day.</summary>
        public static readonly TimeSpan DayRetry = TimeSpan.FromMinutes(1);
        /// <summary>The API permissions a read needs (PvP and trading post are optional and asked for separately).</summary>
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
        private readonly Func<Req, HashSet<string>> _omitted;

        /// <summary>
        /// A loop over <paramref name="session"/>'s set. The functions give the UI-side choices a read needs: whether a model
        /// is shown, the picked weight, the "Farm first" slot and the omitted slots of a set and weight.
        /// </summary>
        public RefreshLoop(SetSession session, Gw2ApiManager api, Func<bool> hasModel, Func<ArmorWeight> weight,
            Func<string> firstPiece, Func<Req, HashSet<string>> omitted)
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
        // Blish's blocked-web-access and blocked-saving notices were shown: once per session, not on every 5-minute retry.
        private bool _httpNoticeShown, _saveNoticeShown;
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
            var facts = new ApiHealth.Facts { ReadsPvp = new[] { _session.Req }.Concat(_session.More).Any(r => r != null && Today.ReadsPvp(r, _omitted(r))) };
            if (!_api.HasPermissions(new[] { TokenPermission.Account }))
            {
                facts.NoKey = true;
                SetApiFacts(facts);
                PendingMessage = ApiHealth.ReadingText;
                return;
            }
            facts.Missing = Needed.Where(p => !_api.HasPermissions(new[] { p })).Select(p => p.ToString().ToLowerInvariant()).ToList();
            if (facts.Missing.Count > 0 || !_api.HasPermissions(Needed))
            {
                SetApiFacts(facts);
                PendingMessage = Loc.T("refresh.permission");
                return;
            }

            var gen = Volatile.Read(ref _session.WeightGen);
            var req = _session.Req;
            var reqs = new[] { req }.Concat(_session.More).ToList();
            if (req == null)
            {
                PendingMessage = _session.MissingText(_weight());
                return;
            }

            StaticCache cache = null;
            try
            {
                if (!_hasModel()) PendingMessage = ApiHealth.ReadingText;
                cache = StaticCache.Load(CachePath, DateTime.UtcNow);
                var pvp = reqs.Any(r => r.ReadsPvp) && _api.HasPermissions(new[] { TokenPermission.Pvp });
                facts.PvpAllowed = pvp;
                var snap = await new AccountReader(_api.Gw2ApiClient, cache).ReadAsync(reqs, pvp, _api.HasPermissions(new[] { TokenPermission.Tradingpost }));
                if (_stopped) return;
                facts.PvpFailed = snap.Account?.Pvp?.Failed == true;
                facts.OldPricesUtc = snap.Catalog.OldPricesUtc;
                SetApiFacts(facts);

                TrackerModel model;
                lock (_session.Lock)
                {
                    // The set changed while this ran: _session.State belongs to the other set; leave it alone.
                    if (gen != Volatile.Read(ref _session.WeightGen)) return;
                    _session.ReloadUnreadable();
                    // A finished price history download goes into the live store only (never a saved-data view's copy), then is saved below.
                    PriceFill.Apply(_session.Shared, Time.UtcDay(DateTime.UtcNow));
                    model = Tracker.BuildAll(reqs.Zip(snap.Plans, (r, p) => (r, p)).ToList(), snap.Account, snap.Catalog, _session.StateOf, DateTime.UtcNow, TimeZoneInfo.Local, _firstPiece(), _omitted);
                    _session.SaveState();
                }
                LastRefreshUtc = DateTime.UtcNow;
                // The weight changed while this ran: the model is for another weight, and the rerun reads the current one.
                if (gen != Volatile.Read(ref _session.WeightGen)) return;
                PendingTimes = snap;
                PendingModel = model;
                SaveRead(reqs, snap);
                // Once a day, on its own thread: the past days the price history lacks; a refresh then merges and saves them.
                DataWars2.StartIfDue(model, () => Start(rerun: true));
            }
            catch (UnauthorizedAccessException ex)
            {
                Logger.Warn(ex, "Could not save state.json.");
                NotifySaveBlocked(_session.StateFileOf(_session.Id));
                PendingMessage = Loc.T("refresh.saveBlocked");
            }
            catch (Exception ex)
            {
                // Warn, not Error: API outages must not reach Blish's error reporting.
                Logger.Warn(ex, "Update failed.");
                // A firewall or security program blocking Blish's web access: Blish tells the user how to allow it.
                if (!_httpNoticeShown && HttpBlocked(ex))
                {
                    _httpNoticeShown = true;
                    Blish_HUD.Debug.Contingency.NotifyHttpAccessDenied(Loc.T("refresh.blish.reading"));
                }
                var rejected = ex is Gw2Sharp.WebApi.Exceptions.InvalidAccessTokenException || ex is Gw2Sharp.WebApi.Exceptions.AuthorizationRequiredException;
                facts.LastFail = ex is Gw2Sharp.WebApi.Exceptions.TooManyRequestsException ? ApiHealth.Fail.Busy
                    : rejected ? ApiHealth.Fail.KeyRejected : ApiHealth.Fail.Other;
                SetApiFacts(facts);
                PendingMessage = facts.LastFail == ApiHealth.Fail.Busy ? Loc.T("refresh.busy")
                    : rejected ? ApiHealth.KeyRejectedText
                    : Loc.T("refresh.failed");
                if (_hasModel()) PendingFailNotice = true;
            }
            finally
            {
                // After a failed read too: the definitions it did fetch are not asked again.
                if (!_stopped) SaveCache(cache);
            }
        }

        /// <summary>Writes cache.json. A failed write only costs a slower next read, so it never fails this one.</summary>
        private void SaveCache(StaticCache cache)
        {
            if (cache == null) return;
            try { cache.Save(); }
            catch (Exception ex)
            {
                Logger.Warn(ex, "Could not save cache.json.");
                if (ex is UnauthorizedAccessException) NotifySaveBlocked(CachePath);
            }
        }

        /// <summary>Security software can block writes to the module folder: Blish tells the user how to allow it, once per session.</summary>
        private void NotifySaveBlocked(string path)
        {
            if (_saveNoticeShown) return;
            _saveNoticeShown = true;
            Blish_HUD.Debug.Contingency.NotifyFileSaveAccessDenied(path, Loc.T("refresh.blish.saving"));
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
    }
}
