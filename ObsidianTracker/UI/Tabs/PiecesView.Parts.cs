// Pieces tab: the filter and sort buttons, the part list and the collections of a piece.
using System.Linq;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using LLLA.Core;

namespace LLLA.UI
{
    internal sealed partial class PiecesView
    {
        /// <summary>A part's material group, the same as the Materials and History tabs (<see cref="MatGroup"/>).</summary>
        private static string KindOf(TrackerModel M, PieceLine part) => M.ByKey.Get(part.Key)?.Def.Group ?? (part.Tradable ? MatGroup.Buy : MatGroup.Farm);

        /// <summary>
        /// The Buy / Farm / Farm (time-gated) buttons on top of an open piece, Craft too when the piece has such parts:
        /// as on the Materials tab: All shows every part, the picked filter is greyed out (Buy stays clickable: its second click switches the price).
        /// </summary>
        private void AddFilters(Container card, TrackerModel M, PieceRow p, int w)
        {
            var key = KeyOf(M, p.Piece.Slot);
            _filter.TryGetValue(key, out var on);
            // LeftToRight wraps onto a second line when the buttons do not fit.
            var bar = new FlowPanel { Parent = card, Width = w, HeightSizingMode = SizingMode.AutoSize, FlowDirection = ControlFlowDirection.LeftToRight, ControlPadding = new Vector2(6, 4) };
            var all = new StandardButton { Parent = bar, Width = 90, Text = Loc.F("pieces.all", p.Lines.Count), Enabled = on != null, BasicTooltipText = Ui.Tip(Loc.T("pieces.all.tip")) };
            all.Click += (s, e) => { _filter.Remove(key); Redraw(); };
            foreach (var (kind, tip) in new[]
            {
                (MatGroup.Buy, Loc.T("pieces.kind.buy")),
                (MatGroup.Farm, Loc.T("pieces.kind.farm")),
                (MatGroup.Gated, Loc.T("pieces.kind.gated")),
                (MatGroup.Craft, Loc.T("pieces.kind.craft")),
            })
            {
                var n = p.Lines.Count(x => KindOf(M, x) == kind);
                if (kind == MatGroup.Craft && n == 0) continue;
                if (kind == MatGroup.Buy)
                {
                    PriceSwitch.AddBuy(bar, 170, () => on == kind, () => { _filter[key] = kind; Redraw(); }, tip, " (" + n + ")");
                    continue;
                }
                var label = MatGroup.Label(kind) + " (" + n + ")";
                var b = new StandardButton
                {
                    Parent = bar, Width = Ui.FitW(label, kind == MatGroup.Gated ? 200 : 110), Text = label, Enabled = kind != on, BasicTooltipText = Ui.Tip(tip),
                };
                b.Click += (s, e) => { _filter[key] = kind; Redraw(); };
            }
            SortButton.Add(bar, SortOf(key), Redraw);
            // This piece's own shopping list, while it still lacks something the trading post sells.
            if (!p.Omitted && !p.Crafted && p.Parts.Any(x => x.Tradable && x.Need > x.Have))
            {
                var shop = new StandardButton
                {
                    Parent = bar, Width = Ui.FitW(Loc.T("shopping.title"), 130), Text = Loc.T("shopping.title"),
                    BasicTooltipText = Ui.Tip(Loc.F("pieces.shop.piece.tip", Words.Slot(p.Piece.Slot))),
                };
                var slot = p.Piece.Slot;
                shop.Click += (s, e) => _shop.Show(_models, M, slot);
            }
        }

        private SortMode SortOf(string key)
        {
            if (!_sorts.TryGetValue(key, out var s)) _sorts[key] = s = new SortMode();
            return s;
        }

