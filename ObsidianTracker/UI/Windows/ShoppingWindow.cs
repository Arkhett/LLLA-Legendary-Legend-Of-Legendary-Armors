// Floating "Shopping list" window opened from the Pieces tab.
// One window, refilled with the shown models on every open, price change and new model.
using System.Collections.Generic;
using System.Linq;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using LLLA.Core;

namespace LLLA.UI
{
    /// <summary>
    /// Every tradable material the pieces of the shown sets still lack (<see cref="Unified.Shopping"/>): price mark, icon, name, how many, the price
    /// of one, the gold for all and the TP / Wiki / Guide buttons, with the total on top. One window, refilled on every open.
    /// </summary>
    internal sealed class ShoppingWindow
    {
        private StandardWindow _win;
        private FlowPanel _list;
        private int _w;
        private List<TrackerModel> _models;
        private Panel _tint;
        // The one piece shown, from its "Shopping list" button on the Pieces tab: the key of its set and its slot; null for every piece.
        private string _key;
        private string _slot;
        // Set by Show for another list than the one open: the next fill starts at the top.
        private bool _top;

        /// <summary>Starts listening for price mode changes; the window itself is built on the first <see cref="Show"/>.</summary>
        public ShoppingWindow() => Prices.Changed += OnPricesChanged;

        /// <summary>
        /// Opens the window on the list of <paramref name="models"/>, or on the piece in <paramref name="slot"/> of <paramref name="of"/> alone,
        /// and brings it to the front; builds it on first use.
        /// </summary>
        public void Show(List<TrackerModel> models, TrackerModel of = null, string slot = null)
        {
            if (_win == null) Build();
            _models = models;
            var key = of?.Key;
            var pick = of == null ? null : slot;
            _top = !_win.Visible || key != _key || pick != _slot;
            _key = key;
            _slot = pick;
            Fill();
            _win.Show();
            _win.BringWindowToFront();
        }

        /// <summary>New models while the window is open: refill it.</summary>
        public void Refresh(List<TrackerModel> models)
        {
            if (_win == null || !_win.Visible) return;
            _models = models;
            Fill();
        }

        private void OnPricesChanged()
        {
            if (_win == null || !_win.Visible || _models == null) return;
            foreach (var M in _models) Prices.Apply(M.Mats);
            Fill();
        }

        /// <summary>Creates the window, its price switch and the list.</summary>
        private void Build()
        {
            _win = PopupWindow.Create("ShoppingList", new Point(760, 640), new Point(220, 220));
            _win.Title = Loc.T("shopping.title");
            _tint = PopupWindow.Tint(_win);
            var bar = new FlowPanel { Parent = _win, Width = _win.ContentRegion.Width, Height = 34, FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(8, 0), OuterControlPadding = new Vector2(8, 2) };
            PriceSwitch.Add(bar, 190);
            _list = new FlowPanel
            {
                Parent = _win, Location = new Point(0, 38), Size = new Point(_win.ContentRegion.Width, _win.ContentRegion.Height - 38), CanScroll = true,
                FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 4), OuterControlPadding = new Vector2(8, 2),
            };
            _w = _list.Width - Ui.ScrollW - 16;
        }

        /// <summary>
        /// The set of the one piece shown, found again by its key after a refresh (as <see cref="CraftStepsWindow"/> does), among every
        /// tracked set (a refresh can bring only the picked one); null for every piece or once that set is gone.
        /// </summary>
        private TrackerModel PieceModel() => _slot == null || _models == null || _models.Count == 0 ? null
            : _models[0].First.All.FirstOrDefault(m => m.Key == _key);

        /// <summary>Fills the list from the current models: one in its armor's colours (the second armor's own, see <see cref="SetSwap.Look"/>), several in the first set's.</summary>
        private void Fill()
        {
            using (SetSwap.Look(PieceModel() ?? _models?[0]))
            {
                _tint.BackgroundColor = Theme.Shade;
                FillInLook();
            }
        }

