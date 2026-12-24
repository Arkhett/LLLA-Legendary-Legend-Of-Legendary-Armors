// Floating "Shopping list" window opened from the Pieces tab.
// One window, refilled with the shown model on every open and on a price change.
using System.Linq;
using Blish_HUD;
using Blish_HUD.Content;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using LLLA.Core;

namespace LLLA.UI
{
    /// <summary>
    /// Every tradable material the pieces still lack (<see cref="Views.Shopping"/>): price mark, icon, name, how many, the price
    /// of one, the gold for all and the TP / Wiki / Guide buttons, with the total on top. One window, refilled on every open.
    /// </summary>
    internal sealed class ShoppingWindow
    {
        private StandardWindow _win;
        private FlowPanel _list;
        private int _w;
        private TrackerModel _model;
        private Panel _tint;

        /// <summary>Starts listening for price mode changes; the window itself is built on the first <see cref="Show"/>.</summary>
        public ShoppingWindow() => Prices.Changed += OnPricesChanged;

        /// <summary>Opens the window on <paramref name="model"/>'s list and brings it to the front; builds it on first use.</summary>
        public void Show(TrackerModel model)
        {
            if (_win == null) Build();
            _model = model;
            Fill();
            _win.Show();
            _win.BringWindowToFront();
        }

        /// <summary>A new model while the window is open: refill it.</summary>
        public void Refresh(TrackerModel model)
        {
            if (_win == null || !_win.Visible) return;
            _model = model;
            Fill();
        }

        private void OnPricesChanged()
        {
            if (_win == null || !_win.Visible || _model == null) return;
            Prices.Apply(_model.Mats);
            Fill();
        }

        /// <summary>Creates the window, its price switch and the list.</summary>
        private void Build()
        {
            _win = new StandardWindow(
                AsyncTexture2D.FromAssetId(155985),
                new Rectangle(40, 26, 913, 691),
                new Rectangle(44, 34, 905, 679),
                new Point(760, 640))
            {
                Parent = GameService.Graphics.SpriteScreen,
                Title = Loc.T("shopping.title"),
                Location = new Point(220, 220),
                SavesPosition = true,
                Id = ModuleIds.Window("ShoppingList"),
            };
            _tint = new Panel { Parent = _win, Location = new Point(-8, -8), Size = _win.ContentRegion.Size + new Point(16, 16), BackgroundColor = Theme.Shade };
            var bar = new FlowPanel { Parent = _win, Width = _win.ContentRegion.Width, Height = 34, FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(8, 0), OuterControlPadding = new Vector2(8, 2) };
            PriceSwitch.Add(bar, 190);
            _list = new FlowPanel
            {
                Parent = _win, Location = new Point(0, 38), Size = new Point(_win.ContentRegion.Width, _win.ContentRegion.Height - 38), CanScroll = true,
                FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 4), OuterControlPadding = new Vector2(8, 2),
            };
            _w = _list.Width - Ui.ScrollW - 16;
        }

        /// <summary>Fills the list from the current model, in its armor's colours (the second armor's own, see <see cref="SetSwap.Look"/>).</summary>
        private void Fill()
        {
            using (SetSwap.Look(_model))
            {
                _tint.BackgroundColor = Theme.Shade;
                FillInLook();
            }
        }

        private void FillInLook()
        {
            _list.ClearChildren();
            if (_model == null) return;
            var rows = Views.Shopping(_model);
            _win.Subtitle = _model.Req.Set.Label + " (" + Words.Weight(_model.Req.Weight) + ")";
            var total = new FlowPanel { Parent = _list, Width = _w, HeightSizingMode = SizingMode.AutoSize, FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(8, 0) };
            Ui.SummaryLabel(total, Loc.F("shopping.total", Prices.Words));
            Ui.Coins(total, (long)(rows.Sum(r => r.Gold) * 10000), big: true);
            if (rows.Count == 0)
            {
                Ui.Cell(_list, _w, Loc.T("shopping.none"), Theme.Muted);
                return;
            }
            var cols = Ui.Columns(_w - 16 - ItemUi.IconCellW - ItemUi.ButtonsW - 2 * Ui.ColGap, 40, 14, 23);   // the fourth column takes the rest
            TableHead.Add(_list, _w, cols, new[] { Loc.T("shopping.col.material"), Loc.T("shopping.col.toBuy"), Loc.T("shopping.col.each"), Loc.T("shopping.col.total") });
            for (var i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                var row = new Card
                {
                    Parent = _list, Width = _w, HeightSizingMode = SizingMode.AutoSize, Background = i % 2 == 0 ? Theme.Card : Theme.RowAlt,
                    FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(Ui.ColGap, 0), OuterControlPadding = new Vector2(8, 4),
                };
                ItemUi.Icon(row, _model, r.Mat);
                ItemUi.Name(row, cols[0], _model, r.Mat);
                Ui.Cell(row, cols[1], Text.N(r.Count), Theme.Text, big: true);
                var each = new FlowPanel { Parent = row, Width = cols[2], HeightSizingMode = SizingMode.AutoSize };
                Ui.Coins(each, r.Unit);
                var all = new FlowPanel { Parent = row, Width = cols[3], HeightSizingMode = SizingMode.AutoSize };
                Ui.Coins(all, (long)(r.Gold * 10000));
                ItemUi.Buttons(row, r.Mat);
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
