// What the module does when a setting changes: redraws, rebuilds the window or switches the set.
using System;
using System.Collections.Generic;
using System.Linq;
using Blish_HUD;
using Blish_HUD.Input;
using LLLA.Core;
using LLLA.Sets;
using LLLA.UI;

namespace LLLA
{
    public partial class LLLAModule
    {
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
        /// Weight picked in the settings: drops the shown model at once, so no tab keeps numbers from the other weight,
        /// shows "Reading API" (or "missing") on every account tab, and reads the account again for the picked weight.
        /// </summary>
        private void OnWeightChanged(object sender, ValueChangedEventArgs<ArmorWeight> e)
        {
            if (_listing) return;
            ApplyTracked();
            Rebuild(_multiSet.Value, true);
        }

        // True while a list is stored: its set, weight and colour settings change together, for one rebuild.
        private bool _listing;

        /// <summary>
        /// The tracked sets: the first one, then those of "Farm more than one legendary set" while it is ticked. That list has one row per item
        /// of a gear set; without it a gear set is tracked whole, with the items ticked in the Settings tab, or one row per ticked item while
        /// "Unify all tracked legendary tabs" is unticked (<see cref="TrackedList.Rows"/>).
        /// </summary>
        private List<TrackedSet> Tracked()
        {
            var first = new TrackedSet(_session.Sets.Any(d => d.Id == _set.Value) ? _set.Value : SetData.SetOrder[0], _weight.Value.ToString(),
                _multiSet.Value && _firstItem.Value != "" ? _firstItem.Value : null);
            var list = TrackedList.Clean(new[] { first }.Concat(_multiSet.Value ? TrackedList.Parse(_moreSets.Value) : new List<TrackedSet>()), _session.Sets);
            return TrackedList.Rows(list, _multiSet.Value, _unifyPicked.Value, _session.Sets, Ticked);
        }

        /// <summary>The items of a gear set ticked in the Settings tab.</summary>
        private List<string> Ticked(string set)
        {
            var req = SetData.LoadReq(set, _weight.Value);
            return req == null ? new List<string>() : OmitList.Ticked(_omitPieces.Value, req);
        }

        /// <summary>Gives the session the tracked sets. "Farm first" and "Farm only this piece" picked a piece of the first set: another first set or item starts in craft order.</summary>
        private void ApplyTracked()
        {
            var list = Tracked();
            if (_multiSet.Value || list.Count > 1) FillColors(list);
            if (_session.Req != null && (list[0].Set != _session.Id || list[0].Piece != _session.Req.Only)) { _firstPiece.Value = ""; _onlyPiece.Value = ""; }
            // the rows of one gear set share its data
            var loaded = new Dictionary<string, Req>();
            Req Load(TrackedSet t)
            {
                var key = OmitList.Key(t.Set, t.Weight);
                if (!loaded.TryGetValue(key, out var req))
                    loaded[key] = req = SetData.LoadReq(t.Set, Enum.TryParse<ArmorWeight>(t.Weight, out var w) ? w : _weight.Value);
                return t.Piece == null ? req : req?.For(t.Piece);
            }
            _session.Track(list[0].Set, Load(list[0]), list.Skip(1).Select(Load).Where(r => r != null).ToList());
        }

        /// <summary>Gives every row of the list a colour; no redraw, as the caller does one.</summary>
        private void FillColors(List<TrackedSet> list)
        {
            var before = _listing;
            _listing = true;
            try { _rowColors.Value = RowColors.Fill(_rowColors.Value, list.Select(t => t.Key)); }
            finally { _listing = before; }
        }

        /// <summary>Settings tab, a set added, removed, moved or changed: stores the list and ticks its gear items, then reads the account again and rebuilds the window once.</summary>
        private void OnTracked(List<TrackedSet> list)
        {
            var gear = Tracked().Concat(list).Where(t => t.Piece != null).Select(t => t.Set).Distinct().ToList();
            _listing = true;
            try
            {
                foreach (var set in gear)
                {
                    var req = SetData.LoadReq(set, _weight.Value);
                    if (req != null)
                        _omitPieces.Value = OmitList.InStep(_omitPieces.Value, req, list.Where(t => t.Set == set).Select(t => t.Piece).ToList(), p => _model?.Acc?.ArmoryCount(p.ItemId) ?? 0);
                }
                _firstItem.Value = list[0].Piece ?? "";
                _moreSets.Value = TrackedList.Write(list.Skip(1));
                _set.Value = list[0].Set;
                if (Enum.TryParse<ArmorWeight>(list[0].Weight, out var w)) _weight.Value = w;
            }
            finally { _listing = false; }
            ApplyTracked();
            Rebuild(true, true);
        }

