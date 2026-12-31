// Floating waypoint window opened by a guide's "Pop up window with WP" button.
// One window, refilled with the Daily or Weekly waypoints of the topic on every open.
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using LLLA.Core;

namespace LLLA.UI
{
    /// <summary>
    /// The small floating window a guide's "Pop up window with WP" button opens: Daily and Weekly buttons, then one row per waypoint
    /// with its copy button and "map: vendor, vendor". It stays open during play; one window, refilled on every open.
    /// </summary>
    internal sealed class WpPopup
    {
        private StandardWindow _win;
        private FlowPanel _list;
        private StandardButton _dailyBtn, _weeklyBtn;
        private GuideTopic _topic;
        private Panel _tint;
        // The colours of the legendary whose guide opened the window, for every refill (the Daily / Weekly clicks too).
        private System.Func<System.IDisposable> _look = () => null;
        private int _w;

        /// <summary>Opens the window for <paramref name="topic"/> on the Daily list and brings it to the front; builds it on first use.</summary>
        /// <param name="topic">The guide topic whose waypoints the window lists.</param>
        /// <param name="look">Opens the colours of the guide's legendary (<see cref="SetSwap.Look"/>); null for the window's own.</param>
        public void Show(GuideTopic topic, System.Func<System.IDisposable> look = null)
        {
            if (_win == null) Build();
            _topic = topic;
            _look = look ?? (() => null);
            _win.Title = topic.Title;
            Fill(true);
            _win.Show();
            _win.BringWindowToFront();
        }

        /// <summary>Creates the window, the Daily / Weekly buttons and the list.</summary>
        private void Build()
        {
            _win = PopupWindow.Create("WpPopup", new Point(470, 560), new Point(200, 200));
            _tint = PopupWindow.Tint(_win);
            var bar = new FlowPanel { Parent = _win, Width = _win.ContentRegion.Width, Height = 34, FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(8, 0), OuterControlPadding = new Vector2(8, 2) };
            _dailyBtn = new StandardButton { Parent = bar, Text = Loc.T("wp.daily"), Width = 100, BasicTooltipText = Loc.T("wp.daily.tip") };
            _weeklyBtn = new StandardButton { Parent = bar, Text = Loc.T("wp.weekly"), Width = 100, BasicTooltipText = Loc.T("wp.weekly.tip") };
            _dailyBtn.Click += (s, e) => Fill(true);
            _weeklyBtn.Click += (s, e) => Fill(false);
            _list = new FlowPanel
            {
                Parent = _win, Location = new Point(0, 38), Size = new Point(_win.ContentRegion.Width, _win.ContentRegion.Height - 38), CanScroll = true,
                FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 4), OuterControlPadding = new Vector2(8, 2),
            };
            _w = _list.Width - Ui.ScrollW - 16;
        }

        /// <summary>Fills the list with the waypoints of the daily or weekly vendors of the current topic.</summary>
        private void Fill(bool daily)
        {
            using (_look())
            {
                _tint.BackgroundColor = Theme.Shade;
                FillInLook(daily);
            }
        }

        private void FillInLook(bool daily)
        {
            _dailyBtn.Enabled = !daily;
            _weeklyBtn.Enabled = daily;
            _win.Subtitle = daily ? Loc.T("wp.daily") : Loc.T("wp.weekly");
            _list.ClearChildren();
            var entries = WpList.For(_topic, daily);
            if (entries.Count == 0)
                new Label { Parent = _list, Width = _w, Height = 24, Text = Loc.T("wp.none"), Font = Theme.SmallFont, TextColor = Theme.Muted };
            foreach (var e in entries)
            {
                var row = new FlowPanel { Parent = _list, Width = _w, HeightSizingMode = SizingMode.AutoSize, FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(8, 0) };
                var btn = new FlowPanel { Parent = row, Width = LinkButtons.BtnW, HeightSizingMode = SizingMode.AutoSize };
                LinkButtons.AddWp(btn, e.Code, e.Name);
                new Label
                {
                    Parent = row, Width = _w - LinkButtons.BtnW - 8, AutoSizeHeight = true, WrapText = true, Font = Theme.SmallFont, TextColor = Theme.Text,
                    Text = e.Map + ": " + string.Join(", ", e.Npcs), BasicTooltipText = e.Name + "\n" + e.Code,
                };
            }
        }

        /// <summary>Disposes the window if it was built.</summary>
        public void Dispose() => _win?.Dispose();
    }
}
