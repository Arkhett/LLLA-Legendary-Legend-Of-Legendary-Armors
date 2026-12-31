// Pieces tab: one card per armor piece with its progress and the Farm first / only / Omit ticks.
// Drawn from the TrackerModel by the main window part of the module.
using System;
using System.Collections.Generic;
using System.Linq;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using LLLA.Core;

namespace LLLA.UI
{
    /// <summary>
    /// The Pieces tab: one card per armor piece in craft order (status pill, % bar, gold still to buy with coin icons).
    /// "Parts" expands a card into its part list, with Buy / Farm / Farm (time-gated) filters on top. Materials go first to the piece ticked "Farm first", then to the rest in craft order.
    /// With the "Farm a single piece" setting, a "Farm only this piece" tick replaces it and makes every tab count that piece alone.
    /// "Omit this piece" leaves a piece out of every tab's numbers (Guides excepted).
    /// A set whose pieces are picked has one card per wanted copy of an item ("Rune 1", "Rune 2"), made ones kept, and no Omit tick.
    /// </summary>
    internal sealed partial class PiecesView
    {
        private static int FirstW => Ui.FitCheckW(Loc.T("pieces.first"), 110);
        private static int OnlyW => Ui.FitCheckW(Loc.T("pieces.only"), 165);
        private static int OmitW => Ui.FitCheckW(Loc.T("pieces.omit"), 140);
        private static int PartsW => Math.Max(Ui.FitW(Loc.T("pieces.parts"), 90), Ui.FitW(Loc.T("pieces.hide"), 90));
        private readonly FlowPanel _root;
        private readonly FlowPanel _summary;
        private readonly FlowPanel _list;
        private readonly int _w;
        private readonly HashSet<string> _expanded = new HashSet<string>();
        /// <summary>Called with the ticked slot, or "" when the tick is removed; the owner stores it and shows the model again.</summary>
        private readonly Action<string> _onFirst;
        /// <summary>Same for the "Farm only this piece" tick, shown only with the "Farm a single piece" setting.</summary>
        private readonly Action<string> _onOnly;
        /// <summary>Called with the slot and the new "Omit this piece" state.</summary>
        private readonly Action<string, bool> _onOmit;
        private TrackerModel _model;
        /// <summary>The sets on the tab: the shown one, or all tracked ones ("Unify all tracked legendary tabs").</summary>
        private List<TrackerModel> _models = new List<TrackerModel>();
        private bool _all;

        /// <summary>Builds the tab in <paramref name="parent"/>; the callbacks receive the "Farm first", "Farm only this piece" and "Omit this piece" changes.</summary>
        public PiecesView(Container parent, Action<string> onFirst, Action<string> onOnly, Action<string, bool> onOmit)
        {
            _onFirst = onFirst;
            _onOnly = onOnly;
            _onOmit = onOmit;
            _root = TabShell.Create(parent, 40, 6, out _w, out _summary, out _list);
            Corner = TabShell.Corner(parent);
            var shop = new StandardButton
            {
                Parent = Corner, Text = Loc.T("shopping.title"), Width = TabShell.CornerBtnW,
                BasicTooltipText = Loc.T("pieces.shop.tip"),
            };
            shop.Click += (s, e) => OpenShop();
        }

        /// <summary>Opens the "Shopping list" window; the Materials tab does it too while this tab is hidden.</summary>
        public void OpenShop() { if (_model != null) _shop.Show(_models); }

        /// <summary>The top-right button row ("Shopping list" first, rightmost).</summary>
        public FlowPanel Corner { get; }

        // The "Shopping list" window; follows the shown models.
        private readonly ShoppingWindow _shop = new ShoppingWindow();

        /// <summary>Stores <paramref name="model"/> and draws the cards.</summary>
        public void Show(TrackerModel model) => Show(model, new List<TrackerModel> { model }, false);

        /// <summary>Draws the cards of all tracked sets, one section each; <paramref name="model"/> is the first set's.</summary>
        public void ShowAll(TrackerModel model) => Show(model, model.All.ToList(), true);

        private void Show(TrackerModel model, List<TrackerModel> models, bool all)
        {
            _model = model;
            _models = models;
            _all = all;
            Redraw();
            _shop.Refresh(models);
        }

