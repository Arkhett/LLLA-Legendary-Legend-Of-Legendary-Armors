// Settings tab: the module's options on one page, each control bound to a Blish HUD setting.
// Built by the main window part of the module and disposed with it.
using System;
using System.Collections.Generic;
using System.Linq;
using Blish_HUD.Controls;
using Blish_HUD.Input;
using Blish_HUD.Settings;
using Microsoft.Xna.Framework;

using LLLA.Core;

namespace LLLA.UI
{
    /// <summary>
    /// The Settings tab: the module's options on one page (armor weight, HUD strip with its look and what it tracks, map banner, event reminders).
    /// Each option explains itself in a hover tooltip. Each control writes its <see cref="SettingEntry{T}"/> and follows it back,
    /// so Blish HUD's module settings page and a strip drag stay in sync.
    /// </summary>
    internal sealed class OptionsView : IDisposable
    {
        private const int RowH = 32;
        // Width of the setting names; other languages need more than English.
        private static int LabelW => Loc.Lang == "en" ? 170 : 250;
        private readonly List<Action> _unhook = new List<Action>();
        private readonly FlowPanel _list, _warn;
        private readonly int _w;
        private string _warnKey;

        /// <summary>Builds the Settings tab in <paramref name="parent"/>; each argument is the setting its control edits.</summary>
        public OptionsView(Panel parent, SettingEntry<string> set, IList<SetDef> sets, SettingEntry<ArmorWeight> weight, SettingEntry<bool> suffused, SettingEntry<bool> singlePiece, StripSettings strip,
                           SettingEntry<bool> banner, SettingEntry<int> bannerSeconds, SettingEntry<bool> reminders, SettingEntry<bool> weeklyNotices, SettingEntry<bool> readyNotices, SettingEntry<int> priceDip, SettingEntry<int> priceDipRate, SettingEntry<bool> showTips,
                           SettingEntry<int> guideSize, SettingEntry<string> colors, SettingEntry<int> shardSilver, SettingEntry<int> priceGreen, SettingEntry<int> priceRed,
                           SettingEntry<bool> multiSet, SettingEntry<string> secondSet, SettingEntry<ArmorWeight> secondWeight, SettingEntry<KeyBinding> toggleKey,
                           Func<string> exportData, Func<string> importData, Func<string> importSource)
        {
            _w = parent.Width - 30;
            _list = new FlowPanel
            {
                Parent = parent, Size = parent.Size, CanScroll = true,
                FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 6), OuterControlPadding = new Vector2(10, 6),
            };

            // API problems in red on top (hidden while there are none); filled by SetWarnings.
            _warn = new FlowPanel
            {
                Parent = _list, Width = _w, HeightSizingMode = SizingMode.AutoSize, Visible = false,
                FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 4),
            };

            // Where to report a wrong translation; not shown in English. A click opens the page.
            if (Loc.Translated)
            {
                var note = new Label
                {
                    Parent = _list, Width = _w, AutoSizeHeight = true, Font = Theme.BodyFont, TextColor = Theme.Muted,
                    Text = Theme.Wrap(Theme.BodyFont, Loc.F("options.translation", ModuleIds.RepoUrl), _w - 2), BasicTooltipText = Ui.Tip(Loc.T("options.translation.tip")),
                };
                note.Click += (s, e) => TodayView.OpenLink(ModuleIds.RepoUrl);
            }

            new Heading(Loc.T("options.track"), _w) { Parent = _list };
            Pick(Loc.T("options.set"), Loc.T("options.set.tip"),
                 set, sets.Select(d => d.Label).ToArray(), n => sets.FirstOrDefault(d => d.Label == n)?.Id ?? set.Value,
                 id => sets.FirstOrDefault(d => d.Id == id)?.Label ?? id);
            Toggle(multiSet, Loc.T("options.multi"), Loc.T("options.multi.tip"));
            if (multiSet.Value)
                Pick(Loc.T("options.set2"), Loc.T("options.set2.tip"),
                     secondSet, sets.Select(d => d.Label).ToArray(), n => sets.FirstOrDefault(d => d.Label == n)?.Id ?? secondSet.Value,
                     id => sets.FirstOrDefault(d => d.Id == id)?.Label ?? id);

