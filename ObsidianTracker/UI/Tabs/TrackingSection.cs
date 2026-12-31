// Settings tab: what the HUD strip tracks.
using System.Collections.Generic;
using System.Linq;
using Blish_HUD.Controls;
using Blish_HUD.Settings;
using Microsoft.Xna.Framework;

using LLLA.Core;

namespace LLLA.UI
{
    /// <summary>
    /// "What the strip tracks": a tick per tracked legendary when there are several, the number of upcoming tasks, the Today line, overall progress, one piece from a dropdown, and materials
    /// added with "+" (a search box over the set's materials). Pieces and materials are those of the first ticked legendary and come from
    /// the shown account data (<see cref="Show"/>).
    /// </summary>
    internal sealed class TrackingSection
    {
        private readonly OptionRows _rows;
        /// <summary>The dropdown's first entry: no piece tracked (saved as "").</summary>
        private static string NoPiece => Loc.T("options.piece.none");
        private readonly StripSettings _strip;
        private readonly SettingEntry<string> _setId;
        private readonly IList<Req> _tracked, _known;
        // The first set's model, and that of the set whose piece and materials are edited here.
        private TrackerModel _first, _model;
        private readonly Dropdown _piecePick;
        private readonly FlowPanel _chips, _search, _results;
        private readonly TextBox _query;
        private bool _filling;
        /// <summary>Slot of each dropdown entry after "none", in the same order; the setting stores the slot, not its label.</summary>
        private readonly List<string> _slots = new List<string>();

        /// <summary>Adds the section's rows to the list; <paramref name="tracked"/> are the tracked legendaries in list order, empty with one set tracked whole; <paramref name="known"/> names the chips before the first model.</summary>
        public TrackingSection(OptionRows rows, StripSettings strip, SettingEntry<string> set, IList<Req> tracked, IList<Req> known)
        {
            _known = known;
            _tracked = tracked;
            _rows = rows;
            _strip = strip;
            _setId = set;
            // A sub-heading of "HUD strip": smaller, no line under it.
            new Label { Parent = _rows.List, Text = Loc.T("options.tracks"), Width = _rows.W, Height = OptionRows.RowH, Font = Theme.BodyFont, TextColor = Theme.Accent, VerticalAlignment = VerticalAlignment.Bottom };
            if (_tracked.Count > 1) SetTicks();
            _rows.Slider(Loc.T("options.next"), Loc.F("options.next.tip", StripSettings.MaxNext), strip.Next, 1, StripSettings.MaxNext);
            _rows.Toggle(strip.Today, Loc.T("options.todayLine"), Loc.T("options.todayLine.tip"));
            _rows.Toggle(strip.Progress, Loc.T("options.progress"), Loc.T("options.progress.tip"));

            var pieceTip = Loc.T("options.piece.tip");
            var row = _rows.Labeled(Loc.T("options.piece"), pieceTip);
            _piecePick = new Dropdown { Parent = row, Width = 240, BasicTooltipText = pieceTip };
            _piecePick.Items.Add(NoPiece);
            _piecePick.SelectedItem = NoPiece;
            _piecePick.ValueChanged += (s, e) =>
            {
                if (_filling) return;
                var i = _piecePick.Items.IndexOf(e.CurrentValue) - 1;   // 0 is "none"
                var v = i >= 0 && i < _slots.Count ? _slots[i] : "";
                if (v != strip.Piece.Value) strip.Piece.Value = v;
            };
            _rows.Follow(strip.Piece, SelectPiece);

            var itemTip = Loc.T("options.items.tip");
            row = _rows.Labeled(Loc.T("options.items"), itemTip);
            var add = new StandardButton { Parent = row, Text = "+", Width = 32, BasicTooltipText = Loc.T("options.items.add") };
            _chips = new FlowPanel
            {
                Parent = _rows.List, Width = _rows.W, HeightSizingMode = SizingMode.AutoSize, FlowDirection = ControlFlowDirection.LeftToRight,
                ControlPadding = new Vector2(8, 4), OuterControlPadding = new Vector2(OptionRows.LabelW + 12, 0),
            };
            _search = new FlowPanel
            {
                Parent = _rows.List, Width = _rows.W, HeightSizingMode = SizingMode.AutoSize, FlowDirection = ControlFlowDirection.SingleTopToBottom,
                ControlPadding = new Vector2(0, 4), OuterControlPadding = new Vector2(OptionRows.LabelW + 12, 0), Visible = false,
            };
            _query = new TextBox { Parent = _search, Width = 300, PlaceholderText = Loc.T("options.items.type"), BasicTooltipText = Loc.T("options.items.enter") };
            _results = new FlowPanel
            {
                Parent = _search, Width = _rows.W - OptionRows.LabelW - 24, HeightSizingMode = SizingMode.AutoSize, FlowDirection = ControlFlowDirection.LeftToRight, ControlPadding = new Vector2(8, 4),
            };
            add.Click += (s, e) =>
            {
                _search.Visible = !_search.Visible;
                add.Text = _search.Visible ? "-" : "+";
                _query.Text = "";
                if (_search.Visible) { Results(); _query.Focused = true; }
                _rows.List.RecalculateLayout();
            };
            _query.TextChanged += (s, e) => Results();
            _query.EnterPressed += (s, e) => { var first = Matches().FirstOrDefault(); if (first != null) AddItem(first.Key); };
            _rows.Follow(strip.Items, () => { Chips(); if (_search.Visible) Results(); });
            Chips();
        }

