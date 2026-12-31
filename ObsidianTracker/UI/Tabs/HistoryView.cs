// History tab: the day list and the progress chart.
// Also holds the farming session line with its Start / Stop and Latest farm session buttons.
using System;
using System.Collections.Generic;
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
    internal sealed partial class HistoryView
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
        /// <summary>All tracked sets while the tab shows them at once ("Unify all tracked legendary tabs"), else null.</summary>
        private List<TrackerModel> _models;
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
            _models = null;
            if (_day != null && !model.Days.Concat(model.SharedDays).Any(d => d.Day == _day)) _day = null;
            Redraw();
        }

        private void Pick(string day)
        {
            _day = day == _model?.Day ? null : day;
            Redraw();
        }

        /// <summary>The "Farm only this piece" piece, or null for the full set.</summary>
        private Piece Only => _model == null ? null : OnlyOf(_model);

        private static Piece OnlyOf(TrackerModel M) => M.OnlyPiece == null ? null : M.Req.Pieces.FirstOrDefault(p => p.Slot == M.OnlyPiece);

        /// <summary>A day's progress: the full set, or the focused piece alone.</summary>
        private double Prog(DaySnapshot s) => Prog(_model, s);

        private static double Prog(TrackerModel M, DaySnapshot s)
        {
            var only = OnlyOf(M);
            return only == null ? History.SetProgress(s, M.Omitted) : History.PiecePct(M, only, s);
        }

        // A day's progress as text: "-" for a shared day, which has no progress of this set.
        private static string PctOf(TrackerModel M, DaySnapshot s) => s.Shared ? "-" : History.Pct(Prog(M, s));

        // The day before s among days of its own kind: own days compare with own days, shared ones with shared ones.
        private static DaySnapshot BeforeOf(TrackerModel M, DaySnapshot s) => History.Before(s.Shared ? M.SharedDays : M.Days, s.Day);

        // "full set" or "Chest"
        private string Target => Only == null ? History.SetText("history.target.set", _model) : Words.Slot(Only.Slot);

        private string ProgTip => _model == null ? SetTip : ProgTipOf(_model);

        private static string ProgTipOf(TrackerModel M) => OnlyOf(M) is Piece only ? Loc.F("history.progTip.only", Words.Slot(only.Slot)) : History.SetText("history.setTip", M);

        private void Redraw()
        {
            if (_models != null) { DrawAll(); return; }
            using (SetSwap.Look(_model)) DrawInLook();
        }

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

            // day list: today first, then older days, then the shared days from before this set was tracked
            var list = days.Concat(M.SharedDays).ToList();
            var picked = list.FirstOrDefault(x => x.Day == (_day ?? M.Day)) ?? today;
            ScrollHold.Clear(_days);
            foreach (var s in list)
            {
                var before = s.Shared ? null : History.Before(days, s.Day);
                var label = s.Day == M.Day ? Loc.T("history.todayLive") : History.DayLabel(s.Day, false);
                var b = new StandardButton
                {
                    Parent = _days, Width = ListW - Ui.ScrollW, Text = label, Enabled = s != picked,
                    BasicTooltipText = Loc.F("history.day.tip", History.DayLabel(s.Day), Only == null ? Loc.T("history.set") : Words.Slot(Only.Slot), PctOf(M, s),
                                          before != null ? Loc.F("history.day.delta", History.Delta(Prog(s) - Prog(before))) : ""),
                };
                var day = s.Day;
                b.Click += (o, e) => Pick(day);
            }
            DrawChart(days, picked);
            ShowDay(picked, BeforeOf(M, picked));
        }

        // Progress over the days, oldest left, under the day list; the picked day is lit and a click on a bar picks its day.
        private void DrawChart(IList<DaySnapshot> newestFirst, DaySnapshot picked)
        {
            _chart.ClearChildren();
            var old = newestFirst.Reverse().ToList();
            var title = Loc.F("history.chart.title", Only == null ? Loc.T("history.set") : Words.Slot(Only.Slot));
            new Label
            {
                Parent = _chart, Location = new Point(0, 0), Width = ListW, Height = 16, Font = Theme.SmallFont, TextColor = Theme.Head,
                Text = title, BasicTooltipText = Ui.Tip(title + "\n" + ProgTip),
            };
            var tips = old.Select(s => History.DayLabel(s.Day) + ": " + History.Pct(Prog(s))).ToList();
            var chart = Ui.Chart(_chart, ListW - 4, ChartH - 18, old.Select(Prog).ToList(), tips, old.IndexOf(picked), Theme.Accent, History.Pct, i => Pick(old[i].Day));
            chart.Top = 18;
            if (old.Count < 2)
                new Label { Parent = _chart, Location = new Point(0, 40), Width = ListW, Height = 40, WrapText = true, Font = Theme.SmallFont, TextColor = Theme.Muted,
                            Text = Loc.T("history.chart.wait") };
        }

        private static Label Piece(Container parent, string text) => Ui.SummaryLabel(parent, text);

        /// <summary>Disposes the tab.</summary>
        public void Dispose() => _root.Dispose();
    }
}