            new Heading(Loc.T("options.armor"), _w) { Parent = _list };
            var current = sets.FirstOrDefault(d => d.Id == set.Value) ?? SetDef.Obsidian();
            var weights = Enum.GetNames(typeof(ArmorWeight));
            var weightRow = Pick(Loc.T("options.weight"), Loc.T("options.weight.tip"),
                 weight, weights.Select(Words.Weight).ToArray(), s => ParseWeight(weights, s), v => Words.Weight(v.ToString()));
            if (current.Has("suffused"))
                Toggle(weightRow, suffused, Loc.T("options.suffused"), Loc.T("options.suffused.tip"), 230);
            else if (current.Has("variants"))
                Toggle(weightRow, suffused, current.VariantsText, current.VariantsTip, 230);
            Toggle(weightRow, singlePiece, Loc.T("options.single"), Loc.T("options.single.tip"), 170);
            if (multiSet.Value)
            {
                Pick(Loc.T("options.weight2"), Loc.T("options.weight2.tip"),
                     secondWeight, weights.Select(Words.Weight).ToArray(), s => ParseWeight(weights, s), v => Words.Weight(v.ToString()));
                if (secondSet.Value == set.Value && secondWeight.Value == weight.Value)
                    Ui.Cell(_list, _w, Loc.T("options.same"), Theme.Warn);
            }

            new Heading(Loc.T("options.strip"), _w) { Parent = _list };
            Toggle(strip.Show, Loc.T("settings.showHudStrip.name"), Loc.T("options.strip.tip"));
            SizeSlider(Loc.T("options.textSize"), Loc.T("options.strip.size.tip"), strip.Size);
            PickColor(Loc.T("options.strip.color"), Loc.T("options.strip.color.tip"), strip.TextColor, StripSettings.TextColors.Keys.ToArray());
            PickColor(Loc.T("options.strip.back"), Loc.T("options.strip.back.tip"), strip.Back, StripSettings.Backs.Keys.ToArray());
            Slider(Loc.T("options.strip.opacity"), Loc.T("options.strip.opacity.tip"), strip.Opacity, 0, 100);
            Tracking(strip, set);

            new Heading(Loc.T("options.guides"), _w) { Parent = _list };
            SizeSlider(Loc.T("options.textSize"), Loc.T("options.guides.size.tip"), guideSize);

            new Heading(Loc.T("options.craft"), _w) { Parent = _list };
            Slider(Loc.T("options.shard"), Loc.T("options.shard.tip"), shardSilver, 0, 100, onRelease: true);
            Slider(Loc.T("options.priceGreen"), Loc.T("options.priceGreen.tip"), priceGreen, 1, PriceHistory.MaxPercent, v => v + "%", onRelease: true);
            Slider(Loc.T("options.priceRed"), Loc.T("options.priceRed.tip"), priceRed, 1, PriceHistory.MaxPercent, v => v + "%", onRelease: true);

            new Heading(Loc.T("options.notices"), _w) { Parent = _list };
            Toggle(banner, Loc.T("settings.mapBanner.name"), Loc.T("options.banner.tip"));
            Slider(Loc.T("options.bannerSeconds"), Loc.T("options.bannerSeconds.tip"), bannerSeconds, 1, 10);
            Toggle(reminders, Loc.T("options.reminders"), Loc.T("options.reminders.tip"));
            Toggle(weeklyNotices, Loc.T("options.weekly"), Loc.T("options.weekly.tip"));
            Toggle(readyNotices, Loc.T("options.ready"), Loc.T("options.ready.tip"));
            Slider(Loc.T("options.priceDip"), Loc.T("options.priceDip.tip"), priceDip, 0, Announce.MaxPercent,
                   v => v == 0 ? Loc.T("options.off") : v + "%");
            Slider(Loc.T("options.priceRate"), Loc.T("options.priceRate.tip"), priceDipRate, 0, Announce.Rates.Length - 1, Announce.RateLabel, 140);
            Toggle(showTips, Loc.T("options.tips"), Loc.T("options.tips.tip"));

