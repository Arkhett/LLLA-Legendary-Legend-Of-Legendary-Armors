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

        /// <summary>Defines the module's settings; entries marked hidden are shown by the Settings tab, not by Blish HUD's list.</summary>
        protected override void DefineSettings(SettingCollection settings)
        {
            // Hidden from Blish's settings list: the Settings tab shows it as a dropdown of set names.
            var setCol = settings.AddSubCollection("Set", false);
            _set = setCol.DefineSetting("TrackedSet", SetData.SetOrder[0]);
            _multiSet = setCol.DefineSetting("MultiSet", false);
            _secondSet = setCol.DefineSetting("SecondSet", SetData.SetOrder.Length > 1 ? SetData.SetOrder[1] : SetData.SetOrder[0]);
            _secondWeight = setCol.DefineSetting("SecondWeight", ArmorWeight.Light);
            _weight = settings.DefineSetting("ArmorWeight", ArmorWeight.Light, () => "Armor weight",
                () => "Which weight of the selected armor set to track: light, medium or heavy.");
            _suffused = settings.DefineSetting("TrackSuffused", true, () => "Tier 2 / variant skins",
                () => "Also follow the extra skins of the set: Suffused and Slumbering (Obsidian), Glorious Hero's and Mistforged (PvP and WvW sets).");
            _stripCfg.Define(settings);
            _showTips = settings.DefineSetting("ShowTips", true, () => "Today notices",
                () => "Warnings and tips at the bottom of the Today tab. Off hides them all.");
            _singlePiece = settings.DefineSetting("FarmSinglePiece", false, () => "Farm a single piece",
                () => "Replaces the Pieces tab's \"Farm first\" tick with \"Farm only this piece\": with a piece ticked, every tab and the HUD strip count that piece alone instead of the whole set.");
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
            _showBanner = settings.DefineSetting("ShowMapBanner", true, () => "Map arrival banner",
                () => "When you enter a map with Today tasks still to do, names them on screen.");
            _bannerSeconds = settings.DefineSetting("MapBannerSeconds", 5, () => "Map banner seconds",
                () => "How long the map arrival banner stays on screen (1 to 10 seconds).");
            _bannerSeconds.SetRange(BannerMinSeconds, BannerMaxSeconds);
            _reminders = settings.DefineSetting("EventReminders", true, () => "Event reminders",
                () => "Master switch for the reminders you turn on per task with Notification ON in the Today tab.");
            _weeklyNotices = settings.DefineSetting("WeeklyNotices", true, () => "Weekly notices",
                () => "From Friday until the weekly reset (Monday 07:30 UTC), reminds me of weekly tasks still open: on the Today tab, on screen once a day and on the HUD strip.");
            _weeklyShown = settings.AddSubCollection("Notices", false).DefineSetting("WeeklyShownDay", "");
            // The old Small/Medium/Large/Huge pick stays defined only to carry its choice into the point size on first start.
            var oldGuide = settings.DefineSetting("GuideTextSize", GuideTextSize.Medium);
            _guideSize = settings.DefineSetting("GuideTextPt", 14 + 2 * (int)oldGuide.Value, () => "Guides text size",
                () => "Size of all text in the Guides tab except the titles.");
        }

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
                    Text = "All settings are in the module window, Settings tab.",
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
            Rebuild(_multiSet.Value, "Loading " + e.NewValue.ToString().ToLowerInvariant() + " armor...");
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
            Rebuild(true, "Loading " + _session.Req?.Set.Name + "...");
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

        /// <summary>Pieces tab "Farm only this piece" tick (slot, or "" when unticked): the model's needs are redone for that piece alone.</summary>
        private void OnOnlyPiece(string slot)
        {
            _onlyPiece.Value = slot ?? "";
            if (_model != null) ShowModel(_model);
        }

        /// <summary>Pieces tab "Omit this piece" tick: the slot joins or leaves this armor and weight's omitted list, and every tab follows.</summary>
        private void OnOmitPiece(string slot, bool on)
        {
            var key = _session.Id + "/" + _weight.Value;
            var all = ParseOmitted(_omitPieces.Value);
            var mine = all.TryGetValue(key, out var x) ? x : new HashSet<string>();
            if (on) mine.Add(slot); else mine.Remove(slot);
            all[key] = mine;
            _omitPieces.Value = string.Join(";", all.Where(kv => kv.Value.Count > 0).Select(kv => kv.Key + ":" + string.Join(",", kv.Value.OrderBy(s => s))));
            if (_model != null) ShowModel(_model);
        }

        /// <summary>Omitted slots of one armor and weight.</summary>
        private HashSet<string> OmittedFor(string setId, string weight) =>
            ParseOmitted(_omitPieces.Value).TryGetValue(setId + "/" + weight, out var x) ? x : new HashSet<string>();

        /// <summary>Reads the omitted-pieces setting ("set/Weight:Slot,Slot;...") into slots per "set/Weight" key.</summary>
        private static Dictionary<string, HashSet<string>> ParseOmitted(string value)
        {
            var all = new Dictionary<string, HashSet<string>>();
            foreach (var entry in (value ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var i = entry.IndexOf(':');
                if (i <= 0) continue;
                all[entry.Substring(0, i)] = new HashSet<string>(entry.Substring(i + 1).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
            }
            return all;
        }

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
            Rebuild(true, "Loading " + _session.Req?.Set.Name + "...");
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
