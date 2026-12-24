// Settings: the setting entries, their definitions and the handlers that react to a change.
// Part of the module class.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Blish_HUD;
using Blish_HUD.Controls;
using Blish_HUD.Input;
using Blish_HUD.Modules;
using Blish_HUD.Modules.Managers;
using Blish_HUD.Settings;
using Microsoft.Xna.Framework;
using Newtonsoft.Json;
using LLLA.Api;
using LLLA.Core;
using LLLA.Sets;
using LLLA.UI;
using Rectangle = Microsoft.Xna.Framework.Rectangle;

namespace LLLA
{
    public partial class LLLAModule
    {
        private SettingEntry<ArmorWeight> _weight;
        /// <summary>Id of the tracked armor set (a folder under Data/); picked at the top of the Settings tab.</summary>
        private SettingEntry<string> _set;
        /// <summary>"Farm more than one legendary armor at the same time" (Settings tab), the second armor's set id and weight (not shown in Blish's list).</summary>
        private SettingEntry<bool> _multiSet;
        private SettingEntry<string> _secondSet;
        private SettingEntry<ArmorWeight> _secondWeight;
        private SettingEntry<bool> _suffused;
        private SettingEntry<bool> _showBanner, _reminders;
        /// <summary>"Weekly notices" (Settings tab): from Friday until the weekly reset, the open weekly tasks on Today, on screen once a day and on the HUD strip.</summary>
        private SettingEntry<bool> _weeklyNotices;
        /// <summary>UTC day ("yyyy-MM-dd") of the last on-screen weekly notice, so it shows once a day (not shown in settings).</summary>
        private SettingEntry<string> _weeklyShown;
        /// <summary>"Ready to craft notices" (Settings tab): an on-screen notice when a piece gets every part.</summary>
        private SettingEntry<bool> _readyNotices;
        /// <summary>"Announce cheap materials" (Settings tab): percent under the usual buy-order price that announces a needed material; 0 = off.</summary>
        private SettingEntry<int> _priceDip;
        /// <summary>"Cheap materials rate" (Settings tab): slider position in <see cref="Announce.Rates"/>, from once per day to every update.</summary>
        private SettingEntry<int> _priceDipRate;
        /// <summary>When each cheap material was last announced, "key=yyyyMMddHHmm,..." (UTC), for the rate (not shown in settings).</summary>
        private SettingEntry<string> _priceDipShown;
        private SettingEntry<int> _bannerSeconds;
        /// <summary>Slot of the Pieces tab's "Farm first" piece ("" = craft order); set from its checkbox, not shown in settings.</summary>
        private SettingEntry<string> _firstPiece;
        /// <summary>"Farm a single piece" (Settings) and the slot of the Pieces tab's "Farm only this piece" tick ("" = none, not shown in settings).</summary>
        private SettingEntry<bool> _singlePiece;
        private SettingEntry<string> _onlyPiece;
        /// <summary>Pieces tab "Omit this piece" ticks, per armor and weight: "set/Weight:Slot,Slot;..." (not shown in settings).</summary>
        private SettingEntry<string> _omitPieces;
        /// <summary>"Customize colors" (Settings tab): the user's colours per armor set, "set:key=RRGGBB,...;..." (see <see cref="Palette"/>).</summary>
        private SettingEntry<string> _colors;
        private SettingEntry<bool> _showTips;
        /// <summary>Guides body text size in points (Settings slider, one of <see cref="Theme.TextSizes"/>).</summary>
        private SettingEntry<int> _guideSize;
        /// <summary>Craft &amp; Forge tab and "Step by step" switch: prices count the player's own materials first (not shown in settings).</summary>
        private SettingEntry<bool> _useOwn;
        /// <summary>Same place, "Allow promotion": off prices every material bought outright, no Mystic Forge promotions (not shown in settings).</summary>
        private SettingEntry<bool> _allowPromote;
        /// <summary>"Price: order / instant" switch next to the Buy buttons: instant uses sell listings (not shown in settings).</summary>
        private SettingEntry<bool> _instantPrices;
        /// <summary>Settings tab "Spirit Shard value", in silver: prices the Philosopher's Stones of promotions (<see cref="Prices.Shard"/>).</summary>
        private SettingEntry<int> _shardSilver;
        // Percent under / over the usual price at which the "$" mark turns green / red.
        private SettingEntry<int> _priceGreen, _priceRed;
        /// <summary>Settings tab "Open/close key": a key or combination that toggles the window, like the corner icon; unbound by default.</summary>
        private SettingEntry<KeyBinding> _toggleKey;

