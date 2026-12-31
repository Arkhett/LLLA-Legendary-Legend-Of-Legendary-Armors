// Today tab: draws one task card with its time grid and buttons.
using System;
using System.Collections.Generic;
using System.Linq;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using LLLA.Core;

namespace LLLA.UI
{
    internal sealed partial class TodayView
    {
        // Longest "what to do" text of a daily step on its card; the tooltip has all of it.
        private const int StepHowChars = 110;

        private static Color ColorOf(TaskStatus s)
        {
            switch (s)
            {
                case TaskStatus.Done: return Theme.Good;
                case TaskStatus.Pending: return Theme.Warn;
                case TaskStatus.NotNeeded: return Theme.Muted;
                default: return new Color(255, 150, 80);
            }
        }

        private void AddRow(TodayRow r)
        {
            var t = r.Task;
            var of = _of[r];
            var color = ColorOf(r.Status);
            var done = r.Status == TaskStatus.Done || r.Status == TaskStatus.NotNeeded;
            var card = new Card
            {
                Parent = _list, Width = _rowW, HeightSizingMode = SizingMode.AutoSize, Stripe = color,
                FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 4), OuterControlPadding = new Vector2(Inner, 6),
            };
            if (_model.More.Count > 0 && SetSwap.Unify()) SetTags.Tint(card, of);
            var line = new FlowPanel
            {
                Parent = card, Width = _rowW - 2 * Inner, HeightSizingMode = SizingMode.AutoSize,
                FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(ColGap, 0),
            };

            var status = Column(line, _statusW);
            new Badge(r.StatusLabel, color) { Parent = status, BasicTooltipText = r.Detail != "" ? Ui.Tip(r.Detail) : null };
            var d = ShortDetail(r);
            if (d != "") new Label { Parent = status, Width = _statusW, AutoSizeHeight = true, WrapText = true, Text = d, Font = Theme.TinyFont, TextColor = Theme.Muted, BasicTooltipText = r.Detail != "" ? Ui.Tip(r.Detail) : null };

            var task = Column(line, _taskW);
            _here.Add((t, new Badge(Loc.T("today.youAreHere"), Theme.Accent) { Parent = task, Visible = t.IsOn(_mapId), BasicTooltipText = Loc.T("today.youAreHere.tip") }));
            var tip = Join(t.Get, t.NeedAll, t.Where, t.How,t.Takes != null ? Loc.F("today.takes.tip", t.Takes) : null);
            ItemText.Block(task, _taskW, t.Task, Theme.BodyFont, done ? Theme.Muted : Theme.TitleC, tip);
            var reward = RewardText(t);
            if (reward != "")
                ItemText.Block(task, _taskW, reward, Theme.SmallFont, done ? Theme.Muted : Theme.Accent, tip);
            if (t is StepTask) ItemText.Block(task, _taskW, Text.Cut(t.How, StepHowChars), Theme.SmallFont, done ? Theme.Muted : Theme.Text, tip);

            if (of.Count > 1) SetTags.Add(task, _taskW, of);

            AddTimeGrid(Column(line, _nextW), t, of);