        /// <summary>What an open card, its filter and its sort are kept under: slots repeat across sets.</summary>
        private static string KeyOf(TrackerModel M, string slot) => M.Key + "|" + slot;

        // Expanding rebuilds the list (no Visible toggling, so the flow layout stays right).
        private void Redraw() { using (SetSwap.Look(_model)) DrawInLook(); }

        // Redraw's body, in the shown armor's look.
        private void DrawInLook()
        {
            if (_model == null) return;
            _summary.ClearChildren();
            ScrollHold.Clear(_list);
            if (_all)
            {
                SumAll();
                foreach (var M in _models)
                {
                    SetTags.Band(_list, _w, M);
                    using (SetTags.Guides(new[] { M })) DrawCards(M, Views.Pieces(M).OrderBy(p => p.Piece.Order).ToList());
                }
            }
            else
            {
                var pieces = Views.Pieces(_model).OrderBy(p => p.Piece.Order).ToList();
                SumOne(_model, pieces);
                DrawCards(_model, pieces);
            }
            DrawMore();
        }

        // The summary of all sets: pieces crafted and gold left, added up.
        private void SumAll()
        {
            int crafted = 0, counted = 0;
            double gold = 0;
            foreach (var M in _models)
            {
                var pieces = Views.Pieces(M).Where(p => !p.Omitted).ToList();
                crafted += pieces.Count(p => p.Crafted);
                counted += pieces.Count;
                gold += (double)pieces.Where(p => M.OnlyPiece == null || p.Piece.Slot == M.OnlyPiece).Sum(p => p.LeftGold);
            }
            new Badge(Loc.F("pieces.crafted", crafted, counted, ""), crafted == counted ? Theme.Good : Theme.Warn) { Parent = _summary };
            Ui.SummaryLabel(_summary, Loc.T("pieces.goldLeft"));
            Ui.Coins(_summary, (long)(gold * 10000), big: true);
        }

        private void SumOne(TrackerModel M, List<PieceRow> pieces)
        {
            var counted = pieces.Where(p => !p.Omitted).ToList();
            var crafted = counted.Count(p => p.Crafted);
            var omitted = pieces.Count - counted.Count;
            var pick = M.Req.Set.PickPieces;
            new Badge(Loc.F("pieces.crafted", crafted, counted.Count, omitted > 0 && !pick ? Loc.F("pieces.omitted", omitted) : ""), crafted == counted.Count ? Theme.Good : Theme.Warn) { Parent = _summary };
            var only = pieces.FirstOrDefault(p => p.Piece.Slot == M.OnlyPiece);
            Ui.SummaryLabel(_summary, only != null ? Loc.F("pieces.goldLeft.slot", Words.Slot(only.Piece.Slot)) : Loc.T("pieces.goldLeft"));
            Ui.Coins(_summary, (long)((only != null ? only.LeftGold : counted.Sum(p => p.LeftGold)) * 10000), big: true);
            var first = M.SinglePiece ? null : pieces.FirstOrDefault(p => p.Piece.Slot == M.FirstPiece && !p.Crafted);
            var how = M.Place > 0 ? (pick ? Loc.T("pieces.how.second.pick") : Loc.T("pieces.how.second"))
                : pick && M.NothingToCraft ? (counted.Count == 0 ? Loc.T("pieces.how.pick") : Loc.T("pieces.how.done"))
                : only != null ? Loc.F("pieces.how.only", Words.Slot(only.Piece.Slot))
                : M.SinglePiece ? Loc.T("pieces.how.single")
                : first != null ? Loc.F("pieces.how.first", Words.Slot(first.Piece.Slot))
                : Loc.T("pieces.how.order");
            Ui.Cell(_summary, _w - TabShell.CornerW, how.TrimStart(), Theme.Muted).Font = Theme.SmallFont;
        }

