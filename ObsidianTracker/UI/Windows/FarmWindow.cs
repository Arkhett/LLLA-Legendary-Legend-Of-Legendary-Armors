// Farm sessions window: the session list and the gold and materials of the picked session.
// Opened from the History tab.
using System;
using System.Collections.Generic;
using System.Linq;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using LLLA.Core;

namespace LLLA.UI
{
    /// <summary>
    /// The History tab's "Latest farm session" window: a list of the sessions on the left (running one, then the last ten finished),
    /// and the picked one (newest at first) as a small Materials tab.
    /// Gold at the top on its own (value, gold per hour, wallet change, materials at buy orders), then the gained materials
    /// with the Materials tab's group filters and Sort button. One window, refilled on every open and while a session runs.
    /// </summary>
    internal sealed class FarmWindow
    {
        private const int NavW = 180;
        private StandardWindow _win;
        private FlowPanel _nav, _body;
        private int _w;
        private string _group = MatGroup.All;
        private readonly SortMode _sort = new SortMode();
        // Every session, newest first (the running one on top); the picked one is shown, found again by its start.
        private IList<(FarmRun Run, bool Live)> _sessions = new List<(FarmRun, bool)>();
        private long _pickedStart;
        private FarmRun _run;
        private bool _live;
        private TrackerModel _model;
        // What the window shows; a refresh with the same key changes nothing and skips the rebuild.
        private string _key = "";
        private TrackerModel _keyModel;

        /// <summary>True while the window is open.</summary>
        public bool Visible => _win != null && _win.Visible;

        /// <summary>Opens the window on the newest session. <paramref name="sessions"/>: newest first, the running one (Live) on top; empty = none yet.</summary>
        public void Show(IList<(FarmRun Run, bool Live)> sessions, TrackerModel model)
        {
            if (_win == null) Build();
            _pickedStart = sessions.Count > 0 ? sessions[0].Run.StartMs : 0;
            Refresh(sessions, model);
            _win.Show();
            _win.BringWindowToFront();
        }

        /// <summary>Refills the window when what it shows changed (a session added, gains, gold, or another minute of a running session).</summary>
        public void Refresh(IList<(FarmRun Run, bool Live)> sessions, TrackerModel model)
        {
            if (_win == null) return;
            _sessions = sessions;
            _model = model;
            Redraw();
        }

