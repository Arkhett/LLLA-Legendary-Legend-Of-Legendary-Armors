// Blish HUD module class and composition root: lifecycle (load, update, unload), the set session and the refresh loop.
// The other parts of the class are in the Settings, UI/Shell and Hud folders.
using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Blish_HUD;
using Blish_HUD.Controls;
using Blish_HUD.Modules;
using Blish_HUD.Modules.Managers;
using Gw2Sharp.WebApi.V2.Models;
using Microsoft.Xna.Framework;
using LLLA.Api;
using LLLA.Core;
using LLLA.Refresh;
using LLLA.Sets;
using LLLA.UI;
using Point = Microsoft.Xna.Framework.Point;

namespace LLLA
{
    /// <summary>
    /// Blish HUD entry point: reads the account through Blish HUD's Gw2Sharp client, runs Core and shows the tabs.
    /// Updates on load, on subtoken change, on a set or weight change, on the Update button, when the corner icon or key opens the window, every 5 minutes whether the window is open or not, and at daily reset.
    /// </summary>
    [Export(typeof(Module))]
    public partial class LLLAModule : Module
    {
        // The tracked set, its data and its saved progress.
        private readonly SetSession _session = new SetSession();
        // Reads the account on a worker thread; Update picks its results up.
        private readonly RefreshLoop _loop;
        // Once-a-second tick time, and the API facts generation the views show (-1: redraw).
        private DateTime _lastSecond = DateTime.MinValue;
        private int _apiShown = -1;
        // When the module started: a missing key gives no warning right away (ApiHealth.KeyGrace).
        private DateTime _startedUtc;
        // UI thread: when the API made the shown account data, and the parts it renews only every few minutes.
        private DateTime _dataUtc;
        private List<Renewal> _renewals = new List<Renewal>();

        /// <summary>The module's embedded files (icon, textures) as Blish HUD provides them.</summary>
        internal ContentsManager ContentsManager => ModuleParameters.ContentsManager;
        /// <summary>Blish HUD's GW2 API client and key permissions for this module.</summary>
        internal Gw2ApiManager Gw2ApiManager => ModuleParameters.Gw2ApiManager;
        /// <summary>Blish HUD's per-module folders; the save folder comes from here.</summary>
        internal DirectoriesManager DirectoriesManager => ModuleParameters.DirectoriesManager;

        private CornerIcon _cornerIcon;
        private Microsoft.Xna.Framework.Graphics.Texture2D _cornerTexture;
        private readonly EventNotifier _notifier = new EventNotifier();
        // Set in Unload: a refresh still running must not start another one or write files.
        private volatile bool _unloaded;

        /// <summary>Creates the module and its refresh loop; the loop reads the picked weight, the first piece and the omitted slots from the settings.</summary>
        [ImportingConstructor]
        public LLLAModule([Import("ModuleParameters")] ModuleParameters moduleParameters) : base(moduleParameters)
        {
            _loop = new RefreshLoop(_session, Gw2ApiManager, () => _model != null, () => _weight.Value, () => _firstPiece.Value, OmittedFor);
        }

        /// <summary>The API key or its permissions changed: starts a read, right after the running one if there is one.</summary>
        private void OnSubtokenUpdated(object sender, ValueEventArgs<IEnumerable<TokenPermission>> e) => _loop.Start(rerun: true);

        /// <summary>Two-letter code of a Blish HUD language, as the strings files are named.</summary>
        private static string LangCode(Gw2Sharp.WebApi.Locale l)
        {
            switch (l)
            {
                case Gw2Sharp.WebApi.Locale.French: return "fr";
                case Gw2Sharp.WebApi.Locale.German: return "de";
                case Gw2Sharp.WebApi.Locale.Spanish: return "es";
                case Gw2Sharp.WebApi.Locale.Korean: return "ko";
                case Gw2Sharp.WebApi.Locale.Chinese: return "zh";
                default: return "en";
            }
        }