        /// <summary>Defines the module's settings; entries marked hidden are shown by the Settings tab, not by Blish HUD's list.</summary>
        protected override void DefineSettings(SettingCollection settings)
        {
            // Hidden from Blish's settings list: the Settings tab shows it as a dropdown of set names.
            var setCol = settings.AddSubCollection("Set", false);
            _set = setCol.DefineSetting("TrackedSet", SetData.SetOrder[0]);
            _multiSet = setCol.DefineSetting("MultiSet", false);
            _secondSet = setCol.DefineSetting("SecondSet", SetData.SetOrder.Length > 1 ? SetData.SetOrder[1] : SetData.SetOrder[0]);
            _secondWeight = setCol.DefineSetting("SecondWeight", ArmorWeight.Light);
            _weight = settings.DefineSetting("ArmorWeight", ArmorWeight.Light, () => Loc.T("settings.weight.name"),
                () => Loc.T("settings.weight.desc"));
            _suffused = settings.DefineSetting("TrackSuffused", true, () => Loc.T("settings.suffused.name"),
                () => Loc.T("settings.suffused.desc"));
            _stripCfg.Define(settings);
            _showTips = settings.DefineSetting("ShowTips", true, () => Loc.T("settings.showTips.name"),
                () => Loc.T("settings.showTips.desc"));
            _singlePiece = settings.DefineSetting("FarmSinglePiece", false, () => Loc.T("settings.singlePiece.name"),
                () => Loc.T("settings.singlePiece.desc"));
            var pieces = settings.AddSubCollection("Pieces", false);
            _firstPiece = pieces.DefineSetting("FarmFirst", "");
            _onlyPiece = pieces.DefineSetting("FarmOnly", "");
            _omitPieces = pieces.DefineSetting("Omit", "");
            _colors = settings.AddSubCollection("Colors", false).DefineSetting("Custom", "");
            var crafting = settings.AddSubCollection("Crafting", false);
            _useOwn = crafting.DefineSetting("UseOwnMaterials", true);
            _allowPromote = crafting.DefineSetting("AllowPromotion", true);
            _instantPrices = crafting.DefineSetting("InstantPrices", false);
            Prices.Instant = _instantPrices.Value;
            Prices.Toggle = () => _instantPrices.Value = !_instantPrices.Value;
            _shardSilver = crafting.DefineSetting("SpiritShardSilver", 0);
            _shardSilver.SetRange(0, 100);
            Prices.SetShard(100.0 * _shardSilver.Value);
            _priceGreen = crafting.DefineSetting("PriceGreenPercent", PriceHistory.DefaultPercent);
            _priceGreen.SetRange(1, PriceHistory.MaxPercent);
            _priceRed = crafting.DefineSetting("PriceRedPercent", PriceHistory.DefaultPercent);
            _priceRed.SetRange(1, PriceHistory.MaxPercent);
            PriceHistory.SetLimits(_priceGreen.Value, _priceRed.Value);
            _showBanner = settings.DefineSetting("ShowMapBanner", true, () => Loc.T("settings.mapBanner.name"),
                () => Loc.T("settings.mapBanner.desc"));
            _bannerSeconds = settings.DefineSetting("MapBannerSeconds", 5, () => Loc.T("settings.bannerSeconds.name"),
                () => Loc.T("settings.bannerSeconds.desc"));
            _bannerSeconds.SetRange(BannerMinSeconds, BannerMaxSeconds);
            _reminders = settings.DefineSetting("EventReminders", true, () => Loc.T("settings.reminders.name"),
                () => Loc.T("settings.reminders.desc"));
            _weeklyNotices = settings.DefineSetting("WeeklyNotices", true, () => Loc.T("settings.weeklyNotices.name"),
                () => Loc.T("settings.weeklyNotices.desc"));
            var notices = settings.AddSubCollection("Notices", false);
            _weeklyShown = notices.DefineSetting("WeeklyShownDay", "");
            _priceDipShown = notices.DefineSetting("PriceDipShown", "");
            _readyNotices = settings.DefineSetting("ReadyNotices", true, () => Loc.T("options.ready"), () => Loc.T("options.ready.tip"));
            _priceDip = settings.DefineSetting("PriceDipPercent", 0, () => Loc.T("options.priceDip"), () => Loc.T("options.priceDip.tip"));
            _priceDip.SetRange(0, Announce.MaxPercent);
            _priceDipRate = settings.DefineSetting("PriceDipRate", 0, () => Loc.T("options.priceRate"), () => Loc.T("options.priceRate.tip"));
            _priceDipRate.SetRange(0, Announce.Rates.Length - 1);
            // The old Small/Medium/Large/Huge pick stays defined only to carry its choice into the point size on first start.
            var oldGuide = settings.DefineSetting("GuideTextSize", GuideTextSize.Medium);
            _guideSize = settings.DefineSetting("GuideTextPt", 14 + 2 * (int)oldGuide.Value, () => Loc.T("settings.guideSize.name"),
                () => Loc.T("settings.guideSize.desc"));
            // No key by default, so it never clashes with a game key until the player picks one.
            _toggleKey = settings.DefineSetting("ToggleWindowKey", new KeyBinding(), () => Loc.T("settings.toggleKey.name"),
                () => Loc.T("settings.toggleKey.desc"));
        }