            // Two or more waypoints (one per run, in run order): WPs down the left, Wiki / Done / Untrack down the right,
            // each line as tall as a time grid line so every WP sits level with its run's name.
            var wps = new[] { (t.Wp, t.WpName), (t.Wp2, t.Wp2Name), (t.Wp3, t.Wp3Name) }.Where(w => !string.IsNullOrEmpty(w.Item1)).ToList();
            bool paired = wps.Count >= 2;
            var buttons = new FlowPanel
            {
                Parent = line, Width = _btnPanelW, HeightSizingMode = SizingMode.AutoSize,
                FlowDirection = paired ? ControlFlowDirection.SingleLeftToRight : ControlFlowDirection.LeftToRight, ControlPadding = new Vector2(BtnGap, 4),
            };
            // ticked only when it is for every set of the row
            var ticks = of.Select(m => m.Ticks != null && m.Ticks.TryGetValue(t.Id, out var v) ? v : null).Distinct().ToList();
            var tick = ticks.Count == 1 ? ticks[0] : null;
            var right = new List<Action<Container>>();
            if (!string.IsNullOrEmpty(t.Link)) right.Add(p => LinkButtons.Button(p, Loc.T("links.wiki"), t.Link, () => LinkButtons.OpenLink(t.Link)));
            right.Add(p => LinkButtons.Button(p, tick == TrackerState.TickDone ? Loc.T("today.undo") : Loc.T("status.done"), Loc.T("today.markDone"), () => _onTick(of, t.Id, tick == TrackerState.TickDone ? null : TrackerState.TickDone), tick == TrackerState.TickDone ? null : Theme.CheckIcon));
            right.Add(p => LinkButtons.Button(p, tick == TrackerState.TickSkip ? Loc.T("today.track") : Loc.T("today.untrack"), tick == TrackerState.TickSkip ? Loc.T("today.track.tip") : Loc.T("today.untrack.tip"), () => _onTick(of, t.Id, tick == TrackerState.TickSkip ? null : TrackerState.TickSkip)));
            if (paired)
            {
                // Two stacked columns side by side, with the time grid's line pitch (GridRowH + the 3 px Column gap).
                FlowPanel Stack() => new FlowPanel
                {
                    Parent = buttons, Width = LinkButtons.BtnW, HeightSizingMode = SizingMode.AutoSize,
                    FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 3),
                };
                var left = Stack();
                var rightCol = Stack();
                foreach (var w in wps) LinkButtons.AddWp(left, w.Item1, w.Item2);
                foreach (var add in right) add(rightCol);
                foreach (var b in left.Children.Concat(rightCol.Children)) b.Height = GridRowH;
            }
            else
            {
                foreach (var w in wps) LinkButtons.AddWp(buttons, w.Item1, w.Item2);
                foreach (var add in right) add(buttons);
                // The Provisioner Token task also opens the prices window, from a line of its own as wide as two buttons side by side.
                if (t.Mat == "tokens")
                    new StandardButton { Parent = buttons, Text = Loc.T("provisioner.shop"), Width = Ui.FitW(Loc.T("provisioner.shop"), 2 * LinkButtons.BtnW + BtnGap), BasicTooltipText = Ui.Tip(Loc.T("provisioner.shop.tip")) }
                        .Click += (s, e) => _onTrade(new[] { VendorLine.ShopKey });
            }

