// Timegate Plan tab: the bottleneck headline and the time-gated resources.
// Drawn from Views.Timegates by the main window part of the module.
using System.Collections.Generic;
using System.Linq;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using LLLA.Core;

namespace LLLA.UI
{
    /// <summary>
    /// The Timegate Plan tab: a headline card with the bottleneck, each time-gated resource as a row card
    /// (progress bar, the player's pace, days left in a coloured pill, a Track/Untrack button that moves it down the list).
    /// </summary>
    internal sealed class TimegateView
    {
        private readonly FlowPanel _root;
        private readonly int _w;
        private readonly System.Action<IList<TrackerModel>> _onReset;
        private readonly System.Action<IList<(TrackerModel M, string Key)>, bool> _onLast;
        // The sets the tab covers: the shown one, or all of them with "Unify all tracked legendary tabs".
        private List<TrackerModel> _models = new List<TrackerModel>();
        // The reset button's first click arms it until this time; a second click before then resets.
        private System.DateTime _armedUntil;

        /// <summary>Builds the tab in <paramref name="parent"/> with a waiting note until the first model arrives; <paramref name="onReset"/> runs on a confirmed "Reset timegate progress" with the sets shown,
        /// <paramref name="onLast"/> on Untrack (each set of the row with its material key, true) and Track (the same, false); it must redraw the tab.</summary>
        public TimegateView(Container parent, System.Action<IList<TrackerModel>> onReset, System.Action<IList<(TrackerModel M, string Key)>, bool> onLast)
        {
            _onLast = onLast;
            _onReset = onReset;
            _root = new FlowPanel
            {
                Parent = parent, Size = parent.ContentRegion.Size,
                FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, Theme.RowGap), CanScroll = true,
            };
            _w = _root.Width - Ui.ScrollW;
            Ui.Cell(_root, _w, Loc.T("tab.waiting"), Theme.Muted, big: true);
        }

        /// <summary>Rebuilds the headline and every row from <paramref name="M"/>.</summary>
        public void Show(TrackerModel M) => Draw(new List<TrackerModel> { M }, Views.Timegates(M), null);

        /// <summary>One plan for every tracked set, from the first one's model: a timegate several have is one row.</summary>
        public void ShowAll(TrackerModel model)
        {
            var models = model.All.ToList();
            var (plan, gates) = Unified.Timegates(models);
            Draw(models, plan, gates);
        }