            new Heading(Loc.T("options.window"), _w) { Parent = _list };
            KeyRow(Loc.T("options.key"), Loc.T("options.key.tip"), toggleKey);

            new Heading(Loc.T("options.data"), _w) { Parent = _list };
            DataButtons(exportData, importData, importSource);

            // Hidden until Show: the colour rows of every set take a lot of room. Open/closed and the scroll survive the window
            // rebuild that a colour change of the shown set causes.
            var head = new FlowPanel { Parent = _list, Width = _w, HeightSizingMode = SizingMode.AutoSize, FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(12, 0) };
            new Heading(Loc.T("options.colors"), _w - 102) { Parent = head };
            var toggle = new StandardButton { Parent = head, Text = _colorsOpen ? Loc.T("options.hide") : Loc.T("options.show"), Width = 90, BasicTooltipText = Loc.T("options.colors.tip") };
            var body = new FlowPanel
            {
                Parent = _list, Width = _w, HeightSizingMode = SizingMode.AutoSize, Visible = _colorsOpen,
                FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 6),
            };
            foreach (var d in sets) Colors(body, d, colors);
            toggle.Click += (s, e) =>
            {
                _colorsOpen = body.Visible = !body.Visible;
                toggle.Text = body.Visible ? Loc.T("options.hide") : Loc.T("options.show");
                if (!body.Visible) ColorPopup.Close();
                _list.RecalculateLayout();
            };
            _list.RecalculateLayout();
            _list.VerticalScrollOffset = _scroll;
        }

        /// <summary>The dropdown's first entry: no piece tracked (saved as "").</summary>
        private static string NoPiece => Loc.T("options.piece.none");
        private StripSettings _strip;
        private SettingEntry<string> _setId;
        private TrackerModel _model;
        private Dropdown _piecePick;
        private FlowPanel _chips, _search, _results;
        private TextBox _query;
        private bool _filling;
        /// <summary>Slot of each dropdown entry after "none", in the same order; the setting stores the slot, not its label.</summary>
        private readonly List<string> _slots = new List<string>();

        /// <summary>
        /// "What the strip tracks": overall progress, one piece from a dropdown, and materials added with "+" (a search box over
        /// the set's materials). Pieces and materials come from the shown account data (<see cref="Show"/>).
        /// </summary>
        private void Tracking(StripSettings strip, SettingEntry<string> set)
        {
            _strip = strip;
            _setId = set;
            // A sub-heading of "HUD strip": smaller, no line under it.
            new Label { Parent = _list, Text = Loc.T("options.tracks"), Width = _w, Height = RowH, Font = Theme.BodyFont, TextColor = Theme.Accent, VerticalAlignment = VerticalAlignment.Bottom };
            Slider(Loc.T("options.next"), Loc.F("options.next.tip", StripSettings.MaxNext), strip.Next, 1, StripSettings.MaxNext);
            Toggle(strip.Today, Loc.T("options.todayLine"), Loc.T("options.todayLine.tip"));
            Toggle(strip.Progress, Loc.T("options.progress"), Loc.T("options.progress.tip"));

            var pieceTip = Loc.T("options.piece.tip");
            var row = Labeled(Loc.T("options.piece"), pieceTip);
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
            Follow(strip.Piece, SelectPiece);

            var itemTip = Loc.T("options.items.tip");
            row = Labeled(Loc.T("options.items"), itemTip);
            var add = new StandardButton { Parent = row, Text = "+", Width = 32, BasicTooltipText = Loc.T("options.items.add") };
            _chips = new FlowPanel
            {
                Parent = _list, Width = _w, HeightSizingMode = SizingMode.AutoSize, FlowDirection = ControlFlowDirection.LeftToRight,
                ControlPadding = new Vector2(8, 4), OuterControlPadding = new Vector2(LabelW + 12, 0),
            };
            _search = new FlowPanel
            {
                Parent = _list, Width = _w, HeightSizingMode = SizingMode.AutoSize, FlowDirection = ControlFlowDirection.SingleTopToBottom,
                ControlPadding = new Vector2(0, 4), OuterControlPadding = new Vector2(LabelW + 12, 0), Visible = false,
            };
            _query = new TextBox { Parent = _search, Width = 300, PlaceholderText = Loc.T("options.items.type"), BasicTooltipText = Loc.T("options.items.enter") };
            _results = new FlowPanel
            {
                Parent = _search, Width = _w - LabelW - 24, HeightSizingMode = SizingMode.AutoSize, FlowDirection = ControlFlowDirection.LeftToRight, ControlPadding = new Vector2(8, 4),
            };
            add.Click += (s, e) =>
            {
                _search.Visible = !_search.Visible;
                add.Text = _search.Visible ? "-" : "+";
                _query.Text = "";
                if (_search.Visible) { Results(); _query.Focused = true; }
                _list.RecalculateLayout();
            };
            _query.TextChanged += (s, e) => Results();
            _query.EnterPressed += (s, e) => { var first = Matches().FirstOrDefault(); if (first != null) AddItem(first.Key); };
            Follow(strip.Items, () => { Chips(); if (_search.Visible) Results(); });
            Chips();
        }

        /// <summary>Takes the shown model: fills the piece dropdown with its pieces and names the tracked materials.</summary>
        public void Show(TrackerModel model)
        {
            _model = model;
            if (_piecePick == null) return;
            _filling = true;
            _piecePick.Items.Clear();
            _piecePick.Items.Add(NoPiece);
            _slots.Clear();
            _slots.AddRange(model.Req.Pieces.OrderBy(p => p.Order).Select(p => p.Slot));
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

        private List<string> TrackedKeys() => StripTrack.Keys(_strip.Items.Value, _setId.Value);

        private void AddItem(string key)
        {
            var keys = TrackedKeys();
            if (keys.Contains(key) || keys.Count >= StripTrack.MaxItems) return;
            keys.Add(key);
            _query.Text = "";
            _strip.Items.Value = StripTrack.WithKeys(_strip.Items.Value, _setId.Value, keys);
        }

        /// <summary>Search matches that are not tracked yet.</summary>
        private List<MaterialRow> Matches()
        {
            var keys = TrackedKeys();
            return StripTrack.Search(_model, _query.Text, 12).Where(m => !keys.Contains(m.Key)).ToList();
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
                var name = _model != null && _model.ByKey.TryGetValue(key, out var m) ? m.Name : key;
                var chip = new StandardButton { Parent = _chips, Text = name + "  x", Width = (int)Theme.BodyFont.MeasureString(name + "  x").Width + 30, BasicTooltipText = Loc.F("options.items.remove", name) };
                chip.Click += (s, e) => _strip.Items.Value = StripTrack.WithKeys(_strip.Items.Value, _setId.Value, TrackedKeys().Where(x => x != key));
            }
            _list.RecalculateLayout();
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
            _list.RecalculateLayout();
        }

        /// <summary>The API problems at the top of the tab in red, with a heading; none hides the block.</summary>
        public void SetWarnings(IList<string> warnings)
        {
            var key = ApiHealth.Key(warnings);
            if (key == _warnKey) return;
            _warnKey = key;
            _warn.ClearChildren();
            _warn.Visible = warnings != null && warnings.Count > 0;
            if (_warn.Visible)
            {
                new Heading(Loc.T("options.api"), _w) { Parent = _warn, Color = Theme.Bad };
                foreach (var w in warnings)
                    new Label { Parent = _warn, Width = _w, AutoSizeHeight = true, Text = Theme.Wrap(Theme.BodyFont, w, _w - 2), Font = Theme.BodyFont, TextColor = Theme.Bad };
            }
            _list.RecalculateLayout();
        }

        /// <summary>Whether the colour section is open; static so it survives the rebuild of this view.</summary>
        private static bool _colorsOpen;
        /// <summary>Scroll offset of the list at dispose; restored by the next instance.</summary>
        private static int _scroll;

        /// <summary>
        /// One armor's colours: a title with its Reset button, then a swatch and an RRGGBB box per colour. A swatch click opens
        /// a colour picker; Enter in the box keeps a typed colour. The window takes new colours of the armor it shows at once.
        /// </summary>
        private void Colors(Container parent, SetDef set, SettingEntry<string> colors)
        {
            var head = Row(parent);
            new Label { Parent = head, Text = set.Label, Width = LabelW + 120, Height = RowH, TextColor = Theme.TitleC, Font = Theme.BodyFont, VerticalAlignment = VerticalAlignment.Middle };
            var reset = new StandardButton { Parent = head, Text = Loc.T("options.reset"), Width = Ui.FitW(Loc.T("options.reset"), 90), BasicTooltipText = Loc.F("options.reset.tip", set.Label) };
            reset.Click += (s, e) => colors.Value = Palette.Reset(colors.Value, set.Id);

            var labelW = Loc.Lang == "en" ? 100 : 115;
            var cellW = labelW + 130;
            var grid = new FlowPanel { Parent = parent, Width = _w, HeightSizingMode = SizingMode.AutoSize, FlowDirection = ControlFlowDirection.LeftToRight, ControlPadding = new Vector2(12, 4) };
            var update = new List<Action>();
            foreach (var c in Palette.Editable)
            {
                var key = c.Key;
                var tip = Ui.Tip(Palette.Tip(key) + "\n" + Loc.T("options.swatch.tip"));
                var cell = new FlowPanel { Parent = grid, Width = cellW, Height = RowH, FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(6, 0), BasicTooltipText = tip };
                new Label { Parent = cell, Text = Palette.Label(key), Width = labelW, Height = RowH, TextColor = Theme.Text, Font = Theme.SmallFont, VerticalAlignment = VerticalAlignment.Middle, BasicTooltipText = tip };
                var swatch = new Panel { Parent = cell, Width = 22, Height = 22, Top = 5, BasicTooltipText = tip };
                var box = new TextBox { Parent = cell, Width = 84, BasicTooltipText = tip };
                void Refresh()
                {
                    var hex = Palette.Current(set, colors.Value, key);
                    box.Text = hex;
                    if (Palette.TryHex(hex, out var rgb)) swatch.BackgroundColor = new Color(rgb[0], rgb[1], rgb[2]);
                }
                swatch.Click += (s, e) => ColorPopup.Show(swatch, box.Text, hex => colors.Value = Palette.With(colors.Value, set.Id, key, hex));
                box.EnterPressed += (s, e) =>
                {
                    if (Palette.TryHex(box.Text, out _)) colors.Value = Palette.With(colors.Value, set.Id, key, box.Text);
                    else Refresh();
                };
                Refresh();
                update.Add(Refresh);
            }
            Follow(colors, () => { foreach (var u in update) u(); });
        }

        private FlowPanel Row(Container parent = null) => new FlowPanel
        {
            Parent = parent ?? _list, Width = _w, Height = RowH, FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(12, 0),
        };

        private FlowPanel Labeled(string text, string tip)
        {
            var row = Row();
            tip = tip == null ? null : Ui.Tip(tip);
            row.BasicTooltipText = tip;
            new Label { Parent = row, Text = text, Width = LabelW, Height = RowH, TextColor = Theme.Text, Font = Theme.BodyFont, BasicTooltipText = tip };
            return row;
        }

        /// <summary>A checkbox bound both ways to a bool setting.</summary>
        private void Toggle(SettingEntry<bool> entry, string text, string tip) => Toggle(Row(), entry, text, tip);

        /// <summary>A checkbox bound both ways to a bool setting, added to <paramref name="row"/>.</summary>
        private void Toggle(Container row, SettingEntry<bool> entry, string text, string tip, int width = 300)
        {
            var box = new Checkbox { Parent = row, Text = text, Width = Ui.FitCheckW(text, width), Checked = entry.Value, BasicTooltipText = tip };
            box.CheckedChanged += (s, e) => { if (entry.Value != e.Checked) entry.Value = e.Checked; };
            Follow(entry, () => box.Checked = entry.Value);
        }

        /// <summary>A dropdown bound both ways to a setting, shown as text.</summary>
        private FlowPanel Pick<T>(string text, string tip, SettingEntry<T> entry, string[] items, Func<string, T> parse, Func<T, string> show = null)
        {
            show = show ?? (v => v.ToString());
            var row = Labeled(text, tip);
            var pick = new Dropdown { Parent = row, Width = items.Select(i => Ui.FitW(i, 240, 44)).DefaultIfEmpty(240).Max(), BasicTooltipText = tip };
            foreach (var i in items) pick.Items.Add(i);
            pick.SelectedItem = show(entry.Value);
            pick.ValueChanged += (s, e) => { var v = parse(e.CurrentValue); if (!Equals(v, entry.Value)) entry.Value = v; };
            Follow(entry, () => pick.SelectedItem = show(entry.Value));
            return row;
        }

        /// <summary>A dropdown of strip colours: shows their labels, stores the English name.</summary>
        private void PickColor(string text, string tip, SettingEntry<string> entry, string[] names) =>
            Pick(text, tip, entry, names.Select(Words.Color).ToArray(), s => names.FirstOrDefault(n => Words.Color(n) == s) ?? entry.Value, Words.Color);

        /// <summary>The weight whose label is <paramref name="label"/>.</summary>
        private static ArmorWeight ParseWeight(string[] names, string label) =>
            (ArmorWeight)Enum.Parse(typeof(ArmorWeight), names.First(n => Words.Weight(n) == label));

        /// <summary>
        /// A slider with its number (or <paramref name="show"/>'s text for it), bound both ways to an int setting. With
        /// <paramref name="onRelease"/> a drag moves only the number and the setting changes once, when the mouse button is
        /// let go: for settings that redraw every tab, too slow to do on each step.
        /// </summary>
        private void Slider(string text, string tip, SettingEntry<int> entry, int min, int max, Func<int, string> show = null, int numW = 60, bool onRelease = false)
        {
            show = show ?? (v => v.ToString());
            var row = Labeled(text, tip);
            var bar = new TrackBar { Parent = row, Width = 260, MinValue = min, MaxValue = max, Value = MathHelper.Clamp(entry.Value, min, max), SmallStep = true, BasicTooltipText = tip };
            var num = new Label { Parent = row, Width = numW, Height = RowH, Text = show(entry.Value), TextColor = Theme.Muted, Font = Theme.BodyFont };
            void Save() { var v = (int)Math.Round(bar.Value); if (v != entry.Value) entry.Value = v; }
            bar.ValueChanged += (s, e) => { num.Text = show((int)Math.Round(e.Value)); if (!onRelease || !bar.Dragging) Save(); };
            if (onRelease) bar.IsDraggingChanged += (s, e) => { if (!e.Value) Save(); };
            Follow(entry, () => { bar.Value = MathHelper.Clamp(entry.Value, min, max); num.Text = show(entry.Value); });
        }

        /// <summary>
        /// Blish HUD's own key box for a key binding setting: it edits the binding in place, and Blish saves it with the other settings.
        /// </summary>
        private void KeyRow(string text, string tip, SettingEntry<KeyBinding> entry)
        {
            var row = Labeled(text, tip);
            new KeybindingAssigner(entry.Value) { Parent = row, Width = 260, NameWidth = 0, KeyBindingName = "", BasicTooltipText = Ui.Tip(tip) };
        }

        private StandardButton _import;
        private Label _dataNote;
        private DateTime _importArmed;

        /// <summary>
        /// "Export data" saves every armor's progress to one dated file; "Import data" puts the newest export back. Import asks for a
        /// second click within 5 seconds. The line under them says what happened.
        /// </summary>
        private void DataButtons(Func<string> exportData, Func<string> importData, Func<string> importSource)
        {
            var row = Row();
            var export = new StandardButton { Parent = row, Text = Loc.T("options.export"), Width = 160, BasicTooltipText = Loc.T("options.export.tip") };
            _import = new StandardButton { Parent = row, Text = Loc.T("options.import"), Width = 200, BasicTooltipText = Loc.T("options.import.tip") };
            _dataNote = new Label { Parent = _list, Width = _w, AutoSizeHeight = true, Text = "", TextColor = Theme.Muted, Font = Theme.BodyFont, WrapText = true };
            void Note(string t) { _dataNote.Text = t ?? ""; _list.RecalculateLayout(); }
            export.Click += (s, e) => Note(exportData());
            _import.Click += (s, e) =>
            {
                var now = DateTime.UtcNow;
                if (now < _importArmed) { _importArmed = default; _import.Text = Loc.T("options.import"); Note(importData()); return; }
                var source = importSource();
                if (source == null) { Note(Loc.T("options.import.none")); return; }
                _importArmed = now.AddSeconds(5);
                _import.Text = Loc.T("options.import.confirm");
                Note(Loc.F("options.import.ask", source));
            };
        }

        /// <summary>Once a second: an armed "Import data" that was not clicked again in time goes back to its normal text.</summary>
        public void Tick()
        {
            if (_import == null || _importArmed == default || DateTime.UtcNow < _importArmed) return;
            _importArmed = default;
            _import.Text = Loc.T("options.import");
            _dataNote.Text = "";
        }

        /// <summary>
        /// A text size bar: it snaps to the sizes Blish has fonts for (<see cref="Theme.TextSizes"/>, 11 to 36) and saves the
        /// size in points; the number beside it shows the size.
        /// </summary>
        private void SizeSlider(string text, string tip, SettingEntry<int> entry)
        {
            var row = Labeled(text, tip);
            int last = Theme.TextSizes.Length - 1;
            var bar = new TrackBar { Parent = row, Width = 260, MinValue = 0, MaxValue = last, Value = Theme.SizeIndex(entry.Value), SmallStep = true, BasicTooltipText = tip };
            var num = new Label { Parent = row, Width = 60, Height = RowH, TextColor = Theme.Muted, Font = Theme.BodyFont };
            void Shown() => num.Text = Loc.F("unit.pt", Theme.TextSizes[Theme.SizeIndex(entry.Value)]);
            Shown();
            bar.ValueChanged += (s, e) =>
            {
                var pt = Theme.TextSizes[MathHelper.Clamp((int)Math.Round(e.Value), 0, last)];
                if (pt != entry.Value) entry.Value = pt;
                Shown();
            };
            Follow(entry, () => { bar.Value = Theme.SizeIndex(entry.Value); Shown(); });
        }

        /// <summary>Calls <paramref name="update"/> when <paramref name="entry"/> changes from elsewhere; the handler is removed on dispose.</summary>
        private void Follow<T>(SettingEntry<T> entry, Action update)
        {
            EventHandler<Blish_HUD.ValueChangedEventArgs<T>> h = (s, e) => update();
            entry.SettingChanged += h;
            _unhook.Add(() => entry.SettingChanged -= h);
        }

        /// <summary>Unhooks every setting handler, remembers the scroll offset and disposes the list.</summary>
        public void Dispose()
        {
            foreach (var u in _unhook) u();
            _scroll = _list.VerticalScrollOffset; // the colour picker stays open: a colour change rebuilds this view under it
            _list.Dispose();
        }
    }
}