            foreach (var s in r.Subs)
            {
                var sub = new FlowPanel
                {
                    Parent = card, Width = _rowW - 2 * Inner, HeightSizingMode = SizingMode.AutoSize,
                    FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(6, 0),
                };
                Ui.Spacer(sub, _statusW + ColGap - 6 - 22);
                Ui.CheckIcon(sub, s.Done, 16, dimNo: true);
                new Label
                {
                    Parent = sub, Width = _taskW + _nextW, AutoSizeHeight = true, WrapText = true, Font = Theme.SmallFont,
                    Text = s.Title + (string.IsNullOrEmpty(s.Progress) ? "" : "   " + s.Progress),
                    TextColor = s.Done ? Theme.Muted : Theme.Text,
                };
            }
        }

        /// <summary>
        /// The time cell as a small grid with a muted key column of the same width on every card:
        /// one "Starts" (or run name) line per run with the start time and the countdown in their own columns,
        /// or a "When" line with the time note; for a daily step the daily achievement and the map; then "Takes", then "Notify" with the ON/OFF toggle on timed tasks.
        /// ON shows an on-screen notice 5 min before each start and at the start.
        /// </summary>
        private void AddTimeGrid(Container parent, TodayTask t, List<TrackerModel> of)
        {
            int valueW = _nextW - _keyW;
            var runs = Today.Runs(t, DateTime.UtcNow).ToList();
            if (runs.Count > 0)
            {
                var lines = new List<(Label, Label, Label)>();
                foreach (var _ in runs)
                {
                    var (row, key) = GridRow(parent, Loc.T("today.starts"));
                    var time = new Label { Parent = row, Width = _timeW, Height = GridRowH, VerticalAlignment = VerticalAlignment.Middle, Font = Theme.BodyFont };
                    var inText = new Label { Parent = row, Width = valueW - _timeW, Height = GridRowH, VerticalAlignment = VerticalAlignment.Middle, Font = Theme.SmallFont };
                    lines.Add((key, time, inText));
                }
                _countdowns.Add((t, lines));
            }
            else if (!string.IsNullOrEmpty(t.TimeNote))
                GridValue(GridRow(parent, Loc.T("today.when")).Row, valueW, t.TimeNote, Theme.Muted);
            if (t is StepTask step)
            {
                if (!string.IsNullOrEmpty(step.Daily)) GridValue(GridRow(parent, Loc.T("today.steps.daily")).Row, valueW, step.Daily, Theme.Text);
                if (!string.IsNullOrEmpty(t.Where)) GridValue(GridRow(parent, Loc.T("today.steps.map")).Row, valueW, t.Where, Theme.Text);
            }
            if (!string.IsNullOrEmpty(t.Takes))
                GridValue(GridRow(parent, Loc.T("today.takes")).Row, valueW, t.Takes, Theme.Text);
            if (t.Schedule == null || t.Schedule.Count == 0) return;
            var on = _notifyOn(of, t.Id);
            var b = new StandardButton
            {
                Parent = GridRow(parent, Loc.T("today.notify")).Row, Text = on ? Loc.T("switch.on") : Loc.T("switch.off"), Width = 56,
                BasicTooltipText = Ui.Tip(Loc.F("today.notify.tip", t.Task)),
            };
            b.Click += (s, e) => _onNotify(of, t.Id, !on);
        }

        private (FlowPanel Row, Label Key) GridRow(Container parent, string key)
        {
            var row = new FlowPanel
            {
                Parent = parent, Width = _nextW, HeightSizingMode = SizingMode.AutoSize,
                FlowDirection = ControlFlowDirection.SingleLeftToRight,
            };
            var k = new Label { Parent = row, Text = key, Width = _keyW, Height = GridRowH, VerticalAlignment = VerticalAlignment.Middle, Font = Theme.SmallFont, TextColor = Theme.Muted };
            return (row, k);
        }

        // A wrapping value; the small top pad puts its first line level with the key, which is centred in a GridRowH line.
        private static void GridValue(Container row, int width, string text, Color color)
        {
            var box = new FlowPanel { Parent = row, Width = width, HeightSizingMode = SizingMode.AutoSize, OuterControlPadding = new Vector2(0, 2) };
            new Label { Parent = box, Width = width, AutoSizeHeight = true, WrapText = true, Text = text, Font = Theme.SmallFont, TextColor = color };
        }

        private static FlowPanel Column(Container parent, int width) => new FlowPanel
        {
            Parent = parent, Width = width, HeightSizingMode = SizingMode.AutoSize,
            FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 3),
        };

        /// <summary>What to take from the reward: the Hero's Choice pick when there is one, else the short reward line.</summary>
        private static string RewardText(TodayTask t)
        {
            if (!string.IsNullOrEmpty(t.Auto?.Pick)) return Loc.F("today.pick", Names.Of(t.Auto.Pick));
            return t.Reward ?? t.Get ?? "";
        }

        /// <summary>The status detail cut to a few words; the full text stays in the tooltip.</summary>
        private static string ShortDetail(TodayRow r)
        {
            if (r.Detail == Today.NotPicked(r.Task.Auto)) return Loc.T("today.notPicked");
            return Text.Cut(r.Detail, 40);
        }

        private static string Join(params string[] parts) => string.Join("\n", parts.Where(p => !string.IsNullOrEmpty(p)));
    }
}
