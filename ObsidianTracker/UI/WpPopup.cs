// Floating waypoint window opened by a guide's "Pop up window with WP" button.
// One window, refilled with the Daily or Weekly waypoints of the topic on every open.
using Blish_HUD;
using Blish_HUD.Content;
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
        private int _w;

        /// <summary>Opens the window for <paramref name="topic"/> on the Daily list and brings it to the front; builds it on first use.</summary>
        public void Show(GuideTopic topic)
        {
            if (_win == null) Build();
            _topic = topic;
            _win.Title = topic.Title;
            Fill(true);
            _win.Show();
            _win.BringWindowToFront();
        }

        /// <summary>Creates the window, the Daily / Weekly buttons and the list.</summary>
        private void Build()
        {
            _win = new StandardWindow(
                AsyncTexture2D.FromAssetId(155985),
                new Rectangle(40, 26, 913, 691),
                new Rectangle(44, 34, 905, 679),
                new Point(470, 560))
            {
                Parent = GameService.Graphics.SpriteScreen,
                Location = new Point(200, 200),
                SavesPosition = true,
                Id = ModuleIds.Window("WpPopup"),
            };
            new Panel { Parent = _win, Location = new Point(-8, -8), Size = _win.ContentRegion.Size + new Point(16, 16), BackgroundColor = Theme.Shade };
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
                var btn = new FlowPanel { Parent = row, Width = TodayView.BtnW, HeightSizingMode = SizingMode.AutoSize };
                TodayView.AddWp(btn, e.Code, e.Name);
                new Label
                {
                    Parent = row, Width = _w - TodayView.BtnW - 8, AutoSizeHeight = true, WrapText = true, Font = Theme.SmallFont, TextColor = Theme.Text,
                    Text = e.Map + ": " + string.Join(", ", e.Npcs), BasicTooltipText = e.Name + "\n" + e.Code,
                };
            }
        }

        /// <summary>Disposes the window if it was built.</summary>
        public void Dispose() => _win?.Dispose();
    }
}