        /// <summary>Opens the save folder, loads the tracked set and its progress, builds the window, corner icon and HUD strip, subscribes to settings and map changes, and starts the first read.</summary>
        protected override Task LoadAsync()
        {
            // UI strings in Blish HUD's language (English when the module has none for it); the window takes a change at the next load
            _session.Dir = DirectoriesManager.GetFullDirectoryPath(ModuleIds.SaveFolder);
            Loc.Use(LangCode(GameService.Overlay.UserLocale.Value));
#if DEBUG
            var forced = LayoutCheck.ForcedLanguage(_session.Dir);
            if (forced != null) Loc.Use(forced);
            LayoutCheck.On = forced != null;
#endif
            Names.Clear();
            _loop.CachePath = Path.Combine(_session.Dir, "cache.json");
            _session.Sets = SetData.AvailableSets();
            var imported = SetSession.ImportObsidian(_session.Dir);
            ApplyTracked();
            BuildUi();
            if (imported) Notice.Show(Loc.T("module.imported"));
            _weight.SettingChanged += OnWeightChanged;
            _set.SettingChanged += OnSetChanged;
            _multiSet.SettingChanged += OnMultiSetChanged;
            _unify.SettingChanged += OnUnifyChanged;
            _unifyPicked.SettingChanged += OnUnifyPickedChanged;
            _rowColors.SettingChanged += OnRowColorsChanged;
            _stripCfg.Hidden.SettingChanged += OnStripHiddenChanged;
            _suffused.SettingChanged += OnSuffusedChanged;
            _instantPrices.SettingChanged += OnInstantPricesChanged;
            _guideSize.SettingChanged += OnGuideSizeChanged;
            _singlePiece.SettingChanged += OnSinglePieceChanged;
            _colors.SettingChanged += OnColorsChanged;
            _shardSilver.SettingChanged += OnShardSilverChanged;
            _priceGreen.SettingChanged += OnPriceLimitChanged;
            _priceRed.SettingChanged += OnPriceLimitChanged;
            _priceFill.SettingChanged += OnPriceFillChanged;
            HookToggleKey(_toggleKey.Value, true);
            _toggleKey.SettingChanged += OnToggleKeyChanged;

            _cornerTexture = ContentsManager.GetTexture("icon.png");
            _cornerIcon = new CornerIcon
            {
                Icon = _cornerTexture,
                BasicTooltipText = "LLLA",
                Priority = 1938457021,
                Parent = GameService.Graphics.SpriteScreen
            };
            _cornerIcon.Click += OnCornerIconClick;

            _strip = new HudStrip(new Point(_stripCfg.X.Value, _stripCfg.Y.Value)) { Parent = GameService.Graphics.SpriteScreen, Visible = false };
            _strip.Clicked += OnStripClicked;
            _strip.Dropped += OnStripMoved;

            Gw2ApiManager.SubtokenUpdated += OnSubtokenUpdated;
            GameService.Gw2Mumble.CurrentMap.MapChanged += OnMapChanged;
            _today.SetMap(GameService.Gw2Mumble.CurrentMap.Id);
            // The last saved read fills the tabs at once; the subtoken may already exist before the subscription above, so one
            // refresh starts now too (not awaited: load stays fast).
            _startedUtc = DateTime.UtcNow;
            _loop.ShowSaved();
            _loop.Start();
            return Task.CompletedTask;
        }

        /// <summary>Every frame: hands refresh results (models, messages, API health) to the views; once a second ticks the Today tab, notices and strip, and starts a read when the data is stale.</summary>
        protected override void Update(GameTime gameTime)
        {
            Notice.Update();
            _guides?.Update();
            _today?.Update();
            _options?.Update();
            UI.ScrollHold.UpdateAll();
            var msg = _loop.PendingMessage;
            // Messages only replace the tabs while there is no model; with one, its numbers stay (refresh failed, ...).
            // With a saved model the Today tab, which waits for live data, shows them.
            if (msg != null) { _loop.PendingMessage = null; if (_model == null) ShowMessage(msg); else if (_model.Saved) ShowTodayNote(msg == ApiHealth.ReadingText ? TodayWaitText : msg); }
            if (_loop.PendingFailNotice)
            {
                _loop.PendingFailNotice = false;
                // Only with the window open: a background read that fails during an API outage stays quiet instead of
                // a notice every 5 minutes; the footer's update time and the API warnings show it once the window opens.
                if (_window.Visible) Notice.Show(Loc.T("module.updateFailed"));
            }

            var gen = _loop.ApiGen;
            if (gen != _apiShown && _options != null && _today != null && !ApiHealth.KeyMayCome(_loop.ApiFacts, _startedUtc, DateTime.UtcNow))
            {
                _apiShown = gen;
                var warnings = ApiHealth.Warnings(_loop.ApiFacts);
                _options.SetWarnings(warnings);
                // on Today when a tracked set reads its Today rows from the API (before the first model: the first set)
                var defs = _model != null ? _model.All.Select(m => m.Req.Set) : _session.Sets.Where(d => d.Id == _session.Id);
                var onToday = defs.Any(d => d.Has("api_today")) ? warnings : new List<string>();
                _today.SetWarnings(onToday);
                // the same under the note that stands in for the Today rows (no model, or a saved one)
                SetTodayNoteWarnings(onToday);
            }

            var model = _loop.PendingModel;
            if (model != null)
            {
                _loop.PendingModel = null;
                // A model of another weight or set can only come from a refresh that raced a weight or set change: drop it.
                if (model.Req.Row != (_session.Req?.Row ?? _weight.Value.ToString()) || model.Req.Set.Id != _session.Id) return;
                _model = model;
                var times = _loop.PendingTimes;
                if (times != null) { _dataUtc = times.DataUtc; _renewals = times.Renewals; }
                ShowModel(model);
            }

            if (_strip != null)
            {
                // The world map hides it on the frame it opens; TickStrip brings it back once the map closes.
                if (_strip.Visible && GameService.Gw2Mumble.UI.IsMapOpen) _strip.Visible = false;
                _strip.Follow();
                // The saved X/Y (hidden settings, written by a drag) place it; a drag in progress wins.
                if (!_strip.Held) _strip.Location = new Point(_stripCfg.X.Value, _stripCfg.Y.Value);
            }
            var now = DateTime.UtcNow;
            if ((now - _lastSecond).TotalSeconds < 1) return;
            _lastSecond = now;
            _today.Tick(now);
            // the reminders of tasks no tracked piece needs stay quiet, as Today does not list them
            TickReminders(_model, _session.Req, _session.State, now);
            // an event several sets have shows once: the notifier knows it by its task id
            foreach (var r in _session.More)
                TickReminders(_model?.More.FirstOrDefault(m => m.Req.Set.Id == r.Set.Id && m.Req.Row == r.Row), r, _session.StateOf(r.Set.Id), now);
            TickWeekly(now);
            TickNav(now);
            TickStrip(now);
            TickTips(now);
            TickConv(now);

            // After the daily reset the model's day is stale until a refresh succeeds; retry once a minute, not every second.
            var newDay = _model != null && Time.UtcDay(now) != _model.Day && now - _loop.LastRefreshUtc > RefreshLoop.DayRetry;
            // The 5-minute pace runs with the window closed too, so the strip and notices stay current; opening the window
            // starts a read of its own (ToggleMain), and the pace counts from that one.
            if (newDay || now - _loop.LastRefreshUtc > RefreshLoop.AutoRefresh) _loop.Start();
        }

