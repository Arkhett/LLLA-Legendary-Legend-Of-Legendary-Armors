// History tab: the day list and the picked day's set progress, pieces, wallet and material changes.
// Also holds the farming session line with its Start / Stop and Latest farm session buttons.
using System;
using System.Linq;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using LLLA.Core;

namespace LLLA.UI
{
    /// <summary>
    /// The History tab: one entry per reset day the player updated (today's changes live with every update),
    /// days listed on the left, the picked day on the right: set progress, pieces, wallet and every material
    /// with its change since the day before, filtered by group like the Materials tab. The top line shows the set progress gained since yesterday
    /// (the "farm only this piece" piece's progress instead, while one is ticked).
    /// </summary>
    internal sealed class HistoryView
    {
        private const int ListW = 200;
        private static string SetTip => Loc.T("history.setTip");

        private string NeedTip => Only == null ? NeedSetTip
            : Loc.F("history.needTip.only", Words.Slot(Only.Slot));

        private static string NeedSetTip => Loc.T("history.needTip");

        private readonly Panel _root;
        private readonly Label _since;
        private readonly FlowPanel _days, _detail;
        // Progress chart under the day list.
        private const int ChartH = 120;
        private readonly Panel _chart;
        // Farming session: its line, the Start / Stop button (onFarm toggles the session) and "Latest farm session" to its right (onLastFarm opens the window).
        private readonly Label _farmText;
        private readonly StandardButton _farmBtn, _lastFarmBtn;
        private string _farmKey = "";
        private readonly int _w;
        private TrackerModel _model;
        // Picked day; null = today, so the live entry stays picked across updates and resets.
        private string _day;
        private string _group = MatGroup.All;
        private readonly SortMode _sort = new SortMode();

