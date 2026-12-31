// History tab with "Unify all tracked legendary tabs": the days of every tracked set, their progress lines and one material table.
using System;
using System.Collections.Generic;
using System.Linq;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using LLLA.Core;

namespace LLLA.UI
{
    internal sealed partial class HistoryView
    {
        private const int TagW = 150, SinceNames = 3;

        /// <summary>Draws the history of all tracked sets at once, from the first set's <paramref name="model"/>.</summary>
        public void ShowAll(TrackerModel model)
        {
            _model = model;
            _models = model.All.ToList();
            if (_day != null && !Unified.Days(_models).Contains(_day)) _day = null;
            Redraw();
        }

        private static Color DeltaColor(double d, Color same) => d > 0.0005 ? Theme.Good : d < -0.0005 ? Theme.Bad : same;

        private void DrawAll()
        {
            var days = Unified.Days(_models);
            if (days.Count == 0) return;
            var today = _model.Day;
            SinceAll(today);

            var picked = _day ?? (days.Contains(today) ? today : days[0]);
            ScrollHold.Clear(_days);
            foreach (var day in days)
            {
                var lines = new List<string> { History.DayLabel(day) };
                foreach (var M in _models)
                {
                    var s = Unified.On(M, day);
                    if (s == null) continue;
                    var before = s.Shared ? null : History.Before(M.Days, day);
                    lines.Add(SetTags.Name(M) + ": " + PctOf(M, s) + (before == null ? "" : Loc.F("history.day.delta", History.Delta(Prog(M, s) - Prog(M, before)))));
                }
                var b = new StandardButton
                {
                    Parent = _days, Width = ListW - Ui.ScrollW, Text = day == today ? Loc.T("history.todayLive") : History.DayLabel(day, false), Enabled = day != picked,
                    BasicTooltipText = string.Join("\n", lines),
                };
                b.Click += (o, e) => Pick(day);
            }
            ChartAll(days, picked);
            ShowDayAll(picked, days.FirstOrDefault(d => string.CompareOrdinal(d, picked) < 0));
        }

        // The top line: what each set gained since its last day before today; the tooltip has them all.
        private void SinceAll(string today)
        {
            var gains = new List<string>();
            var sum = 0.0;
            foreach (var M in _models)
            {
                var now = Unified.On(M, today);
                var prev = History.Before(M.Days, today);
                if (now == null || prev == null || now.Shared) continue;
                var d = Prog(M, now) - Prog(M, prev);
                sum += d;
                gains.Add(SetTags.Name(M) + " " + History.Delta(d));
            }
            _since.Text = gains.Count == 0 ? Loc.F("history.since.none", History.SetText("history.target.set", _models.ToArray()))
                : Loc.F("history.since.all", string.Join(", ", gains.Take(SinceNames)) + (gains.Count > SinceNames ? " +" + (gains.Count - SinceNames) : ""));
            _since.TextColor = gains.Count == 0 ? Theme.Muted : DeltaColor(sum, Theme.Text);
            _since.BasicTooltipText = Ui.Tip((gains.Count == 0 ? "" : string.Join("\n", gains) + "\n\n") + History.SetText("history.setTip", _models.ToArray()));
        }

        // One line per set over all days, oldest left; a click picks the day under it.
        private void ChartAll(List<string> newestFirst, string picked)
        {
            _chart.ClearChildren();
            var old = Enumerable.Reverse(newestFirst).ToList();
            var title = Loc.F("history.chart.title", Loc.T("history.set"));
            new Label
            {
                Parent = _chart, Location = new Point(0, 0), Width = ListW, Height = 16, Font = Theme.SmallFont, TextColor = Theme.Head,
                Text = title, BasicTooltipText = Ui.Tip(title + "\n" + History.SetText("history.setTip", _models.ToArray())),
            };
            var series = _models.Select(M => (SetTags.Color(M), (IList<double?>)old.Select(d => Unified.On(M, d) is DaySnapshot s && !s.Shared ? Prog(M, s) : (double?)null).ToList())).ToList();
            var tips = old.Select((d, i) => History.DayLabel(d) + string.Concat(_models.Select((M, n) => series[n].Item2[i] is double v ? "\n" + SetTags.Name(M) + ": " + History.Pct(v) : ""))).ToList();
            LineChart.Create(_chart, ListW - 4, ChartH - 18, series, tips, old.IndexOf(picked), History.Pct, i => Pick(old[i])).Top = 18;
            if (old.Count < 2)
                new Label { Parent = _chart, Location = new Point(0, 40), Width = ListW, Height = 40, WrapText = true, Font = Theme.SmallFont, TextColor = Theme.Muted,
                            Text = Loc.T("history.chart.wait") };
        }