        private static string KeyOf(Req req) => OmitList.Key(req.Set.Id, req.Row);

        /// <summary>One checkbox per tracked legendary, in columns as wide as the longest name: which ones the strip shows.</summary>
        private void SetTicks()
        {
            var tip = Ui.Tip(Loc.T("options.strip.sets.tip"));
            var row = new FlowPanel
            {
                Parent = _rows.List, Width = _rows.W, HeightSizingMode = SizingMode.AutoSize, FlowDirection = ControlFlowDirection.SingleLeftToRight,
                ControlPadding = new Vector2(12, 0), BasicTooltipText = tip,
            };
            new Label { Parent = row, Text = Loc.T("options.strip.sets"), Width = OptionRows.LabelW, Height = OptionRows.RowH, TextColor = Theme.Text, Font = Theme.BodyFont, BasicTooltipText = tip };
            var w = _rows.W - OptionRows.LabelW - 24;
            var boxes = new FlowPanel { Parent = row, Width = w, HeightSizingMode = SizingMode.AutoSize, FlowDirection = ControlFlowDirection.LeftToRight, ControlPadding = new Vector2(8, 4) };
            var names = _tracked.Select(r => Words.WithWeight(Words.SetName(r), r)).ToList();
            var col = names.Max(n => (int)System.Math.Ceiling(Blish_HUD.GameService.Content.DefaultFont14.MeasureString(n).Width) + 32);
            var all = new List<(string Key, Checkbox Box)>();
            for (var i = 0; i < _tracked.Count; i++)
            {
                var key = KeyOf(_tracked[i]);
                var box = new Checkbox { Parent = boxes, Text = names[i], Width = System.Math.Min(col, w), Height = OptionRows.RowH, Checked = !StripTrack.Hidden(_strip.Hidden.Value).Contains(key), BasicTooltipText = tip };
                box.CheckedChanged += (s, e) =>
                {
                    if (StripTrack.Hidden(_strip.Hidden.Value).Contains(key) == e.Checked) _strip.Hidden.Value = StripTrack.WithHidden(_strip.Hidden.Value, key, e.Checked);
                };
                all.Add((key, box));
            }
            _rows.Follow(_strip.Hidden, () =>
            {
                var hidden = StripTrack.Hidden(_strip.Hidden.Value);
                foreach (var (key, box) in all) box.Checked = !hidden.Contains(key);
                if (_first != null) Show(_first); else Chips();
            });
        }

        /// <summary>Id of the set whose materials are edited: the first ticked legendary's, or the first one's with none ticked.</summary>
        private string SetId
        {
            get
            {
                if (_model != null) return _model.Req.Set.Id;
                var hidden = StripTrack.Hidden(_strip.Hidden.Value);
                return (_tracked.Count > 1 ? _tracked.FirstOrDefault(r => !hidden.Contains(KeyOf(r))) : null)?.Set.Id ?? _setId.Value;
            }
        }