        /// <param name="parent">The container the tab fills.</param>
        /// <param name="onFarm">Called when Start / Stop farming is pressed.</param>
        /// <param name="onLastFarm">Called when Latest farm session is pressed.</param>
        /// <summary>Builds the tab inside <paramref name="parent"/>.</summary>
        public HistoryView(Container parent, Action onFarm, Action onLastFarm)
        {
            _root = new Panel { Parent = parent, Size = parent.ContentRegion.Size };
            var w = _root.Width - Ui.ScrollW;
            new Label
            {
                Parent = _root, Location = new Point(0, 0), Width = w / 2, Height = 26, WrapText = true, Font = Theme.SmallFont, TextColor = Theme.Muted,
                Text = Loc.T("history.hint"), VerticalAlignment = VerticalAlignment.Middle,
            };
            _since = new Label
            {
                Parent = _root, Location = new Point(w / 2, 0), Width = w - w / 2, Height = 26, Font = Theme.BodyFont, TextColor = Theme.Text,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Middle, Text = "", BasicTooltipText = Ui.Tip(SetTip),
            };
            int farmW = Ui.FitW(Loc.T("history.farm"), 160), lastW = Ui.FitW(Loc.T("history.lastFarm"), 170);
            _farmBtn = new StandardButton { Parent = _root, Location = new Point(w - farmW - 6 - lastW, 34), Width = farmW, Text = Loc.T("history.farm"), Visible = false };
            _farmBtn.Click += (s, e) => onFarm();
            _lastFarmBtn = new StandardButton
            {
                Parent = _root, Location = new Point(w - lastW, 34), Width = lastW, Text = Loc.T("history.lastFarm"), Visible = false,
                BasicTooltipText = Ui.Tip(Loc.T("history.lastFarm.tip")),
            };
            _lastFarmBtn.Click += (s, e) => onLastFarm();
            _farmText = new Label
            {
                Parent = _root, Location = new Point(0, 30), Width = w - farmW - lastW - 16, Height = 40, WrapText = true, Font = Theme.SmallFont, TextColor = Theme.Text,
                VerticalAlignment = VerticalAlignment.Middle, Text = "",
            };
            var top = 76;
            _days = new FlowPanel
            {
                Parent = _root, Location = new Point(0, top), Size = new Point(ListW, _root.Height - top - ChartH - 6),
                FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 4), CanScroll = true,
            };
            _chart = new Panel { Parent = _root, Location = new Point(0, _root.Height - ChartH), Size = new Point(ListW, ChartH) };
            _detail = new FlowPanel
            {
                Parent = _root, Location = new Point(ListW + 12, top), Size = new Point(_root.Width - ListW - 12, _root.Height - top),
                FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, Theme.RowGap), CanScroll = true,
            };
            _w = _detail.Width - Ui.ScrollW;
        }

        /// <summary>The farming session line (running gains, else the last session) and its button; null hides them.</summary>
        public void SetFarm(VendorLine v)
        {
            var key = v?.Signature ?? "";
            if (key == _farmKey) return;
            _farmKey = key;
            _farmText.Text = v == null ? "" : Theme.Wrap(Theme.SmallFont, v.Text ?? "", _farmText.Width - 2);
            _farmText.BasicTooltipText = v == null ? null : Ui.Tip(v.Tip);
            FitFarmText();
            _farmBtn.Visible = v != null;
            _lastFarmBtn.Visible = v != null;
            if (v == null) return;
            _farmBtn.Text = v.Button;
            _farmBtn.BasicTooltipText = Ui.Tip(v.ButtonTip);
        }

        /// <summary>Grows the farm line to fit its text (40 px at least) and moves the day list and detail below it.</summary>
        private void FitFarmText()
        {
            var h = Math.Max(40, (int)Math.Ceiling(Theme.SmallFont.MeasureString(_farmText.Text).Height) + 4);
            _farmText.Height = h;
            var top = Math.Max(76, _farmText.Bottom + 6);
            _days.Location = new Point(0, top);
            _days.Height = _root.Height - top - ChartH - 6;
            _detail.Location = new Point(ListW + 12, top);
            _detail.Height = _root.Height - top;
        }

        /// <summary>Loads the model and redraws; the picked day falls back to today when it is gone.</summary>
        public void Show(TrackerModel model)
        {
            _model = model;
            if (_day != null && !model.Days.Any(d => d.Day == _day)) _day = null;
            Redraw();
        }

        private void Pick(string day)
        {
            _day = day == _model?.Day ? null : day;
            Redraw();
        }

        /// <summary>The "Farm only this piece" piece, or null for the full set.</summary>
        private Piece Only => _model?.OnlyPiece == null ? null : _model.Req.Pieces.FirstOrDefault(p => p.Slot == _model.OnlyPiece);

        /// <summary>A day's progress: the full set, or the focused piece alone.</summary>
        private double Prog(DaySnapshot s)
        {
            var only = Only;
            return only == null ? History.SetProgress(s, _model.Omitted) : History.PiecePct(_model, only, s);
        }

        // "full set" or "Chest"
        private string Target => Only == null ? Loc.T("history.target.set") : Words.Slot(Only.Slot);

        private string ProgTip => Only == null ? SetTip
            : Loc.F("history.progTip.only", Words.Slot(Only.Slot));

        private void Redraw() { using (SetSwap.Look(_model)) DrawInLook(); }

        // Redraw's body, in the shown armor's look.
        private void DrawInLook()
        {
            var M = _model;
            if (M == null || M.Days.Count == 0) return;
            var days = M.Days;
            var today = days[0];

            // "Progress towards full set since yesterday: +1.2 %" (or since the last day updated, when that was earlier)
            _since.BasicTooltipText = Ui.Tip(ProgTip);
            var prev = History.Before(days, M.Day);
            if (prev == null)
            {
                _since.Text = Loc.F("history.since.none", Target);
                _since.TextColor = Theme.Muted;
            }
            else
            {
                var d = Prog(today) - Prog(prev);
                var when = prev.Day == History.PreviousDay(M.Day) ? Loc.T("history.yesterday") : History.DayLabel(prev.Day, false);
                _since.Text = Loc.F("history.since", Target, when, History.Delta(d));
                _since.TextColor = d > 0.0005 ? Theme.Good : (d < -0.0005 ? Theme.Bad : Theme.Text);
            }

            // day list: today first, then older days
            var picked = days.FirstOrDefault(x => x.Day == (_day ?? M.Day)) ?? today;
            _days.ClearChildren();
            foreach (var s in days)
            {
                var before = History.Before(days, s.Day);
                var label = s.Day == M.Day ? Loc.T("history.todayLive") : History.DayLabel(s.Day, false);
                var b = new StandardButton
                {
                    Parent = _days, Width = ListW - Ui.ScrollW, Text = label, Enabled = s != picked,
                    BasicTooltipText = Loc.F("history.day.tip", History.DayLabel(s.Day), Only == null ? Loc.T("history.set") : Words.Slot(Only.Slot), History.Pct(Prog(s)),
                                          before != null ? Loc.F("history.day.delta", History.Delta(Prog(s) - Prog(before))) : ""),
                };
                var day = s.Day;
                b.Click += (o, e) => Pick(day);
            }
            DrawChart(days, picked);
            ShowDay(picked, History.Before(days, picked.Day));
        }

        // Progress over the days, oldest left, under the day list; the picked day is lit and a click on a bar picks its day.
        private void DrawChart(System.Collections.Generic.IList<DaySnapshot> newestFirst, DaySnapshot picked)
        {
            _chart.ClearChildren();
            var old = newestFirst.Reverse().ToList();
            new Label
            {
                Parent = _chart, Location = new Point(0, 0), Width = ListW, Height = 16, Font = Theme.SmallFont, TextColor = Theme.Head,
                Text = Loc.F("history.chart.title", Only == null ? Loc.T("history.set") : Words.Slot(Only.Slot)), BasicTooltipText = Ui.Tip(ProgTip),
            };
            var tips = old.Select(s => History.DayLabel(s.Day) + ": " + History.Pct(Prog(s))).ToList();
            var chart = Ui.Chart(_chart, ListW - 4, ChartH - 18, old.Select(Prog).ToList(), tips, old.IndexOf(picked), Theme.Accent, History.Pct, i => Pick(old[i].Day));
            chart.Top = 18;
            if (old.Count < 2)
                new Label { Parent = _chart, Location = new Point(0, 40), Width = ListW, Height = 40, WrapText = true, Font = Theme.SmallFont, TextColor = Theme.Muted,
                            Text = Loc.T("history.chart.wait") };
        }

        private void ShowDay(DaySnapshot s, DaySnapshot prev)
        {
            var M = _model;
            _detail.ClearChildren();
            var isToday = s.Day == M.Day;
            var at = DateTimeOffset.FromUnixTimeMilliseconds(s.T).UtcDateTime;
            Ui.Title(_detail, isToday ? Loc.F("history.title.today", Time.Local(at, M.Tz, "HH:mm")) : Loc.F("history.title.day", History.DayLabel(s.Day), Time.Local(at, M.Tz, "HH:mm")), _w);
            var vs = prev == null ? "" : (prev.Day == History.PreviousDay(s.Day) ? Loc.T("history.dayBefore") : History.DayLabel(prev.Day, false));
            WeekCard(s);

            // summary: set bar, change, pieces crafted, wallet
            var sum = new FlowPanel
            {
                Parent = _detail, Width = _w, HeightSizingMode = SizingMode.AutoSize,
                FlowDirection = ControlFlowDirection.LeftToRight, ControlPadding = new Vector2(10, 6),
            };
            var p0 = Prog(s);
            Piece(sum, Only == null ? Loc.T("history.fullSet") : Loc.F("history.only", Words.Slot(Only.Slot))).BasicTooltipText = Ui.Tip(ProgTip);
            new Bar(p0, p0 >= 1 ? Theme.Good : Theme.Accent, History.Pct(p0)) { Parent = sum, Width = 260, BasicTooltipText = Ui.Tip(ProgTip) };
            if (prev != null)
            {
                var d = p0 - Prog(prev);
                new Badge(Loc.F("history.vs", History.Delta(d), vs), d > 0.0005 ? Theme.Good : (d < -0.0005 ? Theme.Bad : Theme.Muted)) { Parent = sum };
            }
            new Badge(Loc.F("history.crafted", s.Crafted, Math.Max(6, s.Pieces.Count)), s.Crafted > 0 ? Theme.Good : Theme.Muted) { Parent = sum };
            Piece(sum, "   " + Loc.T("history.wallet"));
            Ui.Coins(sum, (long)Math.Round(s.Gold * 10000), big: true);

            // pieces: slot and progress
            var pieces = new FlowPanel
            {
                Parent = _detail, Width = _w, HeightSizingMode = SizingMode.AutoSize,
                FlowDirection = ControlFlowDirection.LeftToRight, ControlPadding = new Vector2(8, 6),
            };
            var pw = (_w - 5 * 8) / 6;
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
            var rows = _sort.Apply(M.Mats.Where(m => !m.Def.InfoOnly && s.V.ContainsKey(m.Key) && MatGroup.Shows(_group, m.Def.Group)).Select(m =>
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
                var usedTip = used > 0 ? Ui.Tip(Loc.F("history.spent.tip", used.ToString("N0"), string.Join(", ", made.Select(p => Words.Slot(p.Slot))))) : null;
                var row = Ui.RowCard(_detail, _w, Theme.Group(m.Def.Group));
                ItemUi.Icon(row, M, m);
                ItemUi.Name(row, cols[0], M, m);
                Ui.Cell(row, cols[1], have.ToString("N0"), Theme.TitleC);
                if (change.HasValue && change.Value != 0)
                    Ui.Cell(row, cols[2], (change.Value > 0 ? "+" : "") + change.Value.ToString("N0"), change.Value > 0 ? Theme.Good : Theme.Bad, usedTip);
                else Ui.Cell(row, cols[2], change.HasValue ? "0" : "-", Theme.Muted, usedTip);
                Ui.Cell(row, cols[3], m.Full.ToString("N0"), Theme.Text, NeedTip);
                var pct = m.Full > 0 ? Math.Min(1, (double)have / m.Full) : 1;
                Ui.Bar(row, cols[4] - 10, pct, pct >= 1 ? Theme.Good : Theme.Group(m.Def.Group), Ui.Count(have, m.Full));
            }
        }

        // The week up to the shown day: progress gained, wallet change, material value change and timegates done of possible.
        private void WeekCard(DaySnapshot s)
        {
            var w = History.Week(_model, _model.Days, s.Day, Prog);
            if (w == null) return;
            var card = Ui.RowCard(_detail, _w, Theme.Accent);
            card.FlowDirection = ControlFlowDirection.LeftToRight;
            card.ControlPadding = new Vector2(10, 4);
            card.Hover = false;
            var span = History.DayLabel(w.From, false) + " - " + History.DayLabel(w.To, false);
            Piece(card, Loc.F("history.week", span)).BasicTooltipText = Ui.Tip(Loc.T("history.week.tip"));
            new Badge(History.Delta(w.Progress) + " " + Target, w.Progress > 0.0005 ? Theme.Good : (w.Progress < -0.0005 ? Theme.Bad : Theme.Muted))
                { Parent = card, BasicTooltipText = Ui.Tip(ProgTip) };
            Money(card, Loc.T("history.money.wallet"), (long)Math.Round(w.Gold * 10000), Loc.T("history.money.wallet.tip"));
            Money(card, Loc.T("history.money.mats"), w.MaterialsCopper, Loc.T("history.money.mats.tip"));
            if (w.GatesPossible > 0)
                new Badge(Loc.F("history.gates", w.GatesDone, w.GatesPossible), w.GatesDone >= w.GatesPossible ? Theme.Good : Theme.Warn)
                {
                    Parent = card, BasicTooltipText = Ui.Tip(Loc.T("history.gates.tip")),
                };
        }

        // "Wallet: + 1g 20s", the sign before the coins.
        private static void Money(Container parent, string name, long copper, string tip)
        {
            Piece(parent, name + ":").BasicTooltipText = Ui.Tip(tip);
            if (copper == 0) { Ui.Word(parent, "0", Theme.Muted); return; }
            Ui.Word(parent, copper > 0 ? "+" : "-", copper > 0 ? Theme.Good : Theme.Bad);
            Ui.Coins(parent, Math.Abs(copper), big: true).BasicTooltipText = Ui.Tip(tip);
        }

        private static Label Piece(Container parent, string text) => Ui.SummaryLabel(parent, text);

        /// <summary>Disposes the tab.</summary>
        public void Dispose() => _root.Dispose();
    }
}