        /// <summary>"Farm more than one legendary set" ticked or unticked: reads the account again and rebuilds the window (the list and the swap buttons follow the tick).
        /// Ticked again, the rows of a first gear set follow the items ticked meanwhile.</summary>
        private void OnMultiSetChanged(object sender, ValueChangedEventArgs<bool> e)
        {
            if (_listing) return;
            if (e.NewValue)
            {
                var list = Tracked();
                if (list[0].Piece != null) { OnTracked(TrackedList.Rejoin(list, Ticked(list[0].Set))); return; }
            }
            ApplyTracked();
            Rebuild(true, true);
        }

        /// <summary>"Unify all tracked legendary tabs" ticked or unticked: the window is rebuilt around the same model, as nothing new is read.</summary>
        private void OnUnifyChanged(object sender, ValueChangedEventArgs<bool> e)
        {
            if (!_listing) Rebuild(true, false);
        }

        /// <summary>"Reset all settings": every setting back to its default, then one rebuild and read. Progress and backups stay.</summary>
        private void ResetSettings()
        {
            ColorPopup.Close();
            _model = null;   // nothing is drawn while the settings are between two states
            _listing = true;
            try { _defaults.Reset(); }
            finally { _listing = false; }
            ApplyTracked();
            Rebuild(true, true);
        }

        /// <summary>"Unify all tracked legendary tabs" ticked or unticked with one set tracked: its picked pieces become one row or a row each.</summary>
        private void OnUnifyPickedChanged(object sender, ValueChangedEventArgs<bool> e)
        {
            if (_listing) return;
            ApplyTracked();
            Rebuild(true, true);
        }

        /// <summary>What the window is built around that the picks change: the tracked rows, and the item whose colours it has.</summary>
        private (string Rows, string Look) PickShape() => (TrackedList.Write(Tracked()), LookItem(_session.Req));

        /// <summary>
        /// The picks changed from <paramref name="before"/> with one set tracked: rebuilds the window when its rows or colours follow
        /// (reading the account again for new rows). False when neither did.
        /// </summary>
        private bool FollowPicks((string Rows, string Look) before)
        {
            if (_multiSet.Value) return false;
            var now = PickShape();
            if (now == before) return false;
            var rows = now.Rows != before.Rows;
            if (rows) ApplyTracked();
            Rebuild(true, rows);
            return true;
        }

        /// <summary>Colour of a tracked row picked: every tab is drawn again with it.</summary>
        private void OnRowColorsChanged(object sender, ValueChangedEventArgs<string> e)
        {
            if (_listing) return;
            if (_model != null) ShowModel(_model);
            ShowGuides(true);
        }

        /// <summary>Guides text size picked: applies it to the Guides tab.</summary>
        private void OnGuideSizeChanged(object sender, ValueChangedEventArgs<int> e) => _guides?.SetTextSize(e.NewValue);

        /// <summary>Price mode switched between buy orders and instant: reprices the materials and redraws the shown model.</summary>
        private void OnInstantPricesChanged(object sender, ValueChangedEventArgs<bool> e)
        {
            Prices.Set(e.NewValue);
            if (_model == null) return;
            foreach (var m in _model.All) Prices.Apply(m.Mats);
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

        /// <summary>"Price history from DataWars2" ticked or unticked: the next refresh starts or skips the fill.</summary>
        private void OnPriceFillChanged(object sender, ValueChangedEventArgs<bool> e) => PriceFill.Enabled = e.NewValue;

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
            var before = _omitPieces.Value;
            if (_session.Req != null) _omitPieces.Value = OmitList.OnOnlyTick(_omitPieces.Value, _session.Req, slot);
            _onlyPiece.Value = slot ?? "";
            if (_model != null) ShowModel(_model);
            RereadMore(before);
        }

        /// <summary>The omitted list changed from <paramref name="before"/>: the sets after the first count what it leaves, so the account is read again.</summary>
        private void RereadMore(string before)
        {
            if (_session.More.Count > 0 && _omitPieces.Value != before) _loop.Start(rerun: true);
        }

        /// <summary>Pieces tab "Omit this piece" tick: the slot joins or leaves this armor and weight's omitted list, and every tab follows.</summary>
        private void OnOmitPiece(string slot, bool on)
        {
            var before = _omitPieces.Value;
            var shape = PickShape();
            if (_session.Req != null) _omitPieces.Value = OmitList.Omit(_omitPieces.Value, _session.Req, slot, on);
            if (FollowPicks(shape)) return;
            if (_model != null) ShowModel(_model);
            RereadMore(before);
        }

        /// <summary>Copies of the item <paramref name="group"/> picked in <paramref name="req"/> (Settings tab).</summary>
        private int PickedCount(Req req, string group) => OmitList.Wanted(_omitPieces.Value, req, group);