        private void FillInLook()
        {
            if (_top) ScrollHold.Top(_list); else ScrollHold.Clear(_list);
            _top = false;
            if (_models == null) return;
            var piece = PieceModel();
            var first = piece ?? _models[0];
            var several = piece == null && _models.Count > 1;
            var rows = piece != null ? Unified.Shopping(new[] { piece }, _slot) : Unified.Shopping(_models);
            _win.Subtitle = several ? string.Join(", ", _models.Select(SetTags.Name))
                : Words.WithWeight(Words.SetName(first.Req), first.Req) + (piece != null ? " - " + Words.Slot(_slot) : "");
            var total = new FlowPanel { Parent = _list, Width = _w, HeightSizingMode = SizingMode.AutoSize, FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(8, 0) };
            Ui.SummaryLabel(total, Loc.F("shopping.total", Prices.Words));
            Ui.Coins(total, (long)(rows.Sum(r => r.Row.Gold) * 10000), big: true);
            // The optional permission is off: say how to see the orders. A saved read may be from before it was asked for.
            if (first.Acc.OnOrder == null && !first.Saved) Ui.Cell(_list, _w, Loc.T("orders.perm"), Theme.Muted);
            if (rows.Count == 0)
            {
                Ui.Cell(_list, _w, Loc.T("shopping.none"), Theme.Muted);
                return;
            }
            var cols = Ui.Columns(_w - 16 - ItemUi.IconCellW - ItemUi.ButtonsW - 2 * Ui.ColGap, 40, 14, 23);   // the fourth column takes the rest
            TableHead.Add(_list, _w, cols, new[] { Loc.T("shopping.col.material"), Loc.T("shopping.col.toBuy"), Loc.T("shopping.col.each"), Loc.T("shopping.col.total") });
            for (var i = 0; i < rows.Count; i++)
            {
                var of = rows[i].Of;
                var r = rows[i].Row;
                var row = new Card
                {
                    Parent = _list, Width = _w, HeightSizingMode = SizingMode.AutoSize, Background = i % 2 == 0 ? Theme.Card : Theme.RowAlt,
                    FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(Ui.ColGap, 0), OuterControlPadding = new Vector2(8, 4),
                };
                ItemUi.Icon(row, of[0], r.Mat);
                if (several)
                {
                    SetTags.Tint(row, of);
                    var cell = SetTags.Cell(row, cols[0]);
                    ItemUi.Name(cell, cols[0], of[0], r.Mat);
                    var own = rows[i].Each;
                    SetTags.Add(cell, cols[0], of, j => Loc.T("shopping.col.toBuy") + " " + Text.N(own[j].Count));
                }
                else ItemUi.Name(row, cols[0], of[0], r.Mat);
                var count = new FlowPanel { Parent = row, Width = cols[1], HeightSizingMode = SizingMode.AutoSize, FlowDirection = ControlFlowDirection.SingleTopToBottom };
                Ui.Cell(count, cols[1], Text.N(r.Count), Theme.Text, big: true);
                if (r.Mat.OrderText != "") Ui.Cell(count, cols[1], r.Mat.OrderText, Theme.Info, Loc.T("orders.tip"));
                var each = new FlowPanel { Parent = row, Width = cols[2], HeightSizingMode = SizingMode.AutoSize };
                Ui.Coins(each, r.Unit);
                var all = new FlowPanel { Parent = row, Width = cols[3], HeightSizingMode = SizingMode.AutoSize };
                Ui.Coins(all, (long)(r.Gold * 10000));
                using (several ? SetTags.Guides(of) : null) ItemUi.Buttons(row, r.Mat);
            }
        }

        /// <summary>Stops listening and disposes the window if it was built.</summary>
        public void Dispose()
        {
            Prices.Changed -= OnPricesChanged;
            _win?.Dispose();
        }
    }
}
