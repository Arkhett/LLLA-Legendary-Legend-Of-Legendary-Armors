// Main window: the menu, the corner icon, and the refresh button with its renewal times.
using System;
using System.Linq;
using Blish_HUD;
using Blish_HUD.Content;
using Blish_HUD.Controls;
using Blish_HUD.Input;
using Microsoft.Xna.Framework;
using LLLA.Api;
using LLLA.Core;
using LLLA.Sets;
using LLLA.UI;
using Point = Microsoft.Xna.Framework.Point;

namespace LLLA
{
    public partial class LLLAModule
    {
        /// <summary>
        /// The left column: a bordered menu (icon + name per tab, Guides with one sub-item per topic group),
        /// and under it the reset timers, "updated" time and the Update button with a spinner while it runs.
        /// </summary>
        private void BuildNav(GuideBook book)
        {
            var ch = _window.ContentRegion.Height;
            var nav = new Panel
            {
                Parent = _window, Location = new Point(0, 0), Size = new Point(NavW, ch - FooterH),
                ShowBorder = true, Title = Loc.F("main.nav.title", (_session.Req?.Set ?? SetData.LoadSet(_session.Id)).WordLabel), CanScroll = true,
            };
            var menu = new Menu { Parent = nav, Size = nav.ContentRegion.Size, MenuItemHeight = 40, CanSelect = true };
            for (var i = 0; i < TabNames.Length; i++)
                _menuItems.Add(new MenuItem(TabNames[i], i == SettingsTab ? AsyncTexture2D.FromAssetId(SettingsIcon) : GameService.Content.GetRenderServiceTexture(TabIcons[i])) { Parent = menu });
            NavGuides(book);
            _menuItems[GuidesTab].Collapse();
            menu.ItemSelected += OnMenuSelected;

            var foot = new FlowPanel
            {
                Parent = _window, Location = new Point(0, ch - FooterH + 8), Size = new Point(NavW, FooterH - 8),
                FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 6), OuterControlPadding = new Vector2(8, 4),
            };
            _resets = new Label { Parent = foot, Width = NavW - 16, AutoSizeHeight = true, WrapText = true, Font = Theme.SmallFont, TextColor = Theme.Muted, Text = "" };
            _updated = new Label { Parent = foot, Width = NavW - 16, AutoSizeHeight = true, WrapText = true, Font = Theme.SmallFont, TextColor = Theme.Muted, Text = Loc.T("main.notRead") };
            var line = new FlowPanel { Parent = foot, Width = NavW - 16, Height = 34, FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(8, 0) };
            _refresh = new StandardButton { Text = Loc.T("main.update"), Width = 120, Parent = line, BasicTooltipText = Ui.Tip(Loc.T("main.update.tip")) };
            _refresh.Click += OnRefreshClick;
            _spinner = new LoadingSpinner { Parent = line, Size = new Point(30, 30), Visible = false };
        }

        /// <summary>The Guides sub-items: one per topic group of <paramref name="book"/>, or per legendary (in its colour) in the merged guides.</summary>
        private void NavGuides(GuideBook book)
        {
            var guides = _menuItems[GuidesTab];
            foreach (var old in guides.Children.ToList()) old.Dispose();
            if (book == null) return;
            foreach (var head in book.Topics.Where(t => !string.IsNullOrEmpty(t.Head)).GroupBy(t => t.Head))
            {
                var item = new MenuItem(head.Key) { Parent = guides };
                if (head.First().Owner != null) item.TextColor = SetTags.ColorOfRow(head.First().Owner);
            }
        }