        // The cards of one set.
        private void DrawCards(TrackerModel M, List<PieceRow> pieces)
        {
            var pick = M.Req.Set.PickPieces;
            // "Farm a single piece" swaps the Farm first column for the Farm only this piece one.
            var tickW = M.SinglePiece ? OnlyW : FirstW;
            // name, status, bar, gold, farm (the rest): slot names are short, so the bar text and the coins get the room
            var cols = Ui.Columns(_w - 16 - ItemUi.IconSize - PartsW - tickW - (pick ? 0 : OmitW + Ui.ColGap) - 2 * Ui.ColGap, 18, 16, 28, 20);
            // A set whose pieces are picked shows only the picked items (Settings has the list), one card per copy, the made ones included.
            if (pick)
                foreach (var c in Views.Copies(pieces))
                    foreach (var p in c.Cards()) DrawCard(M, p, c.Title(p), Names.Item(p.Piece.ItemId, p.Piece.Name), cols, tickW);
            else foreach (var p in pieces) DrawCard(M, p, Words.Slot(p.Piece.Slot), Words.PieceType(p.Piece.Type), cols, tickW);
        }

        /// <summary>The card of one piece or one copy of an item, <paramref name="title"/> with its tooltip on it: state, progress, gold and parts left.</summary>
        private void DrawCard(TrackerModel M, PieceRow p, string title, string tip, int[] cols, int tickW)
        {
            var pick = M.Req.Set.PickPieces;
            var color = p.Crafted ? Theme.Good : (p.Omitted ? Theme.Muted : (p.Pct >= 1 ? Theme.Info : Theme.Warn));
            var card = new Card
            {
                Parent = _list, Width = _w, HeightSizingMode = SizingMode.AutoSize, Background = Theme.Card, Stripe = color,
                FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 4), OuterControlPadding = new Vector2(10, 8),
            };
            var head = Ui.Row(card, _w - 20);
            ItemUi.PieceIcon(head, M, p.Piece);
            var name = Ui.Cell(head, cols[0], title, Theme.TitleC, tip, big: true);
            name.Font = Theme.SectionFont;
            name.ShowShadow = true;
            // The ticks are settings of the first set: the other sets' cards keep the room empty.
            if (M.Place > 0) Ui.Spacer(head, pick ? tickW : tickW + Ui.ColGap + OmitW);
            else
            {
                if (M.SinglePiece) AddOnly(head, p, p.Piece.Slot == M.OnlyPiece);
                else AddFirst(head, p, p.Piece.Slot == M.FirstPiece);
                // picked items are left out in Settings, so their cards get no Omit tick
                if (!pick) AddOmit(head, p);
            }
            var st = new FlowPanel { Parent = head, Width = cols[1], HeightSizingMode = SizingMode.AutoSize };
            new Badge(p.StatusLabel, color) { Parent = st };
            Ui.Bar(head, cols[2] - 10, p.Pct, color, p.Parts.Count == 0 ? Text.P(p.Pct) : Loc.F("pieces.progress", Text.P(p.Pct),p.PartsDone, p.Lines.Count));
            if (p.Crafted || p.Omitted) Ui.Cell(head, cols[3], "", Theme.Muted);
            else Ui.CoinCell(head, cols[3], (long)(p.LeftGold * 10000)).BasicTooltipText = Ui.Tip(Loc.F("pieces.goldTip", Prices.Word, Ui.Gold(p.FullGold)));
            Ui.Cell(head, cols[4], p.Crafted || p.Omitted || p.FarmLeft == 0 ? "" : Loc.F("pieces.farmLeft", p.FarmLeft), Theme.Muted);
            var key = KeyOf(M, p.Piece.Slot);
            var open = _expanded.Contains(key);
            var b = new StandardButton { Parent = head, Text = open ? Loc.T("pieces.hide") : Loc.T("pieces.parts"), Width = PartsW };
            b.Click += (s, e) => { if (!_expanded.Remove(key)) _expanded.Add(key); Redraw(); };
            if (open) AddParts(card, M, p);
        }

