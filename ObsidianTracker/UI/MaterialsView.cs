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
            new Badge(mats.Count(m => m.Left > 0) + " of " + mats.Count + " still needed", Theme.Warn) { Parent = _summary };
            Piece("To buy the rest:");
            Ui.Coins(_summary, (long)(goldLeft * 10000), big: true);
            Piece("   Wallet:");
            Ui.Coins(_summary, walletCopper, big: true);
            if (goldLeft > 0)
            {
                if (wallet >= goldLeft) new Badge("you can buy it all now", Theme.Good) { Parent = _summary };
                else
                {
                    new Badge("short by", Theme.Bad) { Parent = _summary };
                    Ui.Coins(_summary, (long)((goldLeft - wallet) * 10000), big: true);
                }
            }

            _list.ClearChildren();
            // icon | Material | Have / need | Left | Pending | Buy order / sell (each) | Gold to finish | Group + TP Wiki Guide
            // The Group pill and the buttons share one cell with a thin gap; the pill gets the width of the longest group name so it is never cut.
            ItemUi.TailWidths(out var groupW, out var tailW);
            var cols = Ui.Columns(_w - 16 - ItemUi.IconCellW - tailW - 2 * Ui.ColGap, 25, 19, 9, 9, 23);
            TableHead.Add(_list, _w, cols, new[] { "Material", "Have / need", "Left", "Pending", "Buy order / sell (each)", "Gold to finish" }, tailW, "Group");
            foreach (var m in mats)
            {
                var done = m.Left <= 0;
                var row = Ui.RowCard(_list, _w, Theme.Group(m.Def.Group));
                ItemUi.Icon(row, M, m);
                ItemUi.Name(row, cols[0], M, m);
                Ui.Bar(row, cols[1] - 10, m.Pct, done ? Theme.Good : Theme.Group(m.Def.Group), Ui.Count(m.Have, m.Need));
                Ui.Cell(row, cols[2], done ? "done" : m.Left.ToString("N0"), done ? Theme.Good : Theme.TitleC);
                var pend = Ui.Cell(row, cols[3], m.Pending > 0 ? "+" + m.Pending.ToString("N0") : "-", m.Pending > 0 ? Theme.Info : Theme.Muted);
                if (m.Pending > 0) pend.BasicTooltipText = Ui.Tip("Inside unopened containers you hold:\n" + Containers.Describe(M.Acc, m.Key));
                if (m.Tradable)
                {
                    var prices = Ui.CoinCell(row, cols[4], m.Buy);
                    Ui.Cell(prices, 10, "/", Theme.Muted).Width = 8;
                    Ui.Coins(prices, m.Sell);
                    var series = M.State == null ? new List<long>() : PriceHistory.Series(M.State.Prices, m.Key);
                    Ui.Spark(prices, series, PriceHistory.Cheap(series) ? Theme.Good : Theme.Muted, PriceHistory.Tip(series));
                }
                else Ui.Cell(row, cols[4], "not tradable", Theme.Muted);
                if (m.GoldLeft > 0) Ui.CoinCell(row, cols[5], (long)(m.GoldLeft * 10000));
                else Ui.Cell(row, cols[5], "-", Theme.Muted);
                ItemUi.GroupTail(row, groupW, tailW, m);
            }

            var more = MoreInfo.Attach(_list, _w);
            var spare = Surplus.Line(M.Mats);
            if (spare != "")
            {
                MoreInfo.Title(more, "Spare materials", "Held beyond what the remaining pieces need, unopened containers counted. "
                    + "Sell value at buy-order prices (before the 15% trading post fee).");
                MoreInfo.Lines(more, spare, Theme.Info);
            }
            var picks = BuyVsCraft.Picks(M.Mats, M.Req);
            if (picks.Count > 0)
            {
                MoreInfo.Title(more, "Buy or make", "Price of one, at " + Prices.Word + " prices; the cheaper way comes first, in green. T6 Mystic Forge promotion: "
                    + "50 T5 + 1 T6 + 5 Crystalline Dust + 5 Philosopher's Stone gives 6.91 T6 on average (5-12; stones from Spirit Shards, priced at the Settings value, 0 by default). "
                    + "Forge? means a gain under " + Math.Round(100 * BuyVsCraft.SureMargin) + "%: random yields can undo it, so buying stays the plan. "
                    + "Forge savings are averages with every input at its trading post price, your own included: less gold spent can still use up more value in materials. "
                    + (M.Req.Materials.Any(m => m.Key == "thermo") ? "Thermocatalytic Reagent: master craftsmen sell 10 for 14s 96c. " : "")
                    + "The last column is what the cheaper way saves on the gift that takes it.");
                // Text columns as wide as their longest entry, so the whole line fits on one row and lines up as a table.
                int W(IEnumerable<string> texts) => texts.Select(t => (int)Math.Ceiling(Theme.BodyFont.MeasureString(t).Width)).DefaultIfEmpty(0).Max() + 6;
                var makeCols = new MakeCols
                {
                    Name = W(picks.Select(p => p.Mat.Name)),
                    Way = W(new[] { "Forge?", "Vendor", "Buy" }),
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
        private static string MakeWay(BuyVsCraft.Pick p) => p.How == "forge from T5" ? (p.Suggest ? "Forge?" : "Forge") : "Vendor";
        private static string VsText(BuyVsCraft.Pick p) => "vs " + (p.MakeIt ? "buy" : MakeWay(p).ToLowerInvariant());
        private static string GiftText(BuyVsCraft.Pick p) => p.Gift + " (" + p.GiftQty + ") saves";

        /// <summary>One Buy or make line: name, the cheaper way and its price, the other way, and the saving per gift, all in coins.</summary>
        private static void MakeRow(Container card, BuyVsCraft.Pick p, MakeCols cols)
        {
            var row = MoreInfo.Row(card);
            row.ControlPadding = new Vector2(8, 0);
            void Text(string t, Color c, int width) =>
                new Blish_HUD.Controls.Label { Parent = row, Text = t, Width = width, Height = 20, Font = Theme.BodyFont, TextColor = c, VerticalAlignment = Blish_HUD.Controls.VerticalAlignment.Middle };
            Text(p.Mat.Name, Theme.Head, cols.Name);
            Text(p.MakeIt ? MakeWay(p) : "Buy", Theme.Good, cols.Way);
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
