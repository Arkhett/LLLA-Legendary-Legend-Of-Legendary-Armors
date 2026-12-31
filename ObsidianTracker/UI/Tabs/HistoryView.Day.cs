// History tab: the picked day's progress, pieces, wallet and material changes.
using System;
using System.Linq;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using LLLA.Core;

namespace LLLA.UI
{
    internal sealed partial class HistoryView
    {
        private void ShowDay(DaySnapshot s, DaySnapshot prev)
        {
            var M = _model;
            ScrollHold.Clear(_detail);
            var isToday = s.Day == M.Day;
            var at = DateTimeOffset.FromUnixTimeMilliseconds(s.T).UtcDateTime;
            Ui.Title(_detail, isToday ? Loc.F("history.title.today", Time.Local(at, M.Tz, "HH:mm")) : Loc.F("history.title.day", History.DayLabel(s.Day), Time.Local(at, M.Tz, "HH:mm")), _w);
            var vs = prev == null ? "" : (prev.Day == History.PreviousDay(s.Day) ? Loc.T("history.dayBefore") : History.DayLabel(prev.Day, false));
            if (!s.Shared) WeekCard(M, s);

            // summary: set bar, change, pieces crafted, wallet; a shared day has no progress of this set
            var sum = new FlowPanel
            {
                Parent = _detail, Width = _w, HeightSizingMode = SizingMode.AutoSize,
                FlowDirection = ControlFlowDirection.LeftToRight, ControlPadding = new Vector2(6, 6),
            };
            var p0 = s.Shared ? 0 : Prog(s);
            Piece(sum, Only == null ? History.SetText("history.fullSet", M) :Loc.F("history.only", Words.Slot(Only.Slot))).BasicTooltipText = Ui.Tip(ProgTip);
            // bar and spacing kept small so the whole line fits one row
            new Bar(p0, p0 >= 1 ? Theme.Good : Theme.Accent, PctOf(M, s)) { Parent = sum, Width = 180, BasicTooltipText = Ui.Tip(ProgTip) };
            if (prev != null && !s.Shared)
            {
                var d = p0 - Prog(prev);
                new Badge(Loc.F("history.vs", History.Delta(d), vs), d > 0.0005 ? Theme.Good : (d < -0.0005 ? Theme.Bad : Theme.Muted)) { Parent = sum };
            }
            if (!s.Shared) CraftedBadge(sum, M, s);
            Piece(sum, Loc.T("history.wallet"));
            Ui.Coins(sum, (long)Math.Round(s.Gold * 10000), big: true);
            if (s.Shared) Piece(_detail, Loc.T("history.sharedDay")).TextColor = Theme.Muted;

            // pieces: slot and progress
            var pieces = new FlowPanel
            {
                Parent = _detail, Width = _w, HeightSizingMode = SizingMode.AutoSize,
                FlowDirection = ControlFlowDirection.LeftToRight, ControlPadding = new Vector2(8, 6),
            };
            // picked items have longer names than armor slots: 3 bars a row, not 6
            var perRow = M.Req.Set.PickPieces ? 3 : 6;
            // a gap per bar, not per space between them: the flow panel wraps a bar that ends exactly at the edge
            var pw = (_w - perRow * 8) / perRow;
            foreach (var p in M.Req.Pieces)
            {
                if (M.Omitted.Contains(p.Slot) || !s.Pieces.TryGetValue(p.Slot, out var pct)) continue;
                if (p == Only) pct = p0;
                var label = Loc.F("history.piece", Words.Slot(p.Slot), pct >= 1 ? Loc.T("history.done") : History.Pct(pct));
                new Bar(pct, pct >= 1 ? Theme.Good : Theme.Warn, label) { Parent = pieces, Width = pw };
            }

            // group filter, as on the Materials tab without Craft; quantities only, so Buy is a plain filter (no price switch)
            var bar = GroupBar.Create(_detail, _w, MatGroup.Filters.Where(x => x != MatGroup.Craft), () => _group, g => { _group = g; Redraw(); }, true, prices: false);
            SortButton.Add(bar, _sort, Redraw);

            // materials: changed ones first (Sort: Groups), or by the Sort button, at this day's amounts
            var made = prev == null ? null : History.CraftedSince(M, History.CraftedOf(prev), History.CraftedOf(s));
            var spent = prev == null ? null : History.Spent(M, prev, s);
            var rows = _sort.Apply(M.Mats.Where(m => !m.Def.InfoOnly && M.Shows(m.Key) && s.V.ContainsKey(m.Key) && MatGroup.Shows(_group, m.Def.Group)).Select(m =>
            {
                var have = s.V[m.Key];
                long? change = prev != null && prev.V.TryGetValue(m.Key, out var ph) ? have + spent.Get(m.Key) - ph : (long?)null;
                return (m, have, change);
            }).OrderByDescending(x => x.change.HasValue && x.change.Value != 0 ? 1 : 0).ThenByDescending(x => Math.Abs(x.change ?? 0)),
                x => x.m.Full > 0 ? Math.Min(1, (double)x.have / x.m.Full) : 1,
                x => x.m.Tradable && x.m.Buy.HasValue ? Math.Max(0, x.m.Full - x.have) * (double)x.m.Buy.Value : 0,
                x => x.m.Name);

            var cols = Ui.Columns(_w - 16 - ItemUi.IconCellW - Ui.ColGap, 34, 14, 16, 12);
            TableHead.Add(_detail, _w, cols, new[] { Loc.T("history.col.material"), Loc.T("history.col.had"), prev != null ? Loc.F("history.col.changeVs", vs) : Loc.T("history.col.change"), Loc.T("history.col.total"), Loc.T("history.col.hadTotal") },
                tipOf: i => i >= 3 ? NeedTip : null);
            foreach (var (m, have, change) in rows)
            {
                var used = spent?.Get(m.Key) ?? 0;
                var usedTip = used > 0 ? Ui.Tip(Loc.F("history.spent.tip", Text.N(used),string.Join(", ", made.Select(p => Words.Slot(p.Slot))))) : null;
                var row = Ui.RowCard(_detail, _w, Theme.Group(m.Def.Group));
                ItemUi.Icon(row, M, m);
                ItemUi.Name(row, cols[0], M, m);
                Ui.Cell(row, cols[1], Text.N(have), Theme.TitleC);
                if (change.HasValue && change.Value != 0)
                    Ui.Cell(row, cols[2], (change.Value > 0 ? "+" : "") + Text.N(change.Value),change.Value > 0 ? Theme.Good : Theme.Bad, usedTip);
                else Ui.Cell(row, cols[2], change.HasValue ? "0" : "-", Theme.Muted, usedTip);
                Ui.Cell(row, cols[3], Text.N(m.Full), Theme.Text, NeedTip);
                var pct = m.Full > 0 ? Math.Min(1, (double)have / m.Full) : 1;
                Ui.Bar(row, cols[4] - 10, pct, pct >= 1 ? Theme.Good : Theme.Group(m.Def.Group), Ui.Count(have, m.Full));
            }
        }