        /// <summary>The event reminders of one tracked set: of its tasks still open (<see cref="Today.Reminders"/>).</summary>
        private void TickReminders(TrackerModel model, Req req, TrackerState state, DateTime now) =>
            _notifier.Tick(Today.Reminders(model, req, now), id => _reminders.Value && NotifyOn(state, id), now);

        /// <summary>Stops the refresh loop and the price history download, unsubscribes every handler and disposes the window, views, strip and corner icon.</summary>
        protected override void Unload()
        {
            _unloaded = true;
            _loop.Stop();
            Api.DataWars2.Stop();
            Notice.Clear();
            if (_set != null) _set.SettingChanged -= OnSetChanged;
            if (_multiSet != null) _multiSet.SettingChanged -= OnMultiSetChanged;
            if (_unify != null) _unify.SettingChanged -= OnUnifyChanged;
            if (_unifyPicked != null) _unifyPicked.SettingChanged -= OnUnifyPickedChanged;
            if (_rowColors != null) _rowColors.SettingChanged -= OnRowColorsChanged;
            if (_stripCfg.Hidden != null) _stripCfg.Hidden.SettingChanged -= OnStripHiddenChanged;
            Gw2ApiManager.SubtokenUpdated -= OnSubtokenUpdated;
            GameService.Gw2Mumble.CurrentMap.MapChanged -= OnMapChanged;
            if (_cornerIcon != null) _cornerIcon.Click -= OnCornerIconClick;
            UI.ColorPopup.Release();
            UI.SortButton.Release();
            UI.ScrollHold.Release();
            if (_refresh != null) _refresh.Click -= OnRefreshClick;
            if (_weight != null) _weight.SettingChanged -= OnWeightChanged;
            if (_suffused != null) _suffused.SettingChanged -= OnSuffusedChanged;
            if (_instantPrices != null) _instantPrices.SettingChanged -= OnInstantPricesChanged;
            Prices.Toggle = null;
            if (_guideSize != null) _guideSize.SettingChanged -= OnGuideSizeChanged;
            if (_singlePiece != null) _singlePiece.SettingChanged -= OnSinglePieceChanged;
            if (_colors != null) _colors.SettingChanged -= OnColorsChanged;
            if (_shardSilver != null) _shardSilver.SettingChanged -= OnShardSilverChanged;
            if (_priceGreen != null) _priceGreen.SettingChanged -= OnPriceLimitChanged;
            if (_priceRed != null) _priceRed.SettingChanged -= OnPriceLimitChanged;
            if (_priceFill != null) _priceFill.SettingChanged -= OnPriceFillChanged;
            if (_toggleKey != null) { _toggleKey.SettingChanged -= OnToggleKeyChanged; HookToggleKey(_toggleKey.Value, false); }
            DisposeViews();
            ClearSetStatics();
            if (_strip != null) { _strip.Clicked -= OnStripClicked; _strip.Dropped -= OnStripMoved; }
            _strip?.Dispose();
            _cornerIcon?.Dispose();
            _cornerTexture?.Dispose();
            _window?.Dispose();
        }
    }
}