        // The extra lines under the cards: map currencies once, the tiers and variants of each set.
        private void DrawMore()
        {
            var more = MoreInfo.Attach(_list, _w);
            var only = _all || _model.OnlyPiece == null ? null : _model.Req.Pieces.FirstOrDefault(p => p.Slot == _model.OnlyPiece);
            var mapLine = MapCurrency.Line(_all ? Unified.Mats(_models).Select(u => u.Row).ToList() : _model.Mats, _all ? null : _model);
            if (mapLine != "")
            {
                MoreInfo.Title(more, Loc.T("pieces.map"));
                MoreInfo.Lines(more, mapLine, Theme.Text,
                    Loc.F("pieces.map.tip", only != null ? Loc.F("pieces.map.the", Words.Slot(only.Slot)) : Loc.T("pieces.map.every")));
            }
            foreach (var M in _models)
            {
                var of = _all ? " - " + SetTags.Name(M) : "";
                if (M.ShowSuffused && M.Req?.Set.Has("suffused") == true)
                {
                    MoreInfo.Title(more, Loc.T("pieces.tier2") + of, Loc.T("pieces.tier2.tip"));
                    MoreInfo.Lines(more, Suffused.Line(M.T2, Views.Pieces(M).Count(p => p.Crafted && !p.Omitted)), M.T2.Unlocked ? Theme.Info : Theme.Muted);
                    MoreInfo.Lines(more, Suffused.SlumberingLine(M.T2), M.T2.SlumberingCount == Suffused.PiecesPerWeight ? Theme.Good : Theme.Muted,
                            Loc.T("pieces.slumbering.tip"));
                }
                if (M.ShowSuffused && M.Variants.Count > 0)
                {
                    MoreInfo.Title(more, Loc.T("pieces.variants") + of, Loc.T("pieces.variants.tip"));
                    foreach (var v in M.Variants)
                    {
                        MoreInfo.Lines(more, Variants.Line(v), v.Count == Suffused.PiecesPerWeight ? Theme.Good : Theme.Info, v.Def.How);
                        var extra = Variants.ExtraLine(v);
                        if (extra != "") MoreInfo.Lines(more, extra, v.ExtraHave == true ? Theme.Good : Theme.Muted);
                    }
                }
            }
            if (more.Children.Count == 0) more.Dispose();
        }

        /// <summary>"Farm first" tick: one piece at most; ticking another moves it, unticking goes back to craft order. Crafted pieces get none.</summary>
        private void AddFirst(Container head, PieceRow p, bool on)
        {
            var cell = new Panel { Parent = head, Width = FirstW, Height = 24 };
            if (p.Crafted || p.Omitted) return;
            var slot = p.Piece.Slot;
            var box = new Checkbox
            {
                Parent = cell, Text = Loc.T("pieces.first"), Checked = on, Top = 3, Left = 16, // a little off the piece name
                BasicTooltipText = Ui.Tip(Loc.T("pieces.first.tip")),
            };
            box.CheckedChanged += (s, e) => _onFirst(e.Checked ? slot : "");
        }

        /// <summary>
        /// "Farm only this piece" tick: one piece at most; every tab and the HUD strip then count it alone. Crafted pieces get none;
        /// an omitted piece gets one too, and ticking it puts the piece back in.
        /// </summary>
        private void AddOnly(Container head, PieceRow p, bool on)
        {
            var cell = new Panel { Parent = head, Width = OnlyW, Height = 24 };
            if (!OmitList.HasOnlyTick(p)) return;
            var slot = p.Piece.Slot;
            var box = new Checkbox
            {
                Parent = cell, Text = Loc.T("pieces.only"), Checked = on, Top = 3,
                BasicTooltipText = Ui.Tip(Loc.T("pieces.only.tip")),
            };
            box.CheckedChanged += (s, e) => _onOnly(e.Checked ? slot : "");
        }

        /// <summary>"Omit this piece" tick: the piece leaves every tab's numbers (materials, timegates, Today, collections, history, HUD strip); Guides stay. Crafted pieces get none.</summary>
        private void AddOmit(Container head, PieceRow p)
        {
            var cell = new Panel { Parent = head, Width = OmitW, Height = 24 };
            if (p.Crafted) return;
            var slot = p.Piece.Slot;
            var box = new Checkbox
            {
                Parent = cell, Text = Loc.T("pieces.omit"), Checked = p.Omitted, Top = 3,
                BasicTooltipText = Ui.Tip(Loc.T("pieces.omit.tip")),
            };
            box.CheckedChanged += (s, e) => _onOmit(slot, e.Checked);
        }

        /// <summary>The filter picked in each open piece (set and slot -> group); none shows every part.</summary>
        private readonly Dictionary<string, string> _filter = new Dictionary<string, string>();

        /// <summary>Each piece's own Sort button state.</summary>
        private readonly Dictionary<string, SortMode> _sorts = new Dictionary<string, SortMode>();

        /// <summary>Disposes the tab's controls and the shopping list window.</summary>
        public void Dispose()
        {
            _shop.Dispose();
            Corner.Dispose();
            _root.Dispose();
        }
    }
}
