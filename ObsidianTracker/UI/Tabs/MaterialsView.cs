// Materials tab: every material with have / need, trading post prices and gold to finish, filtered by group.
// Drawn from the TrackerModel by the main window part of the module; the History tab uses the same group filters.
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
    /// Each group has its own colour (stripe on the row, pill, progress bar); money shows with coin icons.
    /// </summary>
    internal sealed class MaterialsView
    {
        private readonly FlowPanel _root;
        private readonly FlowPanel _summary;
        private readonly FlowPanel _list;
        private readonly List<(StandardButton Button, string Group)> _filters = new List<(StandardButton, string)>();
        private readonly int _w;
        private string _group = MatGroup.All;
        private TrackerModel _model;
        // The sets the list covers: the shown one, or all of them with "Unify all tracked legendary tabs".
        private List<TrackerModel> _models = new List<TrackerModel>();
        private readonly SortMode _sort = new SortMode { WithPrice = true };
        private readonly FlowPanel _sortBar;
        private Panel _sortButton;
        // Made once, so a redraw keeps its text and focus.
        private readonly TextBox _query;
        // Opens the "Shopping list" window from the picked item's line.
        private readonly Action _openShop;

        /// <summary>Builds the tab in <paramref name="parent"/>: group filter bar with the price switch, search box and sort button, then the list. <paramref name="openShop"/> opens the shopping list.</summary>
        public MaterialsView(Container parent, Action openShop)
        {
            _openShop = openShop;
            _root = TabShell.Root(parent, out _w);
            _sortBar = GroupBar.Create(_root, _w, MatGroup.Filters, () => _group, g => { _group = g; Redraw(); }, false, (b, g) => _filters.Add((b, g)));
            // The room the buttons leave: translated group names make them wider.
            var room = _w - _filters.Sum(f => f.Button.Width + 6) - SortButton.W - 6;
            _query = new TextBox { Parent = _sortBar, Width = Math.Max(100, Math.Min(220, room)), PlaceholderText = Loc.T("materials.search"), BasicTooltipText = Ui.Tip(Loc.T("materials.search.tip")) };
            _query.TextChanged += (s, e) => Redraw();
            TabShell.Body(_root, _w, 84, Theme.RowGap, out _summary, out _list);
        }

        /// <summary>Stores <paramref name="model"/> and redraws the list.</summary>
        public void Show(TrackerModel model) => Show(model, new List<TrackerModel> { model });

        /// <summary>One list for every tracked set, from the first one's <paramref name="model"/>: a material several need is one row.</summary>
        public void ShowAll(TrackerModel model) => Show(model, model.All.ToList());

        private void Show(TrackerModel model, List<TrackerModel> models)
        {
            _model = model;
            _models = models;
            Redraw();
        }

        // "Sort: Current price" value of a row, from the price history of the set whose prices the row shows; null when not tradable.
        private static double? PriceDeviation(TrackerModel owner, MaterialRow m) =>
            !m.Tradable || owner?.State == null ? null : PriceHistory.Deviation(PriceHistory.Series(owner.State.Prices, m.Key));

        /// <summary>Redraws the filter state, the summary badges and the material rows for the current group and sort.</summary>
        private void Redraw() { using (SetSwap.Look(_model)) DrawInLook(); }

        // Redraw's body, in the shown armor's look.
        private void DrawInLook()
        {
            // The Buy button stays clickable (its second click switches the price) and shows brackets while it filters.
            foreach (var (b, g) in _filters)
                if (g == MatGroup.Buy) b.Text = PriceSwitch.BuyText(_group == g);
                else b.Enabled = g != _group;
            _sortButton?.Dispose();
            _sortButton = SortButton.Add(_sortBar, _sort, Redraw);
            if (_model == null) return;
            var M = _model;

            var unified = _models.Count > 1;
            var units = Unified.Mats(_models);
            var shown = unified ? units.Select(u => u.Row).ToList() : M.Mats.Where(m => M.Shows(m.Key)).ToList();
            var mats = _sort.Apply(units.Where(u => MatGroup.Shows(_group, u.Row.Def.Group) && u.Row.Matches(_query.Text)).OrderBy(u => u.Row.Left <= 0 ? 1 : 0),
                                   u => u.Row.Pct, u => u.Row.GoldLeft, u => u.Row.Name, u => PriceDeviation(unified ? u.First : M, u.Row));
            var goldLeft = mats.Sum(u => u.Row.GoldLeft);             // in gold, not copper
            var walletCopper = M.Acc.Wallet.Get(1);
            var wallet = Text.Gold(walletCopper);

            // Summary: open count, cost to buy the rest, wallet, then a can-buy-all badge or the shortfall. Example: "12 of 40 still needed · to buy: [coins] · wallet: [coins] · buy it all now / short by [coins]"
            _summary.ClearChildren();
            new Badge(Loc.F("materials.stillNeeded", mats.Count(u => u.Row.Left > 0), mats.Count), Theme.Warn) { Parent = _summary };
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

            ScrollHold.Clear(_list);
            if (M.PiecesHidden) PickedLine(M);
            // icon | Material | Have / need | Left | Pending | Buy order or Instant buy (each) | Gold to finish | Group + TP Wiki Guide
            // The Group pill and the buttons share one cell with a thin gap; the pill gets the width of the longest group name so it is never cut.
            ItemUi.TailWidths(out var groupW, out var tailW);
            var cols = Ui.Columns(_w - 16 - ItemUi.IconCellW - tailW - 2 * Ui.ColGap, 25, 19, 9, 9, 23);
            TableHead.Add(_list, _w, cols, new[] { Loc.T("materials.col.material"), Loc.T("materials.col.have"), Loc.T("materials.col.left"), Loc.T("materials.col.pending"), Prices.Instant ? Loc.T("materials.col.price.instant") : Loc.T("materials.col.price.order"), Loc.T("materials.col.gold") }, tailW, Loc.T("table.group"));
            if (mats.Count == 0) Ui.Cell(_list, _w, _models.All(x => x.NothingToCraft) && string.IsNullOrEmpty(_query.Text) ? M.NothingText : Loc.T("materials.search.none"), Theme.Muted);
            foreach (var u in mats)
            {
                var m = u.Row;
                var done = m.Left <= 0;
                var row = Ui.RowCard(_list, _w, Theme.Group(m.Def.Group));
                // A joined row goes with the first set that has it: its prices and keys are that set's.
                var owner = unified ? u.First : M;
                ItemUi.Icon(row, owner, m);
                if (unified)
                {
                    SetTags.Tint(row, u.Of);
                    var cell = SetTags.Cell(row, cols[0]);
                    ItemUi.Name(cell, cols[0], owner, m);
                    SetTags.Add(cell, cols[0], u.Of, i => Ui.Count(u.Parts[i].Got, u.Parts[i].Full));
                }
                else ItemUi.Name(row, cols[0], M, m);
                Ui.Bar(row, cols[1] - 10, m.Pct, done ? Theme.Good : Theme.Group(m.Def.Group), Ui.Count(m.Got, m.Full));
                Ui.Cell(row, cols[2], done ? Loc.T("materials.done") : Text.N(m.Left), done ? Theme.Good : Theme.TitleC);
                var waiting = new[] { m.Pending > 0 ? "+" + Text.N(m.Pending) : "",m.OrderText }.Where(s => s != "").ToList();
                var pend = Ui.Cell(row, cols[3], waiting.Count > 0 ? string.Join("\n", waiting) : "-", waiting.Count > 0 ? Theme.Info : Theme.Muted);
                var why = new List<string>();
                if (m.Pending > 0) why.Add(Loc.T("materials.pending.tip") + "\n" + Containers.Describe(M.Acc, m.Key, m.Def.Plus));
                if (m.OrderText != "") why.Add(Loc.T("orders.tip") + "\n" + m.OrderText);
                if (why.Count > 0) pend.BasicTooltipText = Ui.Tip(string.Join("\n", why));
                if (m.Tradable)
                {
                    // The price the Buy filter picks, with the price chart pinned to the cell's right edge so it never wraps below.
                    var price = new Panel { Parent = row, Width = cols[4], HeightSizingMode = SizingMode.AutoSize };
                    Ui.Coins(price, m.Buy);
                    var series = owner.State == null ? new List<long>() : PriceHistory.Series(owner.State.Prices, m.Key);
                    var spark = Ui.Spark(price, series, PriceHistory.Cheap(series) ? Theme.Good : Theme.Muted, PriceHistory.Tip(series));
                    if (spark != null) spark.Left = price.Width - spark.Width;
                }
                else Ui.Cell(row, cols[4], Loc.T("materials.notTradable"), Theme.Muted);
                if (m.GoldLeft > 0) Ui.CoinCell(row, cols[5], (long)(m.GoldLeft * 10000));
                else Ui.Cell(row, cols[5], "-", Theme.Muted);
                using (unified ? SetTags.Guides(u.Of) : null) ItemUi.GroupTail(row, groupW, tailW, m);
            }

            var more = MoreInfo.Attach(_list, _w);
            var spare = Surplus.Line(shown, of: unified ? null : M);
            if (spare != "")
            {
                MoreInfo.Title(more, Loc.T("materials.spare"), Loc.T("materials.spare.tip"));
                MoreInfo.Lines(more, spare, Theme.Info);
            }
            var picks = unified ? Unified.Picks(_models) : BuyVsCraft.Picks(shown, M.Req);
            if (picks.Count > 0)
            {
                MoreInfo.Title(more, Loc.T("materials.make"), Loc.F("materials.make.tip", Prices.Word, Math.Round(100 * BuyVsCraft.SureMargin),
                    _models.Where(x => unified || x == M).Any(x => x.Shows("thermo") && x.Req.Materials.Any(m => m.Key == "thermo")) ? Loc.T("materials.make.thermo") : ""));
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

        /// <summary>With the Pieces tab hidden, the one picked item on top: icon, name, copies made of those wanted, progress, gold still to buy and the "Shopping list" button.</summary>
        private void PickedLine(TrackerModel M)
        {
            var c = Views.Copies(Views.Pieces(M)).FirstOrDefault(x => x.Copies.Any(p => !p.Omitted));
            if (c == null) return;
            var done = c.Want == c.Have;
            var row = Ui.RowCard(_list, _w, done ? Theme.Good : Theme.Accent);
            row.Background = Theme.Card;
            var shopW = Ui.FitW(Loc.T("shopping.title"), TabShell.CornerBtnW);
            var cols = Ui.Columns(_w - 16 - ItemUi.IconSize - shopW - 2 * Ui.ColGap, 40, 12, 26);
            ItemUi.PieceIcon(row, M, c.Next.Piece);
            Ui.Cell(row, cols[0], Names.Item(c.Next.Piece.ItemId, c.Next.Piece.Name ?? Words.Slot(c.Group)), Theme.TitleC, big: true).ShowShadow = true;
            var made = new FlowPanel { Parent = row, Width = cols[1], HeightSizingMode = SizingMode.AutoSize };
            new Badge(Loc.F("pieces.copies", c.Have, c.Want), done ? Theme.Good : Theme.Warn) { Parent = made };
            Ui.Bar(row, cols[2] - 10, c.Pct, done ? Theme.Good : Theme.Warn, Text.P(c.Pct));
            if (done) Ui.Cell(row, cols[3], "", Theme.Muted);
            else Ui.CoinCell(row, cols[3], (long)(c.LeftGold * 10000)).BasicTooltipText = Ui.Tip(Loc.T("pieces.goldLeft"));
            var shop = new StandardButton { Parent = row, Text = Loc.T("shopping.title"), Width = shopW, BasicTooltipText = Loc.T("pieces.shop.tip") };
            shop.Click += (s, e) => _openShop();
        }

        /// <summary>Pixel widths of the text columns of the Buy or make lines.</summary>
        private sealed class MakeCols { public int Name, Way, Vs, Gift; }
        /// <summary>Width of each coin cell in a Buy or make line.</summary>
        private const int MakeCoinW = 76;

        // "Forge?" marks a promotion that gains under BuyVsCraft.SureMargin on average: a suggestion, buying is the safe way.
        private static string MakeWay(BuyVsCraft.Pick p) => p.How == "forge from T5" ? (p.Suggest ? Loc.T("materials.way.forgeMaybe") : Loc.T("materials.way.forge")) : Loc.T("materials.way.vendor");
        private static string VsText(BuyVsCraft.Pick p) => Loc.F("materials.vs", Loc.Lower(p.MakeIt ? Loc.T("materials.way.buy") : MakeWay(p)));
        private static string GiftText(BuyVsCraft.Pick p) => Loc.F("materials.gift", Names.Of(p.Gift), p.GiftQty);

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