        // "2 / 6 crafted" that day; omitted pieces are in neither number
        private static void CraftedBadge(Container parent, TrackerModel M, DaySnapshot s)
        {
            var made = M.Omitted.Count == 0 ? s.Crafted : History.CraftedOf(s)?.Count(x => !M.Omitted.Contains(x)) ?? s.Crafted;
            var of = M.Omitted.Count == 0 ? Math.Max(M.Req.Pieces.Count, s.Pieces.Count) : M.Req.Pieces.Count(p => !M.Omitted.Contains(p.Slot));
            new Badge(Loc.F("history.crafted", Math.Min(made, of), of), made > 0 ? Theme.Good : Theme.Muted) { Parent = parent };
        }

        // The week up to the shown day: progress gained, wallet change, material value change and timegates done of possible.
        // With all sets shown, each has its own card with its tag; the wallet is on the first one only. False when there is nothing to compare.
        private bool WeekCard(TrackerModel M, DaySnapshot s, bool wallet = true)
        {
            var w = History.Week(M, M.Days, s.Day, x => Prog(M, x));
            if (w == null) return false;
            var several = _models != null;
            var card = Ui.RowCard(_detail, _w, several ? SetTags.Color(M) : Theme.Accent);
            card.FlowDirection = ControlFlowDirection.LeftToRight;
            // tight spacing, a short span and small coins: the week fits one row
            card.ControlPadding = new Vector2(4, 4);
            card.Hover = false;
            var span = History.SpanLabel(w.From, w.To);
            if (several)
            {
                SetTags.Tint(card, new[] { M });
                SetTags.Add(card, TagW, new[] { M });
            }
            Piece(card, Loc.F("history.week", span)).BasicTooltipText = Ui.Tip(Loc.T("history.week.tip"));
            new Badge(History.Delta(w.Progress) + (several ? "" : " " + Target), w.Progress > 0.0005 ? Theme.Good : (w.Progress < -0.0005 ? Theme.Bad : Theme.Muted))
                { Parent = card, BasicTooltipText = Ui.Tip(ProgTipOf(M)) };
            if (wallet) Money(card, Loc.T("history.money.wallet"), (long)Math.Round(w.Gold * 10000), Loc.T("history.money.wallet.tip"));
            Money(card, Loc.T("history.money.mats"), w.MaterialsCopper, Loc.T("history.money.mats.tip"));
            if (w.GatesPossible > 0)
                new Badge(Loc.F("history.gates", w.GatesDone, w.GatesPossible), w.GatesDone >= w.GatesPossible ? Theme.Good : Theme.Warn)
                {
                    Parent = card, BasicTooltipText = Ui.Tip(Loc.T("history.gates.tip")),
                };
            return true;
        }

        // "Wallet: + 1g 20s", the sign before the coins.
        private static void Money(Container parent, string name, long copper, string tip)
        {
            Piece(parent, name + ":").BasicTooltipText = Ui.Tip(tip);
            if (copper == 0) { Ui.Word(parent, "0", Theme.Muted); return; }
            Ui.Word(parent, copper > 0 ? "+" : "-", copper > 0 ? Theme.Good : Theme.Bad);
            Ui.Coins(parent, Math.Abs(copper)).BasicTooltipText = Ui.Tip(tip);
        }
    }
}
