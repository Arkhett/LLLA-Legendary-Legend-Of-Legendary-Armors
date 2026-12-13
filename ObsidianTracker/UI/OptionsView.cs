// Settings tab: the module's options on one page, each control bound to a Blish HUD setting.
// Built by the main window part of the module and disposed with it.
using System;
using System.Collections.Generic;
using System.Linq;
using Blish_HUD.Controls;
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
        private const int LabelW = 170, RowH = 32;
        private readonly List<Action> _unhook = new List<Action>();
        private readonly FlowPanel _list, _warn;
        private readonly int _w;
        private string _warnKey;

        /// <summary>Builds the Settings tab in <paramref name="parent"/>; each argument is the setting its control edits.</summary>
        public OptionsView(Panel parent, SettingEntry<string> set, IList<SetDef> sets, SettingEntry<ArmorWeight> weight, SettingEntry<bool> suffused, SettingEntry<bool> singlePiece, StripSettings strip,
                           SettingEntry<bool> banner, SettingEntry<int> bannerSeconds, SettingEntry<bool> reminders, SettingEntry<bool> weeklyNotices, SettingEntry<bool> showTips,
                           SettingEntry<int> guideSize, SettingEntry<string> colors, SettingEntry<int> shardSilver,
                           SettingEntry<bool> multiSet, SettingEntry<string> secondSet, SettingEntry<ArmorWeight> secondWeight)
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

            new Heading("What legendary armor to track?", _w) { Parent = _list };
            Pick("Legendary armor", "The armor set the whole module follows: tabs, guides and colours. Each set keeps its own progress.",
                 set, sets.Select(d => d.Name).ToArray(), n => sets.FirstOrDefault(d => d.Name == n)?.Id ?? set.Value,
                 id => sets.FirstOrDefault(d => d.Id == id)?.Name ?? id);
            Toggle(multiSet, "Farm more than one legendary armor at the same time",
                   "Adds a second armor (another set, or this one in another weight). Materials are prioritized towards the first armor: "
                   + "the second counts only what the first one leaves. Timegate Plan, Materials, Craft & Forge, Pieces and History get a button at the top right to switch between the two.");
            if (multiSet.Value)
                Pick("Second legendary armor", "The second armor. Picking the first one again tracks it in a second weight.",
                     secondSet, sets.Select(d => d.Name).ToArray(), n => sets.FirstOrDefault(d => d.Name == n)?.Id ?? secondSet.Value,
                     id => sets.FirstOrDefault(d => d.Id == id)?.Name ?? id);

            new Heading("Armor", _w) { Parent = _list };
            var current = sets.FirstOrDefault(d => d.Id == set.Value) ?? SetDef.Obsidian();
            var weightRow = Pick("Armor weight", "Which weight of the set the tabs follow. Changing it reads the account again.",
                 weight, Enum.GetNames(typeof(ArmorWeight)), s => (ArmorWeight)Enum.Parse(typeof(ArmorWeight), s));
            if (current.Has("suffused"))
                Toggle(weightRow, suffused, "Suffused/Slumbering (tier 2)",
                   "Also follow the tier 2 skins: the Runestone and Tincture rows on the Today tab, and on the Pieces tab the tier 2 info with the Suffused and Slumbering (no effects) skins you have unlocked. Off hides them.", 230);
            else if (current.Has("variants"))
                Toggle(weightRow, suffused, current.VariantsLabel, current.VariantsDescription, 230);
            Toggle(weightRow, singlePiece, "Farm a single piece",
                   "Replaces the Pieces tab's \"Farm first\" tick with \"Farm only this piece\". With a piece ticked, every tab and the HUD strip count that piece alone: "
                   + "needs, progress, gold, finish date, History and the piece's collection (Obsidian). Spare materials still count the whole set, so nothing another piece needs shows as spare.", 170);
            if (multiSet.Value)
            {
                Pick("Second armor weight", "Weight of the second armor. Changing it reads the account again.",
                     secondWeight, Enum.GetNames(typeof(ArmorWeight)), s => (ArmorWeight)Enum.Parse(typeof(ArmorWeight), s));
                if (secondSet.Value == set.Value && secondWeight.Value == weight.Value)
                    Ui.Cell(_list, _w, "The second armor is the same set and weight as the first: pick another weight or armor.", Theme.Warn);
            }

            new Heading("HUD strip", _w) { Parent = _list };
            Toggle(strip.Show, "Show HUD strip",
                   "Small box on the game screen with the next timed tasks, today's progress and the finish date. Drag it to move it, click it to open the tracker.");
            SizeSlider("Text size", "Size of the strip's text. Drag to change it.", strip.Size);
            Pick("Text colour", "Timing: green while the next task is on, amber when it starts soon. The others are fixed colours.",
                 strip.TextColor, StripSettings.TextColors.Keys.ToArray(), s => s);
            Pick("Background", "Colour of the box behind the text.", strip.Back, StripSettings.Backs.Keys.ToArray(), s => s);
            Slider("Background opacity", "0 = no box, only text; 100 = solid.", strip.Opacity, 0, 100);
            Tracking(strip, set);

            new Heading("Guides", _w) { Parent = _list };
            SizeSlider("Text size", "Size of all text in the Guides tab except the titles: grey notes and the notice included. Drag to change it.", guideSize);

            new Heading("Craft & Forge", _w) { Parent = _list };
            Slider("Spirit Shard value (silver)", "What one Spirit Shard is worth to you. Mystic Forge promotions take Philosopher's Stones, 10 per Spirit Shard; "
                   + "their cost counts this value. 0 leaves them out of the gold, but the tab still names the shards used.", shardSilver, 0, 100);

            new Heading("Notices", _w) { Parent = _list };
            Toggle(banner, "Map arrival banner", "When you enter a map with Today tasks still to do, names them on screen.");
            Slider("Map banner seconds", "How long the map arrival banner stays on screen (1 to 10 seconds).", bannerSeconds, 1, 10);
            Toggle(reminders, "Event reminders", "Master switch for the reminders you turn on per task with Notification ON in the Today tab.");
            Toggle(weeklyNotices, "Weekly notices", "From Friday until the weekly reset (Monday 07:30 UTC), reminds you of weekly tasks still open: "
                   + "on the Today tab, on screen once a day and on the HUD strip.");
            Toggle(showTips, "Today notices (warnings and tips)", "Off hides the whole Notices card at the bottom of the Today tab.");

            // Hidden until Show: the colour rows of every set take a lot of room. Open/closed and the scroll survive the window
            // rebuild that a colour change of the shown set causes.
            var head = new FlowPanel { Parent = _list, Width = _w, HeightSizingMode = SizingMode.AutoSize, FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(12, 0) };
            new Heading("Customize colors", _w - 102) { Parent = head };
            var toggle = new StandardButton { Parent = head, Text = _colorsOpen ? "Hide" : "Show", Width = 90, BasicTooltipText = "Show or hide the colour settings of each armor." };
            var body = new FlowPanel
            {
                Parent = _list, Width = _w, HeightSizingMode = SizingMode.AutoSize, Visible = _colorsOpen,
                FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 6),
            };
            foreach (var d in sets) Colors(body, d, colors);
            toggle.Click += (s, e) =>
            {
                _colorsOpen = body.Visible = !body.Visible;
                toggle.Text = body.Visible ? "Hide" : "Show";
                if (!body.Visible) ColorPopup.Close();
                _list.RecalculateLayout();
            };
            _list.RecalculateLayout();
            _list.VerticalScrollOffset = _scroll;
        }

        private const string NoPiece = "None";
        private StripSettings _strip;
        private SettingEntry<string> _setId;
        private TrackerModel _model;
        private Dropdown _piecePick;
        private FlowPanel _chips, _search, _results;
        private TextBox _query;
        private bool _filling;

        /// <summary>
        /// "What the strip tracks": overall progress, one piece from a dropdown, and materials added with "+" (a search box over
        /// the set's materials). Pieces and materials come from the shown account data (<see cref="Show"/>).
        /// </summary>
        private void Tracking(StripSettings strip, SettingEntry<string> set)
        {
            _strip = strip;
            _setId = set;
            // A sub-heading of "HUD strip": smaller, no line under it.
            new Label { Parent = _list, Text = "What the strip tracks", Width = _w, Height = RowH, Font = Theme.BodyFont, TextColor = Theme.Accent, VerticalAlignment = VerticalAlignment.Bottom };
            Slider("Next tasks shown", "How many upcoming timed tasks the strip lists (1 to " + StripSettings.MaxNext + ").", strip.Next, 1, StripSettings.MaxNext);
            Toggle(strip.Today, "Today line", "The line with today's done count and the finish date. Off leaves it out.");
            Toggle(strip.Progress, "Overall progress", "One line with how far the whole set is, as on the History tab.");

            const string pieceTip = "One piece the strip follows: its progress and parts done, or \"crafted\". None leaves it out.";
            var row = Labeled("Piece", pieceTip);
            _piecePick = new Dropdown { Parent = row, Width = 240, BasicTooltipText = pieceTip };
            _piecePick.Items.Add(NoPiece);
            _piecePick.SelectedItem = NoPiece;
            _piecePick.ValueChanged += (s, e) =>
            {
                if (_filling) return;
                var v = e.CurrentValue == NoPiece ? "" : e.CurrentValue;
                if (v != strip.Piece.Value) strip.Piece.Value = v;
            };
            Follow(strip.Piece, SelectPiece);

            const string itemTip = "Materials the strip counts, as have / need. Click + and type part of a name to add one (up to 8 per armor); click a name to remove it.";
            row = Labeled("Materials", itemTip);
            var add = new StandardButton { Parent = row, Text = "+", Width = 32, BasicTooltipText = "Add a material to the strip." };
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
            _query = new TextBox { Parent = _search, Width = 300, PlaceholderText = "Type a material name", BasicTooltipText = "Enter adds the first match." };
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
            foreach (var p in model.Req.Pieces.OrderBy(p => p.Order)) _piecePick.Items.Add(p.Slot);
            _filling = false;
            SelectPiece();
            Chips();
            if (_search.Visible) Results();
        }

        private void SelectPiece()
        {
            var v = _strip.Piece.Value;
            _filling = true;
            _piecePick.SelectedItem = !string.IsNullOrEmpty(v) && _piecePick.Items.Contains(v) ? v : NoPiece;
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
                new Label { Parent = _chips, Text = "None yet: click + to add one.", AutoSizeWidth = true, Height = 26, TextColor = Theme.Muted, Font = Theme.BodyFont };
            foreach (var k in keys)
            {
                var key = k;
                var name = _model != null && _model.ByKey.TryGetValue(key, out var m) ? m.Name : key;
                var chip = new StandardButton { Parent = _chips, Text = name + "  x", Width = (int)Theme.BodyFont.MeasureString(name + "  x").Width + 30, BasicTooltipText = "Remove " + name + " from the strip." };
                chip.Click += (s, e) => _strip.Items.Value = StripTrack.WithKeys(_strip.Items.Value, _setId.Value, TrackedKeys().Where(x => x != key));
            }
            _list.RecalculateLayout();
        }

        /// <summary>The search results as buttons; a click adds one.</summary>
        private void Results()
        {
            _results.ClearChildren();
            string note = null;
            if (_model == null) note = "The materials show once the account data is read.";
            else if (TrackedKeys().Count >= StripTrack.MaxItems) note = "The strip already tracks " + StripTrack.MaxItems + " materials: remove one first.";
            else if (_query.Text.Trim() == "") note = "Type part of a name, e.g. clover.";
            else
            {
                var found = Matches();
                if (found.Count == 0) note = "No material of this armor matches.";
                foreach (var m in found)
                {
                    var key = m.Key;
                    var b = new StandardButton { Parent = _results, Text = m.Name, Width = (int)Theme.BodyFont.MeasureString(m.Name).Width + 30, BasicTooltipText = "Add " + m.Name + " to the strip." };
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
                new Heading("API problems", _w) { Parent = _warn, Color = Theme.Bad };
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
            new Label { Parent = head, Text = set.Name, Width = LabelW + 120, Height = RowH, TextColor = Theme.TitleC, Font = Theme.BodyFont, VerticalAlignment = VerticalAlignment.Middle };
            var reset = new StandardButton { Parent = head, Text = "Reset", Width = 90, BasicTooltipText = "Back to the module's colours for " + set.Name + "." };
            reset.Click += (s, e) => colors.Value = Palette.Reset(colors.Value, set.Id);

            const int CellW = 230;
            var grid = new FlowPanel { Parent = parent, Width = _w, HeightSizingMode = SizingMode.AutoSize, FlowDirection = ControlFlowDirection.LeftToRight, ControlPadding = new Vector2(12, 4) };
            var update = new List<Action>();
            foreach (var c in Palette.Editable)
            {
                var key = c.Key;
                var tip = Ui.Tip(c.Tip + "\nClick the swatch to pick a colour, or type it as RRGGBB (e.g. E1B950) and press Enter.");
                var cell = new FlowPanel { Parent = grid, Width = CellW, Height = RowH, FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(6, 0), BasicTooltipText = tip };
                new Label { Parent = cell, Text = c.Label, Width = 100, Height = RowH, TextColor = Theme.Text, Font = Theme.SmallFont, VerticalAlignment = VerticalAlignment.Middle, BasicTooltipText = tip };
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
            var box = new Checkbox { Parent = row, Text = text, Width = width, Checked = entry.Value, BasicTooltipText = tip };
            box.CheckedChanged += (s, e) => { if (entry.Value != e.Checked) entry.Value = e.Checked; };
            Follow(entry, () => box.Checked = entry.Value);
        }

        /// <summary>A dropdown bound both ways to a setting, shown as text.</summary>
        private FlowPanel Pick<T>(string text, string tip, SettingEntry<T> entry, string[] items, Func<string, T> parse, Func<T, string> show = null)
        {
            show = show ?? (v => v.ToString());
            var row = Labeled(text, tip);
            var pick = new Dropdown { Parent = row, Width = 240, BasicTooltipText = tip };
            foreach (var i in items) pick.Items.Add(i);
            pick.SelectedItem = show(entry.Value);
            pick.ValueChanged += (s, e) => { var v = parse(e.CurrentValue); if (!Equals(v, entry.Value)) entry.Value = v; };
            Follow(entry, () => pick.SelectedItem = show(entry.Value));
            return row;
        }

        /// <summary>A slider with its number, bound both ways to an int setting.</summary>
        private void Slider(string text, string tip, SettingEntry<int> entry, int min, int max)
        {
            var row = Labeled(text, tip);
            var bar = new TrackBar { Parent = row, Width = 260, MinValue = min, MaxValue = max, Value = MathHelper.Clamp(entry.Value, min, max), SmallStep = true, BasicTooltipText = tip };
            var num = new Label { Parent = row, Width = 60, Height = RowH, Text = entry.Value.ToString(), TextColor = Theme.Muted, Font = Theme.BodyFont };
            bar.ValueChanged += (s, e) => { var v = (int)Math.Round(e.Value); if (v != entry.Value) entry.Value = v; num.Text = v.ToString(); };
            Follow(entry, () => { bar.Value = MathHelper.Clamp(entry.Value, min, max); num.Text = entry.Value.ToString(); });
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
            void Shown() => num.Text = Theme.TextSizes[Theme.SizeIndex(entry.Value)] + " pt";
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
