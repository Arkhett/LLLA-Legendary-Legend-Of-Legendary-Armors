// Settings tab: the tick list that chooses which items of a gear set to farm, and the number of copies wanted.
using System;
using System.Collections.Generic;
using System.Linq;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;

using LLLA.Core;

namespace LLLA.UI
{
    /// <summary>The Settings tab's tick list of a gear set's items, and the "- Want 2 +" steppers of the items in the list of tracked sets.</summary>
    internal sealed class PiecePickers
    {
        private readonly OptionRows _rows;
        /// <summary>Copies of an item picked in a set; and the call that stores a new number.</summary>
        private readonly Func<Req, string, int> _picked;
        private readonly Action<Req, string, int> _onPick;
        /// <summary>The tick lists shown: their panel and the set they pick from.</summary>
        private readonly List<(FlowPanel Panel, Req Req)> _pickers = new List<(FlowPanel, Req)>();

        /// <summary>The steppers in the list of tracked sets: their panel and the item's data.</summary>
        private readonly List<(Panel Panel, Req Req)> _steppers = new List<(Panel, Req)>();

        private TrackerModel _model;

        /// <summary>Lists added to <paramref name="rows"/>; <paramref name="picked"/> reads an item's picked copies and <paramref name="onPick"/> stores a new number.</summary>
        public PiecePickers(OptionRows rows, Func<Req, string, int> picked, Action<Req, string, int> onPick)
        {
            _rows = rows;
            _picked = picked;
            _onPick = onPick;
        }

        /// <summary>A gear set's tick list: which items to farm, in two columns.</summary>
        public void Add(Req req)
        {
            if (req == null) return;
            Ui.Cell(_rows.List, _rows.W, Loc.T("options.pick"), Theme.Muted);
            var panel = new FlowPanel
            {
                Parent = _rows.List, Width = _rows.W, HeightSizingMode = SizingMode.AutoSize, FlowDirection = ControlFlowDirection.LeftToRight, ControlPadding = new Vector2(12, 6),
            };
            _pickers.Add((panel, req));
            FillPicker(panel, req);
        }

        /// <summary>One cell per item: icon, tick with the name, and for a ticked item with copies the "- Want 2 +" stepper.</summary>
        private void FillPicker(FlowPanel panel, Req req)
        {
            const int rowH = 36;
            // the set's rows share its pieces: a copy owned by any of them is owned
            var mine = _model?.All.Where(m => m.Req.Set.Id == req.Set.Id && m.Req.Weight == req.Weight).ToList();
            var model = mine?.FirstOrDefault();
            var cellW = (_rows.W - 12) / 2;
            panel.ClearChildren();
            foreach (var g in OmitList.Items(req))
            {
                var group = g;
                var copies = OmitList.CopiesOf(req, group);
                var owned = model == null ? 0 : copies.Count(p => mine.Any(m => m.Crafted.Contains(p.Slot)));
                var want = _picked(req, group);
                var cell = new Panel { Parent = panel, Width = cellW, Height = rowH };
                ItemUi.PieceIcon(cell, model, copies[0]).Location = new Point(0, 2);
                var name = Words.Slot(group);
                // before the first read the copies owned are unknown, not 0: no new tick stores a number from them (an old one can go)
                var unread = model == null;
                var box = new Checkbox
                {
                    Parent = cell, Text = name, Checked = want > 0, Location = new Point(ItemUi.IconSize + 8, 10), Width = cellW - ItemUi.IconSize - 8 - StepW - 6,
                    BasicTooltipText = Ui.Tip(name + "\n" + (unread ? Loc.T("options.pick.unread") : Loc.F("options.pick.tip", owned, copies.Count))),
                    Enabled = !unread || want > 0,
                };
                box.CheckedChanged += (s, e) => { _onPick(req, group, e.Checked ? Math.Min(copies.Count, owned + 1) : 0); Repick(); };
                if (want > 0 && copies.Count > 1) AddStepper(cell, new Point(cellW - StepW, 5), req, group, copies.Count, owned, want, !unread);
            }
        }

        /// <summary>Width of a "- Want 2 +" stepper.</summary>
        public const int StepW = 130;

        /// <summary>
        /// "- Want 2 +" of an item with copies: not under the copies owned, nor over <paramref name="most"/>. "-" waits for the first read
        /// (<paramref name="read"/>), which brings the copies owned.
        /// </summary>
        private void AddStepper(Container cell, Point at, Req req, string group, int most, int owned, int want, bool read)
        {
            var tip = Ui.Tip(Loc.F("pieces.want.tip", most));
            void Step(string text, int left, int to, bool on)
            {
                var b = new StandardButton { Parent = cell, Text = text, Width = 26, Location = new Point(at.X + left, at.Y), Enabled = on, BasicTooltipText = tip };
                b.Click += (s, e) => { _onPick(req, group, to); Repick(); };
            }
            Step("-", 0, want - 1, read && want > Math.Max(1, owned));
            new Label
            {
                Parent = cell, Text = Loc.F("pieces.want", want), Location = new Point(at.X + 28, at.Y), Width = StepW - 56, Height = 26, Font = Theme.BodyFont, TextColor = Theme.Text,
                HorizontalAlignment = HorizontalAlignment.Center, BasicTooltipText = tip,
            };
            Step("+", StepW - 26, want + 1, want < most);
        }

        /// <summary>The stepper of a row of the list of tracked sets; empty room for an armor or an item with one copy.</summary>
        public void AddCopies(Container row, Req req)
        {
            var panel = new Panel { Parent = row, Width = StepW, Height = OptionRows.RowH };
            if (req?.Only == null || OmitList.CopiesOf(req, req.Only).Count < 2) return;
            _steppers.Add((panel, req));
            FillStepper(panel, req);
        }

        private void FillStepper(Panel panel, Req req)
        {
            var model = _model?.All.FirstOrDefault(m => m.Key == OmitList.Key(req.Set.Id, req.Row));
            var copies = OmitList.CopiesOf(req, req.Only);
            panel.ClearChildren();
            AddStepper(panel, Point.Zero, req, req.Only, copies.Count, model == null ? 0 : copies.Count(p => model.Crafted.Contains(p.Slot)), _picked(req, req.Only), model != null);
        }

        /// <summary>Draws the tick lists again: after a pick, and when a model brings the copies owned.</summary>
        private void Repick()
        {
            if (_rows.List.Parent == null) return;   // the pick rebuilt the window
            foreach (var (panel, req) in _pickers) FillPicker(panel, req);
            foreach (var (panel, req) in _steppers) FillStepper(panel, req);
            _rows.List.RecalculateLayout();
        }

        /// <summary>Takes the shown model: its crafted pieces are the copies owned.</summary>
        public void Show(TrackerModel model)
        {
            _model = model;
            Repick();
        }
    }
}