        private void Build()
        {
            _win = PopupWindow.Create("FarmSession", new Point(1080, 700), new Point(420, 160));
            _win.Title = Loc.T("farm.title");
            PopupWindow.Tint(_win);
            // Left: one button per session (date and start time); right: the picked session.
            var size = _win.ContentRegion.Size;
            _nav = new FlowPanel
            {
                Parent = _win, Size = new Point(NavW, size.Y), CanScroll = true,
                FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 4), OuterControlPadding = new Vector2(4, 4),
            };
            _body = new FlowPanel
            {
                Parent = _win, Location = new Point(NavW + 6, 0), Size = new Point(size.X - NavW - 6, size.Y), CanScroll = true,
                FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 6), OuterControlPadding = new Vector2(8, 4),
            };
            _w = _body.Width - Ui.ScrollW - 16;
        }

        private string KeyOf()
        {
            var list = string.Join(";", _sessions.Select(s => s.Live + ":" + s.Run.StartMs));
            if (_run == null) return "none|" + list;
            return list + "|" + _live + "|" + _run.StartMs + "|" + _run.EndMs / 60000 + "|" + _run.Copper + "|" + _run.ValueCopper + "|" + _group + "|" + _sort.Mode + "|"
                + string.Join(",", _run.Gains.Select(g => g.Key + "=" + g.Value));
        }

        private void Redraw()
        {
            var pick = _sessions.FirstOrDefault(s => s.Run.StartMs == _pickedStart);
            if (pick.Run == null && _sessions.Count > 0) pick = _sessions[0];
            var before = _run?.StartMs;
            _run = pick.Run;
            _live = pick.Live;
            var key = KeyOf();
            // a new account read brings new prices for the price and value columns
            if (key == _key && ReferenceEquals(_model, _keyModel)) return;
            _key = key;
            _keyModel = _model;
            DrawNav();
            // Another session starts at the top; the same one keeps its place.
            if (_run?.StartMs == before) ScrollHold.Clear(_body); else ScrollHold.Top(_body);
            if (_run == null)
            {
                _win.Subtitle = "";
                Ui.Cell(_body, _w, Loc.T("farm.none"), Theme.Muted, big: true);
                return;
            }
            var tz = _model?.Tz ?? TimeZoneInfo.Local;
            var mins = (long)(_run.Hours * 60);
            var span = Text.Hours(mins);
            _win.Subtitle = _live ? Loc.T("farm.running") : Time.Local(Time.FromUnixMs(_run.EndMs), tz, "ddd dd MMM HH:mm");

            // Gold block: kept apart from the materials list.
            Ui.Title(_body, Loc.T("farm.gold"), _w);
            Ui.Cell(_body, _w, _live ? Loc.F("farm.span.live", span, Time.Local(Time.FromUnixMs(_run.StartMs), tz, "HH:mm"))
                    : Loc.F("farm.span.done", span, Time.Local(Time.FromUnixMs(_run.StartMs), tz, "HH:mm"), Time.Local(Time.FromUnixMs(_run.EndMs), tz, "HH:mm")), Theme.Muted);
            var stats = Ui.Row(_body, _w);
            int statW = (_w - 3 * Ui.ColGap) / 4;
            Stat(stats, statW, Loc.T("farm.total"), (long)Math.Round(_run.Gold * 10000), Loc.T("farm.total.tip"));
            Stat(stats, statW, Loc.T("farm.perHour"), (long)Math.Round(_run.GoldPerHour * 10000), Loc.T("farm.perHour.tip"));
            Stat(stats, statW, Loc.T("farm.wallet"), _run.Copper, Loc.T("farm.wallet.tip"));
            Stat(stats, statW, Loc.T("farm.mats"), _run.ValueCopper, Loc.T("farm.mats.tip"));

            // Materials block: the Materials tab's filters and sort.
            Ui.Title(_body, Loc.T("farm.gained"), _w);
            // Quantities only: Buy is a plain filter, no price switch.
            var bar = GroupBar.Create(_body, _w, MatGroup.Filters, () => _group, g => { _group = g; Redraw(); }, true, prices: false);
            SortButton.Add(bar, _sort, () => Redraw());

            var mats = _model == null ? new List<MaterialRow>() : AllSets.FarmRows(_model);
            var byName = mats.GroupBy(m => m.Def.Name).ToDictionary(x => x.Key, x => x.First());
            var rows = _run.Gains.Select(g => (Mat: byName.TryGetValue(g.Key, out var m) ? m : mats.FirstOrDefault(x => x.Name == g.Key), Gained: g.Value, g.Key))
                .Select(r => (Name: r.Mat?.Name ?? Names.Of(r.Key), r.Gained, r.Mat))
                .Where(r => MatGroup.Shows(_group, r.Mat?.Def.Group))
                .OrderBy(r => GroupIndex(r.Mat)).ThenByDescending(r => r.Gained)
                .ToList();
            rows = _sort.Apply(rows, r => r.Gained, r => Value(r.Gained, r.Mat), r => r.Name);
            if (rows.Count == 0)
            {
                Ui.Cell(_body, _w, _run.Gains.Count == 0 ? (_live ? Loc.T("farm.noGains.live") : Loc.T("farm.noGains")) : Loc.T("farm.noGroup"), Theme.Muted);
                return;
            }

            // icon | Material | Gained | Buy order (each) | Value | Group + TP Wiki Guide
            ItemUi.TailWidths(out var groupW, out var tailW);
            var cols = Ui.Columns(_w - 16 - ItemUi.IconCellW - tailW - 2 * Ui.ColGap, 40, 14, 23);
            TableHead.Add(_body, _w, cols, new[] { Loc.T("farm.col.material"), Loc.T("farm.col.gained"), Loc.T("farm.col.price"), Loc.T("farm.col.value") }, tailW, Loc.T("table.group"));
            foreach (var r in rows)
            {
                var m = r.Mat;
                var row = Ui.RowCard(_body, _w, m != null ? Theme.Group(m.Def.Group) : (Color?)null);
                // The row comes from one of the tracked sets: its prices, keys and guides are that set's.
                var owner = m == null ? _model : _model.All.FirstOrDefault(x => x.Mats.Contains(m)) ?? _model;
                if (m != null)
                {
                    ItemUi.Icon(row, owner, m);
                    ItemUi.Name(row, cols[0], owner, m);
                }
                else
                {
                    new Panel { Parent = row, Width = ItemUi.IconCellW, Height = ItemUi.IconSize };
                    Ui.Cell(row, cols[0], r.Name, Theme.TitleC);
                }
                Ui.Cell(row, cols[1], "+" + Text.N(r.Gained), Theme.Good, big: true);
                if (m != null && m.Tradable && (m.Order ?? m.Buy).HasValue) Ui.CoinCell(row, cols[2], m.Order ?? m.Buy);
                else Ui.Cell(row, cols[2], Loc.T("materials.notTradable"), Theme.Muted);
                var value = Value(r.Gained, m);
                if (value > 0) Ui.CoinCell(row, cols[3], (long)value);
                else Ui.Cell(row, cols[3], "-", Theme.Muted);
                using (SetTags.Guides(new[] { owner })) ItemUi.GroupTail(row, groupW, tailW, m);
            }
        }

        /// <summary>The session list: "Running now" on top while one runs, then each finished one by its start (newest first); the shown one is greyed out.</summary>
        private void DrawNav()
        {
            ScrollHold.Clear(_nav);
            Ui.SmallHead(_nav, NavW - 8, Loc.F("farm.sessions", FarmLog.MaxRuns));
            var tz = _model?.Tz ?? TimeZoneInfo.Local;
            foreach (var (run, live) in _sessions)
            {
                var start = run.StartMs;
                var b = new StandardButton
                {
                    Parent = _nav, Width = NavW - 8, Enabled = run != _run,
                    Text = live ? Loc.T("farm.runningNow") : Time.Local(Time.FromUnixMs(start), tz, "ddd dd MMM HH:mm"),
                    BasicTooltipText = Ui.Tip(run.Summary()),
                };
                b.Click += (s, e) => { _pickedStart = start; Redraw(); };
            }
        }

        /// <summary>A gold tile: small muted caption over big coins; a negative amount gets a minus sign.</summary>
        private static void Stat(Container parent, int width, string caption, long copper, string tip)
        {
            var box = new FlowPanel
            {
                Parent = parent, Width = width, HeightSizingMode = SizingMode.AutoSize, BasicTooltipText = tip,
                FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 2),
            };
            new Label { Parent = box, Width = width, Height = 18, Text = caption, Font = Theme.SmallFont, TextColor = Theme.Muted, BasicTooltipText = tip };
            var coins = new FlowPanel { Parent = box, Width = width, HeightSizingMode = SizingMode.AutoSize, FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(4, 0) };
            if (copper < 0) new Label { Parent = coins, Text = "-", AutoSizeWidth = true, Height = 20, Font = Theme.BodyFont, TextColor = Theme.Bad };
            if (copper == 0) new Label { Parent = coins, Text = "-", AutoSizeWidth = true, Height = 20, Font = Theme.BodyFont, TextColor = Theme.Muted };
            else Ui.Coins(coins, Math.Abs(copper), big: true);
        }

        // the buy order, like the session's Value (FarmSession.Measure), so the rows add up to it
        private static double Value(long gained, MaterialRow m) => m != null && m.Tradable && (m.Order ?? m.Buy) is long o ? gained * (double)o : 0;

        private static int GroupIndex(MaterialRow m)
        {
            var i = m == null ? -1 : Array.IndexOf(MatGroup.Filters, m.Def.Group);
            return i < 0 ? int.MaxValue : i;
        }

        /// <summary>Disposes the window.</summary>
        public void Dispose() => _win?.Dispose();
    }
}