        /// <summary>The part list of an open piece: filter buttons on top, then one row per material (icon, name, have / need bar, gold still to buy).</summary>
        private void AddParts(Container card, TrackerModel M, PieceRow p)
        {
            var w = _w - 40;
            if (p.Parts.Count == 0) { AddCollections(card, M, p, w); return; }
            AddFilters(card, M, p, w);
            var key = KeyOf(M, p.Piece.Slot);
            _filter.TryGetValue(key, out var only);
            // icon | Part (gift / via) | Have / need | Gold left | TP Wiki
            var cols = Ui.Columns(w - 16 - ItemUi.IconCellW - ItemUi.ButtonsW - 2 * Ui.ColGap, 42, 25);
            foreach (var part in SortOf(key).Apply(p.Lines, x => x.Pct, x => x.LeftGold ?? 0, x => x.Name))
            {
                if (only != null && KindOf(M, part) != only) continue;
                var ok = part.Pct >= 1;
                var row = Ui.RowCard(card, w, ok ? Theme.Good : null);
                var m = M.ByKey.Get(part.Key);
                var sub = UsesText(part);
                var text = part.Name + (sub.Length > 0 ? "  -  " + sub : "");
                if (m != null)
                {
                    ItemUi.Icon(row, M, m);
                    var name = ItemUi.Name(row, cols[0], M, m, text);
                    if (part.Uses.Count > 1) name.BasicTooltipText = UsesTip(part) + "\n\n" + name.BasicTooltipText;
                }
                else { new Panel { Parent = row, Width = ItemUi.IconCellW, Height = 1 }; ItemText.Block(row, cols[0], text, Theme.BodyFont, Theme.Text); }
                Ui.Bar(row, cols[1] - 10, part.Pct, ok ? Theme.Good : Theme.Warn, Ui.Count(part.Have, part.Need));
                if (part.Tradable && (part.LeftGold ?? 0) > 0) Ui.CoinCell(row, cols[2], (long)(part.LeftGold.Value * 10000));
                else Ui.Cell(row, cols[2], ok ? "" : (part.Tradable ? "-" : Loc.T("pieces.farm")), Theme.Muted);
                if (m != null) ItemUi.Buttons(row, m);
            }
        }

        /// <summary>What one use of a material goes into: the gift and the made part on the way.</summary>
        private static string UseText(PiecePart use) => string.Join(" / ", new[] { Names.Of(use.Gift), Names.Of(use.Via) }.Where(x => !string.IsNullOrEmpty(x)));

        /// <summary>The same for a line; with several uses, the first two gifts and how many more (<see cref="UsesTip"/> has them all).</summary>
        private static string UsesText(PieceLine line)
        {
            if (line.Uses.Count == 1) return UseText(line.Uses[0]);
            var gifts = line.Uses.Select(x => Names.Of(x.Gift)).Where(x => !string.IsNullOrEmpty(x)).Distinct().ToList();
            return string.Join(", ", gifts.Take(2)) + (gifts.Count > 2 ? " +" + (gifts.Count - 2) : "");
        }

        /// <summary>Tooltip lines: the amount each use of the material takes.</summary>
        private static string UsesTip(PieceLine line) => string.Join("\n", line.Uses.Select(x => Text.N(x.Need) + "  " + UseText(x)));

        /// <summary>The open card of a piece that takes no materials (an achievement reward): one row per collection (state, name, progress bar, links).</summary>
        private static void AddCollections(Container card, TrackerModel M, PieceRow p, int w)
        {
            var cols = Ui.Columns(w - 16 - 24 - ItemUi.ButtonsW - 2 * Ui.ColGap, 60);
            foreach (var c in M.Req.CollectionsOf(p.Piece))
            {
                var a = M.GiftAch.Get(c.DoneKey);
                var done = M.CollectionDone.Contains(c.DoneKey);
                var row = Ui.RowCard(card, w, done ? Theme.Good : null);
                RequirementsView.StatusIcon(row, done, done ? Loc.T("status.done") : Loc.T("status.todo"));
                Ui.Cell(row, cols[0], Names.Achievement(c.Id, c.Name), done ? Theme.Muted : Theme.TitleC, c.Where ?? "");
                Ui.Bar(row, cols[1] - 10, Views.CollectionPct(M, c), done ? Theme.Good : Theme.Warn, done ? Loc.T("views.done") : a != null ? a.Progress : Loc.T("views.notStarted"));
                RequirementsView.Links(row, c.Name, "topic:" + c.Topic, Loc.T("timegate.what.collection"));
            }
        }
    }
}