        /// <summary>Takes the shown model (the first set's): fills the piece dropdown with the pieces of the strip's first legendary and names the tracked materials.</summary>
        public void Show(TrackerModel first)
        {
            _first = first;
            // the legendary whose materials the strip lists (StripTrack.OnStrip), so the materials added here are the ones it reads
            var model = _model = StripTrack.OnStrip(first, _strip.Hidden.Value).Select(s => s.M).FirstOrDefault() ?? StripTrack.Shown(first, _strip.Hidden.Value).FirstOrDefault() ?? first;
            _filling = true;
            _piecePick.Items.Clear();
            _piecePick.Items.Add(NoPiece);
            _slots.Clear();
            _slots.AddRange(model.Req.Pieces.Where(p => !model.Omitted.Contains(p.Slot)).OrderBy(p => p.Order).Select(p => p.Slot));
            foreach (var s in _slots) _piecePick.Items.Add(Words.Slot(s));
            _filling = false;
            SelectPiece();
            Chips();
            if (_search.Visible) Results();
        }

        private void SelectPiece()
        {
            var v = _strip.Piece.Value;
            _filling = true;
            _piecePick.SelectedItem = !string.IsNullOrEmpty(v) && _slots.Contains(v) ? Words.Slot(v) : NoPiece;
            _filling = false;
        }

        private List<string> TrackedKeys() => StripTrack.Keys(_strip.Items.Value, SetId);

        private void AddItem(string key)
        {
            var keys = TrackedKeys();
            if (keys.Contains(key) || keys.Count >= StripTrack.MaxItems) return;
            keys.Add(key);
            _query.Text = "";
            _strip.Items.Value = StripTrack.WithKeys(_strip.Items.Value, SetId, keys);
        }

        /// <summary>Search matches that are not tracked yet.</summary>
        private List<MaterialRow> Matches()
        {
            var keys = TrackedKeys();
            return StripTrack.Search(_model, _query.Text, 12).Where(m => !keys.Contains(m.Key)).ToList();
        }

        /// <summary>The name of material <paramref name="key"/> from the set data, for a chip with no model yet; the key when no set has it.</summary>
        private string DataName(string key)
        {
            var mat = _known.OrderByDescending(r => r.Set.Id == SetId).SelectMany(r => r.Materials).FirstOrDefault(x => x.Key == key);
            return mat == null ? key : Names.Of(mat.Name);
        }

        /// <summary>The tracked materials as buttons; a click removes one.</summary>
        private void Chips()
        {
            _chips.ClearChildren();
            var keys = TrackedKeys();
            if (keys.Count == 0)
                new Label { Parent = _chips, Text = Loc.T("options.items.none"), AutoSizeWidth = true, Height = 26, TextColor = Theme.Muted, Font = Theme.BodyFont };
            foreach (var k in keys)
            {
                var key = k;
                var name = _model != null && _model.ByKey.TryGetValue(key, out var m) ? m.Name : DataName(key);
                var chip = new StandardButton { Parent = _chips, Text = name + "  x", Width = (int)Theme.BodyFont.MeasureString(name + "  x").Width + 30, BasicTooltipText = Loc.F("options.items.remove", name) };
                chip.Click += (s, e) => _strip.Items.Value = StripTrack.WithKeys(_strip.Items.Value, SetId, TrackedKeys().Where(x => x != key));
            }
            _rows.List.RecalculateLayout();
        }

        /// <summary>The search results as buttons; a click adds one.</summary>
        private void Results()
        {
            _results.ClearChildren();
            string note = null;
            if (_model == null) note = Loc.T("options.items.wait");
            else if (TrackedKeys().Count >= StripTrack.MaxItems) note = Loc.F("options.items.full", StripTrack.MaxItems);
            else if (_query.Text.Trim() == "") note = Loc.T("options.items.hint");
            else
            {
                var found = Matches();
                if (found.Count == 0) note = Loc.T("options.items.nomatch");
                foreach (var m in found)
                {
                    var key = m.Key;
                    var b = new StandardButton { Parent = _results, Text = m.Name, Width = (int)Theme.BodyFont.MeasureString(m.Name).Width + 30, BasicTooltipText = Loc.F("options.items.addOne", m.Name) };
                    b.Click += (s, e) => AddItem(key);
                }
            }
            if (note != null) new Label { Parent = _results, Text = note, AutoSizeWidth = true, Height = 26, TextColor = Theme.Muted, Font = Theme.BodyFont };
            _rows.List.RecalculateLayout();
        }
    }
}