        /// <summary>
        /// Arms the open/close key on the current binding: it fires outside text fields only, and the game still gets the key
        /// (nothing is blocked or sent). A new binding object (a settings reset) moves the handler over.
        /// </summary>
        private void HookToggleKey(KeyBinding key, bool on)
        {
            if (key == null) return;
            key.Activated -= OnToggleKey;
            key.Enabled = on;
            if (!on) return;
            key.IgnoreWhenInTextField = true;
            key.BlockSequenceFromGw2 = false;
            key.Activated += OnToggleKey;
        }

        private void OnToggleKeyChanged(object sender, ValueChangedEventArgs<KeyBinding> e)
        {
            HookToggleKey(e.PreviousValue, false);
            HookToggleKey(e.NewValue, true);
        }

        /// <summary>Open/close key pressed: the same as a corner icon click.</summary>
        private void OnToggleKey(object sender, EventArgs e) => ToggleMain();

        /// <summary>
        /// Blish HUD's module page shows no settings (only its own API permission boxes): every setting lives in the module
        /// window's Settings tab. The entries keep their keys, so saved values stay.
        /// </summary>
        public override Blish_HUD.Graphics.UI.IView GetSettingsView() => new SettingsPointerView();

        /// <summary>One line pointing to the module window's Settings tab.</summary>
        private sealed class SettingsPointerView : Blish_HUD.Graphics.UI.View
        {
            protected override void Build(Container buildPanel) =>
                new Label
                {
                    Parent = buildPanel, Location = new Point(10, 10), AutoSizeWidth = true, AutoSizeHeight = true, Font = GameService.Content.DefaultFont16,
                    Text = Loc.T("settings.note"),
                };
        }

        /// <summary>
        /// Weight picked in the settings: drops the shown model at once, so no tab keeps numbers from the other weight,
        /// shows "Loading" (or "missing") on every account tab, and reads the account again for the picked weight.
        /// </summary>
        private void OnWeightChanged(object sender, ValueChangedEventArgs<ArmorWeight> e)
        {
            Interlocked.Increment(ref _session.WeightGen);
            _session.Req = SetData.LoadReq(_session.Id, e.NewValue);
            ApplySecond();
            Rebuild(_multiSet.Value, Loc.F("settings.loadingWeight", Words.WeightIn(e.NewValue.ToString())));
        }

        /// <summary>
        /// Gives the session the second armor of "Farm more than one legendary armor": null when the tick is off, when the second pick is
        /// the first armor in the same weight, or when that weight has no data.
        /// </summary>
        private void ApplySecond() => _session.SetSecond(SecondPick());

        private Req SecondPick()
        {
            if (!_multiSet.Value) return null;
            var id = _session.Sets.Any(d => d.Id == _secondSet.Value) ? _secondSet.Value : null;
            if (id == null || (id == _session.Id && _secondWeight.Value == _weight.Value)) return null;
            return SetData.LoadReq(id, _secondWeight.Value);
        }

        /// <summary>The tick, the second armor or its weight changed: reads both armors again and rebuilds the window (the swap buttons follow the tick).</summary>
        private void OnSecondChanged<T>(object sender, ValueChangedEventArgs<T> e)
        {
            ApplySecond();
            Rebuild(true, Loc.F("settings.loading", _session.Req?.Set.Label));
        }

        /// <summary>Guides text size picked: applies it to the Guides tab.</summary>
        private void OnGuideSizeChanged(object sender, ValueChangedEventArgs<int> e) => _guides?.SetTextSize(e.NewValue);

        /// <summary>Price mode switched between buy orders and instant: reprices the materials and redraws the shown model.</summary>
        private void OnInstantPricesChanged(object sender, ValueChangedEventArgs<bool> e)
        {
            Prices.Set(e.NewValue);
            if (_model == null) return;
            Prices.Apply(_model.Mats);
            ShowModel(_model);
        }

        /// <summary>Spirit Shard value changed: promotion costs change, so the shown model is drawn again.</summary>
        private void OnShardSilverChanged(object sender, ValueChangedEventArgs<int> e)
        {
            Prices.SetShard(100.0 * e.NewValue);
            if (_model != null) ShowModel(_model);
        }

        /// <summary>Green or red "$" limit changed: the marks and price lines are drawn again.</summary>
        private void OnPriceLimitChanged(object sender, ValueChangedEventArgs<int> e)
        {
            PriceHistory.SetLimits(_priceGreen.Value, _priceRed.Value);
            if (_model != null) ShowModel(_model);
        }