        // gates: the rows of plan with the sets behind them; null for one set.
        private void Draw(List<TrackerModel> models, TimegatePlan plan, List<UnifiedGate> gates)
        {
            _models = models;
            var M = models[0];
            ScrollHold.Clear(_root);

            // Headline card: bottleneck icon + text in the urgency colour.
            var urg = Theme.Of(plan.Bottleneck?.Urgency ?? Urgency.None);
            var hero = Ui.RowCard(_root, _w, urg);
            hero.Background = Theme.Card;
            hero.OuterControlPadding = new Vector2(12, 10);
            // the bottleneck is one of plan.Rows: a joined one goes with its first set, as its row below
            if (plan.Bottleneck != null) ItemUi.Icon(hero, gates?[plan.Rows.IndexOf(plan.Bottleneck)].First ?? M, plan.Bottleneck.Mat);
            var txt = Ui.Cell(hero, _w - 80, plan.BottleneckText, urg, big: true);
            txt.Font = Theme.SectionFont;
            txt.ShowShadow = true;
            _reset = null;
            if (plan.Rows.Count == 0) return;   // nothing tracked is time-gated: the headline says so
            ResetButton();

            Ui.Title(_root, Loc.T("timegate.title"), _w);
            // icon | Resource | Have / need | Your pace/day | Max (a day, a week) | Days (you) | Days (max) | Limit | Track/Untrack
            var btnW = LinkButtons.BtnW;
            var cols = Ui.Columns(_w - 16 - ItemUi.IconCellW - Ui.ColGap - btnW - Ui.ColGap, 22, 16, 12, 8, 10, 10);
            TableHead.Add(_root, _w, cols, new[] { Loc.T("timegate.col.resource"), Loc.T("timegate.col.have"), Loc.T("timegate.col.pace"), Loc.T("timegate.col.max"), Loc.T("timegate.col.daysYou"), Loc.T("timegate.col.daysMax"), Loc.T("timegate.col.limit") });
            for (var n = 0; n < plan.Rows.Count; n++)
            {
                var r = plan.Rows[n];
                var gate = gates?[n];
                var color = r.Mat.Left <= 0 ? Theme.Good : Theme.Of(r.Urgency);
                var row = Ui.RowCard(_root, _w, color);
                var tip = string.Join("\n", new[] { r.Gate.Gate, r.Gate.Extra, r.Gate.Competes, r.Mat.Def.How }.Where(s => !string.IsNullOrEmpty(s)));
                // A joined row goes with the first set that has it: its prices and keys are that set's.
                var owner = gate?.First ?? M;
                ItemUi.Icon(row, owner, r.Mat);
                var cell = row as Container;
                if (gate != null)
                {
                    SetTags.Tint(row, gate.Of);
                    cell = SetTags.Cell(row, cols[0]);
                }
                ItemUi.Name(cell, cols[0], owner, r.Mat).BasicTooltipText = ItemUi.Tip(owner, r.Mat) + "\n\n" + tip;
                if (gate != null) SetTags.Add(cell, cols[0], gate.Of, i => Ui.Count(gate.Mat.Parts[i].Got, gate.Mat.Parts[i].Full));
                Ui.Bar(row, cols[1] - 10, r.Mat.Pct, color, Ui.Count(r.Mat.Got, r.Mat.Full));
                Ui.Cell(row, cols[2], r.PaceText);
                // a daily and a weekly cap are separate limits, each on its own line
                var caps = new List<string>();
                if (r.Gate.PerDay.HasValue) caps.Add(Loc.F("timegate.max.day", Text.D(r.Gate.PerDay.Value, "0.#")));
                if (r.Gate.PerWeek is double pw) caps.Add(Loc.F("timegate.max.week", Text.D(pw, "0.#")));
                Ui.Cell(row, cols[3], caps.Count > 0 ? string.Join("\n", caps) : "-", Theme.Muted);
                var days = new FlowPanel { Parent = row, Width = cols[4], HeightSizingMode = SizingMode.AutoSize };
                new Badge(r.DaysYouText, color) { Parent = days };
                Ui.Cell(row, cols[5], r.DaysMaxText, Theme.Muted);
                Ui.Cell(row, cols[6], r.Gate.Gate, Theme.Muted, tip);
                LinkButtons.Button(row, r.Last ? Loc.T("today.track") : Loc.T("today.untrack"), r.Last ? Loc.T("timegate.track.tip") : Loc.T("timegate.untrack.tip"), () => Move(r, gate?.Keys ?? new List<(TrackerModel, string)> { (M, r.Gate.Key) }));
            }
        }

        /// <summary>Track or Untrack pressed: the row changes place and the list keeps its scroll position.</summary>
        private void Move(TimegateRow r, List<(TrackerModel, string)> sets)
        {
            var offset = _root.VerticalScrollOffset;
            _onLast(sets, !r.Last);
            _root.RecalculateLayout();
            Ui.ScrollTo(_root, offset);
        }

        private StandardButton _reset;

        /// <summary>Once a second: an armed reset button that was not clicked again in time goes back to its normal text.</summary>
        public void Tick()
        {
            if (_reset == null || _armedUntil == default || System.DateTime.UtcNow < _armedUntil) return;
            _armedUntil = default;
            _reset.Text = ResetText;
        }

        private static string ResetText => Loc.T("timegate.reset");
        private static string ConfirmText => Loc.T("timegate.reset.confirm");

        /// <summary>
        /// "Reset timegate progress": the first click asks for a second within 5 seconds; the second makes the pace and days count
        /// only refreshes from now on, for the sets shown.
        /// </summary>
        private void ResetButton()
        {
            _armedUntil = default;   // a new button starts unarmed, as its text says
            var b = _reset = new StandardButton
            {
                Parent = _root, Text = ResetText, Width = 220,
                BasicTooltipText = _models.Count > 1 ? Loc.T("timegate.reset.tip.all") : Loc.T("timegate.reset.tip"),
            };
            b.Click += (s, e) =>
            {
                var now = System.DateTime.UtcNow;
                if (now < _armedUntil) { _armedUntil = default; b.Text = ResetText; _onReset?.Invoke(_models); return; }
                _armedUntil = now.AddSeconds(5);
                b.Text = ConfirmText;
            };
        }

        /// <summary>Disposes the tab's controls.</summary>
        public void Dispose() => _root.Dispose();
    }
}
