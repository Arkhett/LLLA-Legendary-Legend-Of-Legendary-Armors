// Materials tab: every material with have / need, trading post prices and gold to finish, filtered by group.
// Drawn from the TrackerModel by the main window part of the module; History reuses its group list.
using System;
using System.Collections.Generic;
using System.Linq;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using LLLA.Core;

namespace LLLA.UI
{
    /// <summary>
    /// The Materials tab: every material with have / need, trading post prices and gold to finish,
    /// filtered by group (Buy, Farm, time-gated, Craft). Open materials first, finished ones last.
    /// Each group has its own colour (stripe on the row, pill, filter button tooltip); money shows with coin icons.
    /// </summary>
    internal sealed class MaterialsView
    {
        /// <summary>Filter buttons; History uses the same ones.</summary>
        internal static readonly string[] Groups ={ "All", "Buy", "Farm", "Farm (time-gated)", "Craft" };

        private readonly FlowPanel _root;
        private readonly FlowPanel _summary;
        private readonly FlowPanel _list;
        private readonly List<StandardButton> _filters = new List<StandardButton>();
        private readonly int _w;
        private string _group = "All";
        private TrackerModel _model;
        private readonly SortMode _sort = new SortMode();
        private readonly FlowPanel _sortBar;
        private Panel _sortButton;

        /// <summary>Builds the tab in <paramref name="parent"/>: group filter bar with the price switch and sort button, then the list.</summary>
        public MaterialsView(Container parent)
        {
            _root = TabShell.Root(parent, out _w);
            _sortBar = GroupBar.Create(_root, _w, Groups, () => _group, g => { _group = g; Redraw(); }, false, (b, g) => _filters.Add(b));
            TabShell.Body(_root, _w, 84, Theme.RowGap, out _summary, out _list);
        }

        /// <summary>Stores <paramref name="model"/> and redraws the list.</summary>
        public void Show(TrackerModel model)
        {
            _model = model;
            Redraw();
        }

        /// <summary>Redraws the filter state, the summary badges and the material rows for the current group and sort.</summary>
        private void Redraw() { using (SetSwap.Look(_model)) DrawInLook(); }

        // Redraw's body, in the shown armor's look.
        private void DrawInLook()
        {
            // The Buy button stays clickable (its second click switches the price) and shows brackets while it filters.
            foreach (var b in _filters)
                if (PriceSwitch.IsBuy(b)) b.Text = PriceSwitch.BuyText(_group == PriceSwitch.BuyGroup);
                else b.Enabled = b.Text != _group;
            _sortButton?.Dispose();
            _sortButton = SortButton.Add(_sortBar, _sort, Redraw);
            if (_model == null) return;
            var M = _model;

            var mats = _sort.Apply(M.Mats.Where(m => !m.Def.InfoOnly && (_group == "All" || m.Def.Group == _group)).OrderBy(m => m.Left <= 0 ? 1 : 0),
                                   m => m.Pct, m => m.GoldLeft, m => m.Name);
            var goldLeft = mats.Sum(m => m.GoldLeft);             // in gold, not copper
            var walletCopper = M.Acc.Wallet.Get(1);
            var wallet = Text.Gold(walletCopper);

            // Summary: open count, cost to buy the rest, wallet, then a can-buy-all badge or the shortfall. Example: "12 of 40 still needed · to buy: [coins] · wallet: [coins] · buy it all now / short by [coins]"
            _summary.ClearChildren();
            new Badge(Loc.F("materials.stillNeeded", mats.Count(m => m.Left > 0), mats.Count), Theme.Warn) { Parent = _summary };
            Piece(Loc.T("materials.toBuy"));
            Ui.Coins(_summary, (long)(goldLeft * 10000), big: true);
            Piece("   " + Loc.T("materials.wallet"));
            Ui.Coins(_summary, walletCopper, big: true);
            if (goldLeft > 0)
            {
                if (wallet >= goldLeft) new Badge(Loc.T("materials.canBuy"), Theme.Good) { Parent = _summary };
                else
                {
                    new Badge(Loc.T("materials.shortBy"), Theme.Bad) { Parent = _summary };
                    Ui.Coins(_summary, (long)((goldLeft - wallet) * 10000), big: true);
                }
            }

            _list.ClearChildren();
            // icon | Material | Have / need | Left | Pending | Buy order or Instant buy (each) | Gold to finish | Group + TP Wiki Guide
            // The Group pill and the buttons share one cell with a thin gap; the pill gets the width of the longest group name so it is never cut.
            ItemUi.TailWidths(out var groupW, out var tailW);
            var cols = Ui.Columns(_w - 16 - ItemUi.IconCellW - tailW - 2 * Ui.ColGap, 25, 19, 9, 9, 23);
            TableHead.Add(_list, _w, cols, new[] { Loc.T("materials.col.material"), Loc.T("materials.col.have"), Loc.T("materials.col.left"), Loc.T("materials.col.pending"), Prices.Instant ? Loc.T("materials.col.price.instant") : Loc.T("materials.col.price.order"), Loc.T("materials.col.gold") }, tailW, Loc.T("table.group"));
            foreach (var m in mats)
            {
                var done = m.Left <= 0;
                var row = Ui.RowCard(_list, _w, Theme.Group(m.Def.Group));
                ItemUi.Icon(row, M, m);
                ItemUi.Name(row, cols[0], M, m);
                Ui.Bar(row, cols[1] - 10, m.Pct, done ? Theme.Good : Theme.Group(m.Def.Group), Ui.Count(m.Have, m.Need));
                Ui.Cell(row, cols[2], done ? Loc.T("materials.done") : m.Left.ToString("N0"), done ? Theme.Good : Theme.TitleC);
                var pend = Ui.Cell(row, cols[3], m.Pending > 0 ? "+" + m.Pending.ToString("N0") : "-", m.Pending > 0 ? Theme.Info : Theme.Muted);
                if (m.Pending > 0) pend.BasicTooltipText = Ui.Tip(Loc.T("materials.pending.tip") + "\n" + Containers.Describe(M.Acc, m.Key));
                if (m.Tradable)
                {
                    // The price the Buy filter picks, with the price chart pinned to the cell's right edge so it never wraps below.
                    var price = new Panel { Parent = row, Width = cols[4], HeightSizingMode = SizingMode.AutoSize };
                    Ui.Coins(price, m.Buy);
                    var series = M.State == null ? new List<long>() : PriceHistory.Series(M.State.Prices, m.Key);
                    var spark = Ui.Spark(price, series, PriceHistory.Cheap(series) ? Theme.Good : Theme.Muted, PriceHistory.Tip(series));
                    if (spark != null) spark.Left = price.Width - spark.Width;
                }
                else Ui.Cell(row, cols[4], Loc.T("materials.notTradable"), Theme.Muted);
                if (m.GoldLeft > 0) Ui.CoinCell(row, cols[5], (long)(m.GoldLeft * 10000));
                else Ui.Cell(row, cols[5], "-", Theme.Muted);
                ItemUi.GroupTail(row, groupW, tailW, m);
            }

            var more = MoreInfo.Attach(_list, _w);
            var spare = Surplus.Line(M.Mats);
            if (spare != "")
            {
                MoreInfo.Title(more, Loc.T("materials.spare"), Loc.T("materials.spare.tip"));
                MoreInfo.Lines(more, spare, Theme.Info);
            }
            var picks = BuyVsCraft.Picks(M.Mats, M.Req);
            if (picks.Count > 0)
            {
                MoreInfo.Title(more, Loc.T("materials.make"), Loc.F("materials.make.tip", Prices.Word, Math.Round(100 * BuyVsCraft.SureMargin),
                    M.Req.Materials.Any(m => m.Key == "thermo") ? Loc.T("materials.make.thermo") : ""));
                // Text columns as wide as their longest entry, so the whole line fits on one row and lines up as a table.
                int W(IEnumerable<string> texts) => texts.Select(t => (int)Math.Ceiling(Theme.BodyFont.MeasureString(t).Width)).DefaultIfEmpty(0).Max() + 6;
                var makeCols = new MakeCols
                {
                    Name = W(picks.Select(p => p.Mat.Name)),
                    Way = W(new[] { Loc.T("materials.way.forgeMaybe"), Loc.T("materials.way.vendor"), Loc.T("materials.way.buy") }),
                    Vs = W(picks.Select(VsText)),
                    Gift = W(picks.Where(p => p.GiftQty > 0).Select(GiftText)),
                };
                foreach (var p in picks) MakeRow(more, p, makeCols);
            }
            if (spare == "" && picks.Count == 0) more.Dispose();
        }

