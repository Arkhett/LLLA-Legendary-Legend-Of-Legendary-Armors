// Settings tab: the colours of every legendary, behind a Show/Hide button and grouped by kind.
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
    /// The Settings tab's colour section, hidden until its button is clicked: a fold per group (Armor, Trinkets, Back Items, Upgrades), in it a
    /// fold per legendary with its tag colour, one block of swatches and a Reset button, and "Reset all colors" at the bottom.
    /// </summary>
    internal sealed class ColorSection
    {
        private readonly OptionRows _rows;
        private readonly SettingEntry<string> _colors, _rowColors;
        private readonly ConfirmButton _resetAll;
        /// <summary>Whether the colour section is open; static so it survives the rebuild of this view.</summary>
        private static bool _colorsOpen;
        /// <summary>The open folds, by id; static for the same reason.</summary>
        private static readonly HashSet<string> Open = new HashSet<string>();

        /// <summary>
        /// Adds the heading, its button and the folds of <paramref name="sets"/> to the list; <paramref name="colors"/> are the palettes
        /// (<see cref="Palette"/>), <paramref name="rowColors"/> the tag colours (<see cref="RowColors"/>).
        /// </summary>
        public ColorSection(OptionRows rows, IList<SetDef> sets, SettingEntry<string> colors, SettingEntry<string> rowColors, Action resetAll)
        {
            _rows = rows;
            _colors = colors;
            _rowColors = rowColors;
            // Hidden until Show: the colour rows of every legendary take a lot of room.
            var head = new FlowPanel { Parent = _rows.List, Width = _rows.W, HeightSizingMode = SizingMode.AutoSize, FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(12, 0) };
            new Heading(Loc.T("options.colors"), _rows.W - 102) { Parent = head };
            var toggle = new StandardButton { Parent = head, Text = _colorsOpen ? Loc.T("options.hide") : Loc.T("options.show"), Width = 90, BasicTooltipText = Loc.T("options.colors.tip") };
            var body = Column(_rows.List);
            body.Visible = _colorsOpen;
            Fold(body, "armor", Loc.T("options.armor"), 0, group =>
            {
                foreach (var d in sets.Where(d => !d.PickPieces)) Fold(group, d.Id, d.Label, 1, fold => Colors(fold, d, null, d.Label));
            });
            foreach (var set in sets.Where(d => d.PickPieces))   // the sets whose pieces are picked, in menu order
            {
                var d = set;
                Fold(body, d.Id, d.ShortLabel, 0, group =>
                {
                    foreach (var item in d.Items) Fold(group, Palette.Id(d.Id, item), Words.Slot(item), 1, fold => Colors(fold, d, item, Words.Slot(item)));
                });
            }
            _resetAll = new ConfirmButton(_rows.Row(body), Loc.T("options.resetColors"), Loc.T("options.resetColors.tip"), resetAll);
            toggle.Click += (s, e) =>
            {
                _colorsOpen = body.Visible = !body.Visible;
                toggle.Text = body.Visible ? Loc.T("options.hide") : Loc.T("options.show");
                if (!body.Visible) ColorPopup.Close();
                Relayout(body);
            };
        }

        /// <summary>
        /// Lays out again every panel from <paramref name="changed"/>'s parent up to the list, after it was shown or hidden, and keeps the
        /// list's scroll place. A panel lays out only on its own: the list alone would leave the room of a closed fold under its title,
        /// and a new list height sends the scrollbar to the top.
        /// </summary>
        private void Relayout(Control changed)
        {
            var at = ScrollHold.At(_rows.List);
            for (var c = changed.Parent; c != null; c = c.Parent)
            {
                c.RecalculateLayout();
                if (c == _rows.List) break;
            }
            ScrollHold.Restore(_rows.List, at);
        }

        /// <summary>Once a second: lets an unanswered reset question time out.</summary>
        public void Tick() => _resetAll.Tick();

        private FlowPanel Column(Container parent) => new FlowPanel
        {
            Parent = parent, Width = _rows.W, HeightSizingMode = SizingMode.AutoSize, FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 6),
        };

        /// <summary>A "+" row with <paramref name="title"/> that opens what <paramref name="build"/> adds under it; built at its first opening.</summary>
        private void Fold(Container parent, string id, string title, int depth, Action<Container> build)
        {
            var head = _rows.Row(parent);
            if (depth > 0) Ui.Spacer(head, 20 * depth);
            var button = new StandardButton { Parent = head, Width = 32 };
            new Label
            {
                Parent = head, Text = title, AutoSizeWidth = true, Height = OptionRows.RowH, Font = Theme.BodyFont, TextColor = depth == 0 ? Theme.Accent : Theme.TitleC,
                VerticalAlignment = VerticalAlignment.Middle,
            };
            var body = Column(parent);
            var built = false;
            void Show()
            {
                var open = Open.Contains(id);
                if (open && !built) { build(body); built = true; }
                body.Visible = open;
                button.Text = open ? "-" : "+";
            }
            button.Click += (s, e) =>
            {
                if (!Open.Remove(id)) Open.Add(id);
                else ColorPopup.Close();
                Show();
                Relayout(body);
            };
            Show();
        }

        /// <summary>
        /// One legendary's colours: a row with its tag colour (an armor set has one per weight) and its Reset button, then a swatch and an
        /// RRGGBB box per colour. A swatch click opens a colour picker; Enter in the box keeps a typed colour. The window takes new colours
        /// of a legendary it shows at once.
        /// </summary>
        private void Colors(Container parent, SetDef set, string item, string name)
        {
            var colors = _colors;
            var id = Palette.Id(set.Id, item);
            var head = _rows.Row(parent);
            var tagTip = Ui.Tip(Loc.T("options.rowColor.tip"));
            new Label { Parent = head, Text = Loc.T("options.rowColor"), Width = OptionRows.LabelW, Height = OptionRows.RowH, TextColor = Theme.Text, Font = Theme.BodyFont, VerticalAlignment = VerticalAlignment.Middle, BasicTooltipText = tagTip };
            if (item != null) Tag(head, OmitList.Key(set.Id, SetDef.NoWeight) + "/" + item, tagTip);
            else
                foreach (var weight in TrackedList.Weights)
                {
                    new Label { Parent = head, Text = Words.Weight(weight), AutoSizeWidth = true, Height = OptionRows.RowH, TextColor = Theme.Muted, Font = Theme.SmallFont, VerticalAlignment = VerticalAlignment.Middle, BasicTooltipText = tagTip };
                    Tag(head, OmitList.Key(set.Id, weight), tagTip);
                }
            var reset = new StandardButton { Parent = head, Text = Loc.T("options.reset"), Width = Ui.FitW(Loc.T("options.reset"), 90), BasicTooltipText = Loc.F("options.reset.tip", name) };
            reset.Click += (s, e) => colors.Value = item == null ? Palette.Reset(colors.Value, id) : Palette.ResetItem(colors.Value, set.Id, item, set.Items);

            var labelW = Loc.Lang == "en" ? 100 : 115;
            var cellW = labelW + 130;
            var grid = new FlowPanel { Parent = parent, Width = _rows.W, HeightSizingMode = SizingMode.AutoSize, FlowDirection = ControlFlowDirection.LeftToRight, ControlPadding = new Vector2(12, 4) };
            var update = new List<Action>();
            foreach (var c in Palette.Editable)
            {
                var key = c.Key;
                var tip = Ui.Tip(Palette.Tip(key) + "\n" + Loc.T("options.swatch.tip"));
                var cell = new FlowPanel { Parent = grid, Width = cellW, Height = OptionRows.RowH, FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(6, 0), BasicTooltipText = tip };
                new Label { Parent = cell, Text = Palette.Label(key), Width = labelW, Height = OptionRows.RowH, TextColor = Theme.Text, Font = Theme.SmallFont, VerticalAlignment = VerticalAlignment.Middle, BasicTooltipText = tip };
                var swatch = new Panel { Parent = cell, Width = 22, Height = 22, Top = 5, BasicTooltipText = tip };
                var box = new TextBox { Parent = cell, Width = 84, BasicTooltipText = tip };
                void Refresh()
                {
                    var hex = Palette.Current(set, colors.Value, key, item);
                    box.Text = hex;
                    if (Palette.TryHex(hex, out var rgb)) swatch.BackgroundColor = new Color(rgb[0], rgb[1], rgb[2]);
                }
                swatch.Click += (s, e) => ColorPopup.Show(swatch, box.Text, hex => colors.Value = Palette.With(colors.Value, id, key, hex));
                box.EnterPressed += (s, e) =>
                {
                    if (Palette.TryHex(box.Text, out _)) colors.Value = Palette.With(colors.Value, id, key, box.Text);
                    else Refresh();
                };
                Refresh();
                update.Add(Refresh);
            }
            _rows.Follow(colors, () => { foreach (var u in update) u(); });
        }

        /// <summary>The tag colour of a tracked row (<see cref="TrackedSet.Key"/>); a click opens the picker.</summary>
        private void Tag(Container row, string key, string tip)
        {
            var swatch = new Panel { Parent = row, Width = 22, Height = 22, BasicTooltipText = tip };
            void Refresh() { var c = RowColors.Of(_rowColors.Value, key); swatch.BackgroundColor = new Color(c[0], c[1], c[2]); }
            swatch.Click += (s, e) => ColorPopup.Show(swatch, Palette.Hex(RowColors.Of(_rowColors.Value, key)), hex => _rowColors.Value = RowColors.With(_rowColors.Value, key, hex));
            Refresh();
            _rows.Follow(_rowColors, Refresh);
        }
    }
}
