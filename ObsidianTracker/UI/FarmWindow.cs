// Farm sessions window: the session list and the gold and materials of the picked session.
// Opened from the History tab.
using System;
using System.Collections.Generic;
using System.Linq;
using Blish_HUD;
using Blish_HUD.Content;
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
        private string _group = "All";
        private readonly SortMode _sort = new SortMode();
        // Every session, newest first (the running one on top); the picked one is shown, found again by its start.
        private IList<(FarmRun Run, bool Live)> _sessions = new List<(FarmRun, bool)>();
        private long _pickedStart;
        private FarmRun _run;
        private bool _live;
        private TrackerModel _model;
        // What the window shows; a refresh with the same key changes nothing and skips the rebuild.
        private string _key = "";

        /// <summary>True while the window is open.</summary>
        public bool Visible => _win != null && _win.Visible;

        /// <summary>Opens the window on the newest session. <paramref name="sessions"/>: newest first, the running one (Live) on top; empty = none yet.</summary>
        public void Show(IList<(FarmRun Run, bool Live)> sessions, TrackerModel model)
        {
            if (_win == null) Build();
            _pickedStart = sessions.Count > 0 ? sessions[0].Run.StartMs : 0;
            Refresh(sessions, model);
            _win.Show();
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
            _win = new StandardWindow(
                AsyncTexture2D.FromAssetId(155985),
                new Rectangle(40, 26, 913, 691),
                new Rectangle(44, 34, 905, 679),
                new Point(1080, 700))
            {
                Parent = GameService.Graphics.SpriteScreen,
                Title = "Farm sessions",
                Location = new Point(420, 160),
                SavesPosition = true,
                Id = ModuleIds.Window("FarmSession"),
            };
            new Panel { Parent = _win, Location = new Point(-8, -8), Size = _win.ContentRegion.Size + new Point(16, 16), BackgroundColor = Theme.Shade };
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
            _run = pick.Run;
            _live = pick.Live;
            var key = KeyOf();
            if (key == _key) return;
            _key = key;
            DrawNav();
            _body.ClearChildren();
            if (_run == null)
            {
                _win.Subtitle = "";
                Ui.Cell(_body, _w, "No farming session yet: press Start farming, farm, then Stop farming to see what it gave.", Theme.Muted, big: true);
                return;
            }
            var tz = _model?.Tz ?? TimeZoneInfo.Local;
            var mins = (long)(_run.Hours * 60);
            var span = (mins / 60) + "h " + (mins % 60).ToString("00") + "m";
            _win.Subtitle = _live ? "running" : Time.Local(Time.FromUnixMs(_run.EndMs), tz, "ddd dd MMM HH:mm");

            // Gold block: kept apart from the materials list.
            Ui.Title(_body, "Gold", _w);
            Ui.Cell(_body, _w, (_live ? "Running for " + span + " (since " : "Lasted " + span + " (")
                + Time.Local(Time.FromUnixMs(_run.StartMs), tz, "HH:mm") + (_live ? ")" : " - " + Time.Local(Time.FromUnixMs(_run.EndMs), tz, "HH:mm") + ")"), Theme.Muted);
            var stats = Ui.Row(_body, _w);
            int statW = (_w - 3 * Ui.ColGap) / 4;
            Stat(stats, statW, "Total value", (long)Math.Round(_run.Gold * 10000), "Wallet gold change plus the materials gained at buy-order prices.");
            Stat(stats, statW, "Gold per hour", (long)Math.Round(_run.GoldPerHour * 10000), "Total value divided by the session time (0 under a minute).");
            Stat(stats, statW, "Wallet gold change", _run.Copper, "Coins in the wallet at the end minus at the start.");
            Stat(stats, statW, "Materials (buy orders)", _run.ValueCopper, "Materials gained, valued at what buy orders pay for them now.");

            // Materials block: the Materials tab's filters and sort.
            Ui.Title(_body, "Materials gained", _w);
            // Quantities only: Buy is a plain filter, no price switch.
            var bar = GroupBar.Create(_body, _w, MaterialsView.Groups, () => _group, g => { _group = g; Redraw(); }, true, prices: false);
            SortButton.Add(bar, _sort, () => Redraw());

            var byName = (_model?.Mats ?? new List<MaterialRow>()).GroupBy(m => m.Name).ToDictionary(x => x.Key, x => x.First());
            var rows = _run.Gains.Select(g => (Name: g.Key, Gained: g.Value, Mat: byName.TryGetValue(g.Key, out var m) ? m : null))
                .Where(r => _group == "All" || r.Mat?.Def.Group == _group)
                .OrderBy(r => GroupIndex(r.Mat)).ThenByDescending(r => r.Gained)
                .ToList();
            rows = _sort.Apply(rows, r => r.Gained, r => Value(r.Gained, r.Mat), r => r.Name);
            if (rows.Count == 0)
            {
                Ui.Cell(_body, _w, _run.Gains.Count == 0 ? "No materials gained" + (_live ? " yet (the API lags a few minutes)." : ".") : "Nothing from this group.", Theme.Muted);
                return;
            }

            // icon | Material | Gained | Buy order (each) | Value | Group + TP Wiki Guide
            ItemUi.TailWidths(out var groupW, out var tailW);
            var cols = Ui.Columns(_w - 16 - ItemUi.IconCellW - tailW - 2 * Ui.ColGap, 40, 14, 23);
            TableHead.Add(_body, _w, cols, new[] { "Material", "Gained", "Buy order (each)", "Value" }, tailW, "Group");
            foreach (var r in rows)
            {
                var m = r.Mat;
                var row = Ui.RowCard(_body, _w, m != null ? Theme.Group(m.Def.Group) : (Color?)null);
                if (m != null)
                {
                    ItemUi.Icon(row, _model, m);
                    ItemUi.Name(row, cols[0], _model, m);
                }
                else
                {
                    new Panel { Parent = row, Width = ItemUi.IconCellW, Height = ItemUi.IconSize };
                    Ui.Cell(row, cols[0], r.Name, Theme.TitleC);
                }
                Ui.Cell(row, cols[1], "+" + Text.N(r.Gained), Theme.Good, big: true);
                if (m != null && m.Tradable && m.Buy.HasValue) Ui.CoinCell(row, cols[2], m.Buy);
                else Ui.Cell(row, cols[2], "not tradable", Theme.Muted);
                var value = Value(r.Gained, m);
                if (value > 0) Ui.CoinCell(row, cols[3], (long)value);
                else Ui.Cell(row, cols[3], "-", Theme.Muted);
                ItemUi.GroupTail(row, groupW, tailW, m);
            }
        }

        /// <summary>The session list: "Running now" on top while one runs, then each finished one by its start (newest first); the shown one is greyed out.</summary>
        private void DrawNav()
        {
            _nav.ClearChildren();
            Ui.SmallHead(_nav, NavW - 8, "Sessions (last " + FarmLog.MaxRuns + ")");
            var tz = _model?.Tz ?? TimeZoneInfo.Local;
            foreach (var (run, live) in _sessions)
            {
                var start = run.StartMs;
                var b = new StandardButton
                {
                    Parent = _nav, Width = NavW - 8, Enabled = run != _run,
                    Text = live ? "Running now" : Time.Local(Time.FromUnixMs(start), tz, "ddd dd MMM HH:mm"),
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

        private static double Value(long gained, MaterialRow m) => m != null && m.Tradable && m.Buy.HasValue ? gained * (double)m.Buy.Value : 0;

        private static int GroupIndex(MaterialRow m)
        {
            var i = m == null ? -1 : Array.IndexOf(MaterialsView.Groups, m.Def.Group);
            return i < 0 ? int.MaxValue : i;
        }

        /// <summary>Disposes the window.</summary>
        public void Dispose() => _win?.Dispose();
    }
}