        /// <summary>Pixel widths of the text columns of the Buy or make lines.</summary>
        private sealed class MakeCols { public int Name, Way, Vs, Gift; }
        /// <summary>Width of each coin cell in a Buy or make line.</summary>
        private const int MakeCoinW = 76;

        // "Forge?" marks a promotion that gains under BuyVsCraft.SureMargin on average: a suggestion, buying is the safe way.
        private static string MakeWay(BuyVsCraft.Pick p) => p.How == "forge from T5" ? (p.Suggest ? Loc.T("materials.way.forgeMaybe") : Loc.T("materials.way.forge")) : Loc.T("materials.way.vendor");
        private static string VsText(BuyVsCraft.Pick p) => Loc.F("materials.vs", p.MakeIt ? Loc.T("materials.way.buy").ToLowerInvariant() : MakeWay(p).ToLowerInvariant());
        private static string GiftText(BuyVsCraft.Pick p) => Loc.F("materials.gift", p.Gift, p.GiftQty);

        /// <summary>One Buy or make line: name, the cheaper way and its price, the other way, and the saving per gift, all in coins.</summary>
        private static void MakeRow(Container card, BuyVsCraft.Pick p, MakeCols cols)
        {
            var row = MoreInfo.Row(card);
            row.ControlPadding = new Vector2(8, 0);
            void Text(string t, Color c, int width) =>
                new Blish_HUD.Controls.Label { Parent = row, Text = t, Width = width, Height = 20, Font = Theme.BodyFont, TextColor = c, VerticalAlignment = Blish_HUD.Controls.VerticalAlignment.Middle };
            Text(p.Mat.Name, Theme.Head, cols.Name);
            Text(p.MakeIt ? MakeWay(p) : Loc.T("materials.way.buy"), Theme.Good, cols.Way);
            Ui.CoinCell(row, MakeCoinW, (long)Math.Round(p.MakeIt ? p.Make : p.Buy));
            Text(VsText(p), Theme.Muted, cols.Vs);
            Ui.CoinCell(row, MakeCoinW, (long)Math.Round(p.MakeIt ? p.Buy : p.Make));
            if (p.GiftQty <= 0) return;
            Text(GiftText(p), Theme.Info, cols.Gift);
            Ui.CoinCell(row, MakeCoinW + 10, (long)Math.Round(p.GiftSaving));
        }

        /// <summary>Adds a plain text piece to the summary line.</summary>
        private void Piece(string text) => Ui.SummaryLabel(_summary, text);

        /// <summary>Disposes the tab's controls.</summary>
        public void Dispose() => _root.Dispose();
    }
}