        /// <summary>Once a second: reset timers, "updated" time, spinner, menu badges (text only, nothing rebuilt).</summary>
        private void TickNav(DateTime now)
        {
            _resets.Text = Loc.F("main.resets", Text.Until((Time.NextDailyReset(now) - now).TotalMilliseconds), Text.Until((Time.NextWeeklyReset(now) - now).TotalMilliseconds));
            _updated.Text = _model == null ? Loc.T("main.notRead") : Loc.F("main.updated", Ago(now - _dataUtc), _model.Saved ? Loc.T("main.savedCopy") : RenewText(now));
            // a saved copy was not read live: no tooltip says it was
            _updated.BasicTooltipText = _model == null || _model.Saved ? null : Ui.Tip(RenewTooltip(now));
            _spinner.Visible = _loop.Running;
#if DEBUG
            if (LayoutCheck.On)
                foreach (var w in GameService.Graphics.SpriteScreen.Children.OfType<WindowBase2>().Where(w => w.Visible && w.Id != null && w.Id.StartsWith(ModuleIds.Namespace, StringComparison.Ordinal)).ToList())
                    LayoutCheck.Run(w);
#endif
            if (_model == null) return;
            var (pending, now_) = Today.Badge(_model, now);
            var text = pending > 0 ? TabNames[TodayTab] + "  (" + pending + ")" : TabNames[TodayTab];
            if (_menuItems[TodayTab].Text != text) _menuItems[TodayTab].Text = text;
            _menuItems[TodayTab].TextColor = now_ > 0 ? Theme.Good : (pending > 0 ? Theme.Warn : Theme.Text);
        }

        /// <summary>Corner icon clicked: opens or closes the main window.</summary>
        private void OnCornerIconClick(object sender, MouseEventArgs e) => ToggleMain();

        /// <summary>Opens or closes the main window; opening it also starts an account read, unless one is running.</summary>
        private void ToggleMain()
        {
            if (_window == null) return;
            var opening = !_window.Visible;
            _window.ToggleWindow();
            if (opening) _loop.Start();
        }

        /// <summary>"Guide" in the Provisioner Token window: the main window, opened if needed, at the token guide.</summary>
        private void ShowTokensGuide()
        {
            if (_window == null) return;
            if (!_window.Visible) ToggleMain();
            _window.BringWindowToFront();
            ItemUi.OpenGuide("tokens", null);
        }

        /// <summary>Starts an update of the account data.</summary>
        private void OnRefreshClick(object sender, MouseEventArgs e) => _loop.Start();

        /// <summary>
        /// Most account parts are read live on every update; a few the API renews only every few minutes, and Blish HUD keeps
        /// those answers until then. The footer names the soonest one, the tooltip lists them all.
        /// </summary>
        private string RenewText(DateTime now)
        {
            if (_renewals.Count == 0) return "";
            var text = "\n" + RenewLine(_renewals[0], now);
            // Meta tasks on Today are done once their chest is in the map chests list, which the API renews far less often.
            var chests = _renewals.FirstOrDefault(r => r.MapChests);
            if (chests != null && chests != _renewals[0])
                text += "\n" + Loc.F("main.chests", Math.Max(1, (int)Math.Round(chests.Every.TotalMinutes)));
            return text;
        }

        /// <summary>Tooltip of the "updated" label: every renewal line, or a note that all is read live.</summary>
        private string RenewTooltip(DateTime now) =>
            _renewals.Count == 0 ? Loc.T("main.renew.none")
                : Loc.T("main.renew.except") + "\n" + string.Join("\n", _renewals.Select(r => RenewLine(r, now)));

        /// <summary>One renewal line: the part's name, its renewal interval in minutes and when the next one is due.</summary>
        private static string RenewLine(Renewal r, DateTime now)
        {
            var left = r.NextUtc - now;
            var next = left <= TimeSpan.Zero ? Loc.T("main.renew.out") : left.TotalSeconds < 60 ? Loc.T("main.renew.soon") : Loc.F("main.renew.about", (int)Math.Ceiling(left.TotalMinutes));
            return Loc.F("main.renew.line", r.Name, Math.Max(1, (int)Math.Round(r.Every.TotalMinutes)), next);
        }

        /// <summary>A span as "just now", "N min ago" or "N h ago".</summary>
        private static string Ago(TimeSpan t) =>
            t.TotalMinutes < 1 ? Loc.T("main.ago.now") : t.TotalMinutes < 60 ? Loc.F("main.ago.min", (int)t.TotalMinutes) : Loc.F("main.ago.hour", (int)t.TotalHours);
    }
}