        // The picked day: a progress line and a week card per set, then the materials of all sets in one table.
        private void ShowDayAll(string day, string prevDay)
        {
            ScrollHold.Clear(_detail);
            var having = _models.Select(M => (M, S: Unified.On(M, day))).Where(x => x.S != null).ToList();
            var last = having.OrderByDescending(x => x.S.T).First().S;
            var at = Time.Local(DateTimeOffset.FromUnixTimeMilliseconds(last.T).UtcDateTime, _model.Tz, "HH:mm");
            Ui.Title(_detail, day == _model.Day ? Loc.F("history.title.today", at) : Loc.F("history.title.day", History.DayLabel(day), at), _w);
            string Vs(string d) => d == History.PreviousDay(day) ? Loc.T("history.dayBefore") : History.DayLabel(d, false);

            foreach (var (M, s) in having)
            {
                var row = Ui.RowCard(_detail, _w, SetTags.Color(M));
                row.Hover = false;
                SetTags.Tint(row, new[] { M });
                SetTags.Add(row, TagW, new[] { M });
                var p = s.Shared ? 0 : Prog(M, s);
                var tip = Ui.Tip(ProgTipOf(M));
                new Bar(p, p >= 1 ? Theme.Good : Theme.Accent, (OnlyOf(M) is Piece only ? Words.Slot(only.Slot) + " " : "") + PctOf(M, s)) { Parent = row, Width = 180, BasicTooltipText = tip };
                if (s.Shared)
                {
                    Piece(row, Loc.T("history.sharedDay")).TextColor = Theme.Muted;
                    continue;
                }
                var prev = History.Before(M.Days, day);
                if (prev != null)
                {
                    var d = p - Prog(M, prev);
                    new Badge(Loc.F("history.vs", History.Delta(d), Vs(prev.Day)), DeltaColor(d, Theme.Muted)) { Parent = row };
                }
                CraftedBadge(row, M, s);
            }
            var sum = new FlowPanel { Parent = _detail, Width = _w, HeightSizingMode = SizingMode.AutoSize, FlowDirection = ControlFlowDirection.LeftToRight, ControlPadding = new Vector2(10, 6) };
            Piece(sum, Loc.T("history.wallet"));
            Ui.Coins(sum, (long)Math.Round(last.Gold * 10000), big: true);
            var wallet = true;
            foreach (var (M, s) in having) if (!s.Shared && WeekCard(M, s, wallet)) wallet = false;

            var bar = GroupBar.Create(_detail, _w, MatGroup.Filters.Where(x => x != MatGroup.Craft), () => _group, g => { _group = g; Redraw(); }, true, prices: false);
            SortButton.Add(bar, _sort, Redraw);
            var rows = _sort.Apply(Unified.Mats(_models).Where(u => MatGroup.Shows(_group, u.Row.Def.Group))
                    .Select(u => (U: u, Had: Unified.Had(u, day), Change: prevDay == null ? null : Unified.Change(u, prevDay, day))).Where(x => x.Had != null)
                    .Select(x => (x.U, Had: x.Had.Value, x.Change))
                    .OrderByDescending(x => (x.Change ?? 0) != 0 ? 1 : 0).ThenByDescending(x => Math.Abs(x.Change ?? 0)),
                x => x.U.Row.Full > 0 ? Math.Min(1, (double)x.Had / x.U.Row.Full) : 1,
                x => x.U.Row.Tradable && x.U.Row.Buy.HasValue ? Math.Max(0, x.U.Row.Full - x.Had) * (double)x.U.Row.Buy.Value : 0,
                x => x.U.Row.Name);

            var cols = Ui.Columns(_w - 16 - ItemUi.IconCellW - Ui.ColGap, 34, 14, 16, 12);
            TableHead.Add(_detail, _w, cols, new[] { Loc.T("history.col.material"), Loc.T("history.col.had"), prevDay != null ? Loc.F("history.col.changeVs", Vs(prevDay)) : Loc.T("history.col.change"), Loc.T("history.col.total"), Loc.T("history.col.hadTotal") },
                tipOf: i => i >= 3 ? NeedSetTip : null);
            foreach (var (u, had, change) in rows)
            {
                var m = u.Row;
                var row = Ui.RowCard(_detail, _w, Theme.Group(m.Def.Group));
                SetTags.Tint(row, u.Of);
                ItemUi.Icon(row, u.First, m);
                var cell = SetTags.Cell(row, cols[0]);
                ItemUi.Name(cell, cols[0], u.First, m);
                SetTags.Add(cell, cols[0], u.Of, i => Text.N(u.Parts[i].Full));
                Ui.Cell(row, cols[1], Text.N(had), Theme.TitleC);
                var c = change ?? 0;
                Ui.Cell(row, cols[2], change == null ? "-" : (c > 0 ? "+" : "") + Text.N(c), c > 0 ? Theme.Good : c < 0 ? Theme.Bad : Theme.Muted);
                Ui.Cell(row, cols[3], Text.N(m.Full), Theme.Text, NeedSetTip);
                var pct = m.Full > 0 ? Math.Min(1, (double)had / m.Full) : 1;
                Ui.Bar(row, cols[4] - 10, pct, pct >= 1 ? Theme.Good : Theme.Group(m.Def.Group), Ui.Count(had, m.Full));
            }
        }
    }
}
