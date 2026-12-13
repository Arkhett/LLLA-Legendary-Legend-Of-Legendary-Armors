// Pieces tab: one card per armor piece with its progress, the Farm first / only / Omit ticks and an expandable part list.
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
    /// </summary>
    internal sealed class PiecesView
    {
        private const int FirstW = 110, OnlyW = 165, OmitW = 140;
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

        /// <summary>Builds the tab in <paramref name="parent"/>; the callbacks receive the "Farm first", "Farm only this piece" and "Omit this piece" tick changes.</summary>
        public PiecesView(Container parent, Action<string> onFirst, Action<string> onOnly, Action<string, bool> onOmit)
        {
            _onFirst = onFirst;
            _onOnly = onOnly;
            _onOmit = onOmit;
            _root = TabShell.Create(parent, 40, 6, out _w, out _summary, out _list);
            Corner = TabShell.Corner(parent);
            var shop = new StandardButton
            {
                Parent = Corner, Text = "Shopping list", Width = TabShell.CornerBtnW,
                BasicTooltipText = "Every material the pieces still need that the trading post sells: how many, the price of one and the gold for all.",
            };
            shop.Click += (s, e) => { if (_model != null) _shop.Show(_model); };
        }

        /// <summary>The top-right button row ("Shopping list" first, rightmost).</summary>
        public FlowPanel Corner { get; }

        // The "Shopping list" window; follows the shown model.
        private readonly ShoppingWindow _shop = new ShoppingWindow();

        /// <summary>Stores <paramref name="model"/> and draws the cards.</summary>
        public void Show(TrackerModel model)
        {
            _model = model;
            Redraw();
            _shop.Refresh(model);
        }

        // Expanding rebuilds the list (no Visible toggling, so the flow layout stays right).
        private void Redraw() { using (SetSwap.Look(_model)) DrawInLook(); }

        // Redraw's body, in the shown armor's look.
        private void DrawInLook()
        {
            if (_model == null) return;
            var M = _model;
            var pieces = Views.Pieces(M).OrderBy(p => p.Piece.Order).ToList();
            var counted = pieces.Where(p => !p.Omitted).ToList();
            var crafted = counted.Count(p => p.Crafted);
            var omitted = pieces.Count - counted.Count;

            _summary.ClearChildren();
            new Badge(crafted + " of " + counted.Count + " pieces crafted" + (omitted > 0 ? " (" + omitted + " omitted)" : ""), crafted == counted.Count ? Theme.Good : Theme.Warn) { Parent = _summary };
            var only = pieces.FirstOrDefault(p => p.Piece.Slot == M.OnlyPiece);
            Ui.SummaryLabel(_summary, only != null ? "Gold still to buy (" + only.Piece.Slot + "):" : "Gold still to buy:");
            Ui.Coins(_summary, (long)((only != null ? only.LeftGold : counted.Sum(p => p.LeftGold)) * 10000), big: true);
            var first = M.SinglePiece ? null : pieces.FirstOrDefault(p => p.Piece.Slot == M.FirstPiece && !p.Crafted);
            var how = M.IsSecond ? "   counts what the first armor leaves; the Farm first and Omit ticks are on the first armor's view"
                : only != null ? "   every tab counts the " + only.Piece.Slot + " alone; untick Farm only this piece for the whole set"
                : M.SinglePiece ? "   every tab counts the whole set; tick Farm only this piece to count one piece"
                : first != null ? "   materials go to the " + first.Piece.Slot + " first, then top to bottom"
                : "   materials go to pieces top to bottom; tick Farm first to change that";
            Ui.Cell(_summary, _w - TabShell.CornerW, how.TrimStart(), Theme.Muted).Font = Theme.SmallFont;

            _list.ClearChildren();
            // "Farm a single piece" swaps the Farm first column for the Farm only this piece one.
            var tickW = M.SinglePiece ? OnlyW : FirstW;
            // name, status, bar, gold, farm (the rest): slot names are short, so the bar text and the coins get the room
            var cols = Ui.Columns(_w - 16 - 90 - tickW - OmitW - 2 * Ui.ColGap, 18, 16, 28, 20);
            foreach (var p in pieces)
            {
                var done = p.Crafted || p.Pct >= 1;
                var color = p.Crafted ? Theme.Good : (p.Omitted ? Theme.Muted : (p.Pct >= 1 ? Theme.Info : Theme.Warn));
                var card = new Card
                {
                    Parent = _list, Width = _w, HeightSizingMode = SizingMode.AutoSize, Background = Theme.Card, Stripe = color,
                    FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 4), OuterControlPadding = new Vector2(10, 8),
                };
                var head = Ui.Row(card, _w - 20);
                var name = Ui.Cell(head, cols[0], p.Piece.Slot, Theme.TitleC, p.Piece.Type, big: true);
                name.Font = Theme.SectionFont;
                name.ShowShadow = true;
                // The ticks are settings of the first armor: the second armor's cards keep the room empty.
                if (M.IsSecond) Ui.Spacer(head, tickW + Ui.ColGap + OmitW);
                else
                {
                    if (M.SinglePiece) AddOnly(head, p, p.Piece.Slot == M.OnlyPiece);
                    else AddFirst(head, p, p.Piece.Slot == M.FirstPiece);
                    AddOmit(head, p);
                }
                var st = new FlowPanel { Parent = head, Width = cols[1], HeightSizingMode = SizingMode.AutoSize };
                new Badge(p.StatusLabel, color) { Parent = st };
                Ui.Bar(head, cols[2] - 10, p.Pct, color, $"{p.Pct:P0}  ({p.PartsDone}/{p.Parts.Count} parts)");
                if (p.Crafted || p.Omitted) Ui.Cell(head, cols[3], "", Theme.Muted);
                else Ui.CoinCell(head, cols[3], (long)(p.LeftGold * 10000)).BasicTooltipText = Ui.Tip("Gold still to buy (" + Prices.Word + " prices). Whole piece: " + Ui.Gold(p.FullGold));
                Ui.Cell(head, cols[4], p.Crafted || p.Omitted || p.FarmLeft == 0 ? "" : p.FarmLeft + " part(s) to farm", Theme.Muted);
                var slot = p.Piece.Slot;
                var open = _expanded.Contains(slot);
                var b = new StandardButton { Parent = head, Text = open ? "Hide" : "Parts", Width = 90 };
                b.Click += (s, e) => { if (!_expanded.Remove(slot)) _expanded.Add(slot); Redraw(); };
                if (open) AddParts(card, M, p);
            }

            var more = MoreInfo.Attach(_list, _w);
            var mapLine = MapCurrency.Line(M.Mats);
            if (mapLine != "")
            {
                MoreInfo.Title(more, "Map currencies");
                MoreInfo.Lines(more, mapLine, Theme.Text,
                    "Static Charge, Pinch of Stardust and Calcified Gasp still short for " + (only != null ? "the " + only.Piece.Slot : "every piece") + ", unopened Large / Extra-Large ones counted. "
                    + "250 of a map's currency also buys its Case / Pouch / Clot from the Astral Ward vendors there.");
            }
            if (M.ShowSuffused && M.Req?.Set.Has("suffused") == true)
            {
                MoreInfo.Title(more, "Tier 2 (Suffused Obsidian)",
                    "Tier 2 is a skin upgrade of crafted pieces: 1 Imbued Rune of Suffusion each from Conri (Wizard's Tower, Outer Ring). "
                    + "Each round of 'Tier 2 Legendary Armor: Suffused Obsidian' starts with a Runestone and gives 2 runes; a daily Tincture skips one objective.");
                MoreInfo.Lines(more, Suffused.Line(M.T2, crafted), M.T2.Unlocked ? Theme.Info : Theme.Muted);
                MoreInfo.Lines(more, Suffused.SlumberingLine(M.T2), M.T2.SlumberingCount == Suffused.PiecesPerWeight ? Theme.Good : Theme.Muted,
                        "Each Suffused skin item unlocks two looks: the Suffused skin and a Slumbering one without the visual and combat effects.");
            }
            if (M.ShowSuffused && M.Variants.Count > 0)
            {
                MoreInfo.Title(more, "Variant skins",
                    "Other looks of this armor. Buying a variant's ascended piece unlocks its skin, and every legendary piece of that slot can wear it at no cost.");
                foreach (var v in M.Variants)
                {
                    MoreInfo.Lines(more, Variants.Line(v), v.Count == Suffused.PiecesPerWeight ? Theme.Good : Theme.Info, v.Def.How);
                    var extra = Variants.ExtraLine(v);
                    if (extra != "") MoreInfo.Lines(more, extra, v.ExtraHave == true ? Theme.Good : Theme.Muted);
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
                Parent = cell, Text = "Farm first", Checked = on, Top = 3, Left = 16, // a little off the piece name
                BasicTooltipText = Ui.Tip("Materials you hold go to this piece before the others, so its progress shows what it still needs. "
                                   + "The rest is shared out top to bottom."),
            };
            box.CheckedChanged += (s, e) => _onFirst(e.Checked ? slot : "");
        }

        /// <summary>"Farm only this piece" tick: one piece at most; every tab and the HUD strip then count it alone. Crafted pieces get none.</summary>
        private void AddOnly(Container head, PieceRow p, bool on)
        {
            var cell = new Panel { Parent = head, Width = OnlyW, Height = 24 };
            if (p.Crafted || p.Omitted) return;
            var slot = p.Piece.Slot;
            var box = new Checkbox
            {
                Parent = cell, Text = "Farm only this piece", Checked = on, Top = 3,
                BasicTooltipText = Ui.Tip("Every tab and the HUD strip count this piece alone instead of the whole set. Untick for the whole set again."),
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
                Parent = cell, Text = "Omit this piece", Checked = p.Omitted, Top = 3,
                BasicTooltipText = Ui.Tip("Leaves this piece out of every tab and the HUD strip: its materials, collections and progress count nowhere. Guides stay as they are."),
            };
            box.CheckedChanged += (s, e) => _onOmit(slot, e.Checked);
        }

        private const string Gated = "Farm (time-gated)";
        /// <summary>The filter picked in each open piece (slot -> group); none shows every part.</summary>
        private readonly Dictionary<string, string> _filter = new Dictionary<string, string>();

        /// <summary>A part's material group, the same as the Materials and History tabs ("Buy", "Farm", "Farm (time-gated)", "Craft").</summary>
        private static string KindOf(TrackerModel M, PiecePart part) => M.ByKey.Get(part.Key)?.Def.Group ?? (part.Tradable ? "Buy" : "Farm");

        /// <summary>
        /// The Buy / Farm / Farm (time-gated) buttons on top of an open piece, Craft too when the piece has such parts:
        /// as on the Materials tab: All shows every part, the picked filter is greyed out (Buy stays clickable: its second click switches the price).
        /// </summary>
        private void AddFilters(Container card, TrackerModel M, PieceRow p, int w)
        {
            var slot = p.Piece.Slot;
            _filter.TryGetValue(slot, out var on);
            // LeftToRight wraps onto a second line when the buttons (about 860 px with Craft) do not fit.
            var bar = new FlowPanel { Parent = card, Width = w, HeightSizingMode = SizingMode.AutoSize, FlowDirection = ControlFlowDirection.LeftToRight, ControlPadding = new Vector2(6, 4) };
            var all = new StandardButton { Parent = bar, Width = 90, Text = "All (" + p.Parts.Count + ")", Enabled = on != null, BasicTooltipText = Ui.Tip("Every part of this piece.") };
            all.Click += (s, e) => { _filter.Remove(slot); Redraw(); };
            foreach (var (kind, tip) in new[]
            {
                ("Buy", "Only the parts you buy on the trading post."),
                ("Farm", "Only the parts you farm with no time gate."),
                (Gated, "Only the time-gated parts: limited per day or week, as in the Timegate Plan tab."),
                ("Craft", "Only the parts you craft."),
            })
            {
                var n = p.Parts.Count(x => KindOf(M, x) == kind);
                if (kind == "Craft" && n == 0) continue;
                if (kind == PriceSwitch.BuyGroup)
                {
                    PriceSwitch.AddBuy(bar, 170, () => on == kind, () => { _filter[slot] = kind; Redraw(); }, tip, " (" + n + ")");
                    continue;
                }
                var b = new StandardButton
                {
                    Parent = bar, Width = kind == Gated ? 200 : 110, Text = kind + " (" + n + ")", Enabled = kind != on, BasicTooltipText = Ui.Tip(tip),
                };
                b.Click += (s, e) => { _filter[slot] = kind; Redraw(); };
            }
            SortButton.Add(bar, SortOf(slot), Redraw);
        }

        /// <summary>Each piece's own Sort button state.</summary>
        private readonly Dictionary<string, SortMode> _sorts = new Dictionary<string, SortMode>();

        private SortMode SortOf(string slot)
        {
            if (!_sorts.TryGetValue(slot, out var s)) _sorts[slot] = s = new SortMode();
            return s;
        }

        /// <summary>The part list of an open piece: filter buttons on top, then one row per part (icon, name, have / need bar, gold still to buy).</summary>
        private void AddParts(Container card, TrackerModel M, PieceRow p)
        {
            var w = _w - 40;
            AddFilters(card, M, p, w);
            _filter.TryGetValue(p.Piece.Slot, out var only);
            // icon | Part (gift / via) | Have / need | Gold left | TP Wiki
            var cols = Ui.Columns(w - 16 - ItemUi.IconCellW - ItemUi.ButtonsW - 2 * Ui.ColGap, 42, 25);
            foreach (var part in SortOf(p.Piece.Slot).Apply(p.Parts, x => x.Pct, x => x.LeftGold ?? 0, x => x.Name))
            {
                if (only != null && KindOf(M, part) != only) continue;
                var ok = part.Pct >= 1;
                var row = Ui.RowCard(card, w, ok ? Theme.Good : null);
                var m = M.ByKey.Get(part.Key);
                var sub = string.Join(" / ", new[] { part.Gift, part.Via }.Where(x => !string.IsNullOrEmpty(x)));
                var text = part.Name + (sub.Length > 0 ? "  -  " + sub : "");
                if (m != null) { ItemUi.Icon(row, M, m); ItemUi.Name(row, cols[0], M, m, text); }
                else { new Panel { Parent = row, Width = ItemUi.IconCellW, Height = 1 }; ItemText.Block(row, cols[0], text, Theme.BodyFont, Theme.Text); }
                Ui.Bar(row, cols[1] - 10, part.Pct, ok ? Theme.Good : Theme.Warn, Ui.Count(part.Have, part.Need));
                if (part.Tradable && (part.LeftGold ?? 0) > 0) Ui.CoinCell(row, cols[2], (long)(part.LeftGold.Value * 10000));
                else Ui.Cell(row, cols[2], ok ? "" : (part.Tradable ? "-" : "farm"), Theme.Muted);
                if (m != null) ItemUi.Buttons(row, m);
            }
        }

        /// <summary>Disposes the tab's controls and the shopping list window.</summary>
        public void Dispose()
        {
            _shop.Dispose();
            Corner.Dispose();
            _root.Dispose();
        }
    }
}