        /// <summary>
        /// Settings tab, an item ticked, unticked (0) or its number changed: the first <paramref name="want"/> copies are picked and every tab
        /// follows. With more sets the account is read again too, since each counts only what those before it leave.
        /// </summary>
        private void OnPickItem(Req req, string group, int want)
        {
            var before = _omitPieces.Value;
            var shape = PickShape();
            _omitPieces.Value = OmitList.Want(_omitPieces.Value, req, group, want);
            if (FollowPicks(shape)) return;
            if (_model != null) ShowModel(_model);
            RereadMore(before);
        }

        /// <summary>Omitted slots of one armor and weight.</summary>
        private HashSet<string> OmittedFor(Req req) => OmitList.Omitted(_omitPieces.Value, req);

        /// <summary>"Farm a single piece" ticked or unticked: the Pieces tab gets or loses its tick, and the numbers follow.</summary>
        private void OnSinglePieceChanged(object sender, ValueChangedEventArgs<bool> e)
        {
            if (_model != null) ShowModel(_model);
        }

        /// <summary>
        /// The item whose colours <paramref name="req"/> is shown in: its own (<see cref="Req.Only"/>), else for a set whose pieces are
        /// picked the first ticked one; null for an armor set.
        /// </summary>
        private string LookItem(Req req) =>
            req == null || !req.Set.PickPieces ? null : req.Only ?? OmitList.Ticked(_omitPieces.Value, req).FirstOrDefault();

        /// <summary>
        /// "Customize colors" changed: when the colours of a shown legendary changed, the window is rebuilt in them (controls read the
        /// colours when they are made) and the shown model is put back; the Settings tab stays open.
        /// </summary>
        private void OnColorsChanged(object sender, ValueChangedEventArgs<string> e)
        {
            if (_listing || _window == null) return;
            // every tracked set: a tab may show a later one in its own colours
            var reqs = _model?.All.Where(m => m.Req != null).Select(m => m.Req).ToList() ?? new List<Req>();
            if (reqs.Count == 0 && _session.Req != null) reqs.Add(_session.Req);
            var looks = reqs.Select(r => (r.Set, Item: LookItem(r))).DefaultIfEmpty((Set: SetData.LoadSet(_session.Id), Item: null));
            if (looks.All(l => Palette.Editable.All(c => Palette.Current(l.Set, e.PreviousValue, c.Key, l.Item) == Palette.Current(l.Set, e.NewValue, c.Key, l.Item)))) return;
            Rebuild(true, false);
        }

        /// <summary>"Reset all colors": every legendary's colours and tag colour back to the module's.</summary>
        private void ResetColors()
        {
            ColorPopup.Close();
            _listing = true;
            try { _rowColors.Value = ""; _colors.Value = ""; }
            finally { _listing = false; }
            var list = Tracked();
            if (list.Count > 1 || _multiSet.Value) FillColors(list);
            Rebuild(true, false);
        }

        /// <summary>
        /// Set picked in the Settings tab: saves the current set's progress, loads the picked set's state and data, rebuilds the window
        /// in the picked set's colours, and reads the account again. A refresh still running for the other set drops its result.
        /// </summary>
        private void OnSetChanged(object sender, ValueChangedEventArgs<string> e)
        {
            var id = _session.Sets.Any(d => d.Id == e.NewValue) ? e.NewValue : SetData.SetOrder[0];
            if (_listing || (id == _session.Id && _session.Req != null)) return;
            ApplyTracked();
            Rebuild(true, true);
        }

        /// <summary>
        /// The one follow-up of a set, weight or colour switch. With <paramref name="window"/> the window is rebuilt (controls read the
        /// colours when they are made) in the same place, with the same tab open if it was showing. With <paramref name="reload"/>
        /// the shown model is dropped, every account tab shows the "Reading API" text (or the "not in the module" one when the weight has no data)
        /// and the account is read again; without it the shown model is put back.
        /// </summary>
        private void Rebuild(bool window, bool reload)
        {
            var model = _model;
            if (reload) { _loop.PendingModel = null; _loop.PendingMessage = null; _model = null; _tasks = new List<TodayRow>(); }
            if (window)
            {
                var open = _window?.Visible == true;
                var location = _window?.Location;
                var tab = _tab;
                DisposeUi();
                BuildUi();
                if (location.HasValue) _window.Location = location.Value;
                if (open)
                {
                    if (!_menuItems[tab].Visible) tab = MaterialsTab;
                    _window.Show();
                    SelectTab(tab);
                    _menuItems[tab].Select();
                }
            }
            // without a model the new window says "Reading API": read now, so that text or the API's error follows
            if (!reload) { if (model != null) ShowModel(model); else _loop.Start(); return; }
            ShowMessage(_session.Req == null ? _session.MissingText(_weight.Value) : ApiHealth.ReadingText);
            _loop.ShowSaved();
            if (_session.Req != null) _loop.Start(true);
        }
    }
}