        /// <summary>Suffused (tier 2) ticked or unticked: show the same model again with or without the tier 2 rows.</summary>
        private void OnSuffusedChanged(object sender, ValueChangedEventArgs<bool> e)
        {
            if (_model != null) ShowModel(_model);
        }

        /// <summary>Pieces tab "Farm first" tick (slot, or "" when unticked): every tab shares the new material split.</summary>
        private void OnFirstPiece(string slot)
        {
            _firstPiece.Value = slot ?? "";
            if (_model != null) ShowModel(_model);
        }

        /// <summary>
        /// Pieces tab "Farm only this piece" tick (slot, or "" when unticked): the model's needs are redone for that piece alone.
        /// Ticked on an omitted piece, the piece comes back in first.
        /// </summary>
        private void OnOnlyPiece(string slot)
        {
            _omitPieces.Value = OmitList.OnOnlyTick(_omitPieces.Value, OmitList.Key(_session.Id, _weight.Value.ToString()), slot);
            _onlyPiece.Value = slot ?? "";
            if (_model != null) ShowModel(_model);
        }

        /// <summary>Pieces tab "Omit this piece" tick: the slot joins or leaves this armor and weight's omitted list, and every tab follows.</summary>
        private void OnOmitPiece(string slot, bool on)
        {
            _omitPieces.Value = OmitList.Set(_omitPieces.Value, OmitList.Key(_session.Id, _weight.Value.ToString()), slot, on);
            if (_model != null) ShowModel(_model);
        }

        /// <summary>Omitted slots of one armor and weight.</summary>
        private HashSet<string> OmittedFor(string setId, string weight) => OmitList.For(_omitPieces.Value, OmitList.Key(setId, weight));

        /// <summary>"Farm a single piece" ticked or unticked: the Pieces tab gets or loses its tick, and the numbers follow.</summary>
        private void OnSinglePieceChanged(object sender, ValueChangedEventArgs<bool> e)
        {
            if (_model != null) ShowModel(_model);
        }

        /// <summary>
        /// "Customize colors" changed: when the shown set's colours changed, the window is rebuilt in them (controls read the colours
        /// when they are made) and the shown model is put back; the Settings tab stays open.
        /// </summary>
        private void OnColorsChanged(object sender, ValueChangedEventArgs<string> e)
        {
            var set = _session.Req?.Set ?? SetData.LoadSet(_session.Id);
            if (_window == null || Palette.Editable.All(c => Palette.Current(set, e.PreviousValue, c.Key) == Palette.Current(set, e.NewValue, c.Key))) return;
            Rebuild(true, null);
        }

        /// <summary>
        /// Set picked in the Settings tab: saves the current set's progress, loads the picked set's state and data, rebuilds the window
        /// in the picked set's colours, and reads the account again. A refresh still running for the other set drops its result.
        /// </summary>
        private void OnSetChanged(object sender, ValueChangedEventArgs<string> e)
        {
            var id = _session.Sets.Any(d => d.Id == e.NewValue) ? e.NewValue : SetData.SetOrder[0];
            if (id == _session.Id && _session.Req != null) return;
            // "Farm first" / "Farm only this piece" picked a piece of the old set: start the new set in craft order.
            if (_session.Req != null && id != _session.Id) { _firstPiece.Value = ""; _onlyPiece.Value = ""; }
            _session.Switch(id);
            _session.Req = SetData.LoadReq(_session.Id, _weight.Value);
            ApplySecond();
            Rebuild(true, Loc.F("settings.loading", _session.Req?.Set.Label));
        }

        /// <summary>
        /// The one follow-up of a set, weight or colour switch. With <paramref name="window"/> the window is rebuilt (controls read the
        /// colours when they are made) in the same place, with the Settings tab open if it was showing. With <paramref name="loading"/>
        /// the old model is dropped, every account tab shows that text (or the "not in the module" one when the weight has no data)
        /// and the account is read again; without it the shown model is put back.
        /// </summary>
        private void Rebuild(bool window, string loading)
        {
            var model = _model;
            var reload = loading != null;
            if (reload) { _loop.PendingModel = null; _loop.PendingMessage = null; _model = null; }
            if (window)
            {
                var open = _window?.Visible == true;
                var location = _window?.Location;
                DisposeUi();
                BuildUi();
                if (location.HasValue) _window.Location = location.Value;
                if (open) { _window.Show(); SelectTab(SettingsTab); _menuItems[SettingsTab].Select(); }
            }
            if (!reload) { if (model != null) ShowModel(model); return; }
            ShowMessage(_session.Req == null ? _session.MissingText(_weight.Value) : loading);
            _loop.ShowSaved();
            if (_session.Req != null) _loop.Start(true);
        }
    }
}
