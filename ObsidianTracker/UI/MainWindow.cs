// Main window part of the module class: navigation, tabs and their icons, the process-wide statics that follow the set.
// Builds and disposes the window and shows a finished TrackerModel on every tab.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Blish_HUD;
using Blish_HUD.Content;
using Blish_HUD.Controls;
using Blish_HUD.Input;
using Blish_HUD.Modules.Managers;
using Gw2Sharp.WebApi.V2.Models;
using Microsoft.Xna.Framework;
using LLLA.Api;
using LLLA.Core;
using LLLA.Sets;
using LLLA.UI;
using Point = Microsoft.Xna.Framework.Point;
using Rectangle = Microsoft.Xna.Framework.Rectangle;

namespace LLLA
{
    public partial class LLLAModule
    {
        private StandardWindow _window;
        private StandardButton _refresh;
        private TodayView _today;
        private TimegateView _timegates;
        private MaterialsView _materials;
        private CraftingView _crafting;
        private PiecesView _pieces;
        private MapGiftsView _mapGifts;
        private HistoryView _history;
        // The armor swap of the Timegate, Materials, Craft & Forge, Pieces and History tabs, in that order.
        private readonly List<SetSwap> _swaps = new List<SetSwap>();
        private readonly List<Panel> _tints = new List<Panel>();
        private GuidesView _guides;
        private static string[] TabNames => new[]
        {
            Loc.T("tab.today"), Loc.T("tab.timegate"), Loc.T("tab.materials"), Loc.T("tab.craft"), Loc.T("tab.pieces"),
            Loc.T("tab.mapGifts"), Loc.T("tab.history"), Loc.T("tab.guides"), Loc.T("tab.settings"),
        };
        private const int MapGiftsTab = 5, GuidesTab = 7, SettingsTab = 8;
        // Settings has no item icon: Blish's cog (asset 155052).
        private const int SettingsIcon = 155052;
        // Menu icons: item icons from the render service (Mystic Coin, Mystic Clover, Obsidian Shard, Gift of Condensed Magic, Amalgamated Gemstone, Gift of Exploration, Coarse Book Cover, Tome of Knowledge).
        private static readonly string[] TabIcons =
        {
            "https://render.guildwars2.com/file/AB0317DF5B0E1BA47436A5420248660765154C08/62864.png",
            "https://render.guildwars2.com/file/FE9DC3E10D4B2AE16DADEB07CF28A058570E2EF3/455855.png",
            "https://render.guildwars2.com/file/AE16FCC326D80A3906B17B6A75E8A91980BE4670/434362.png",
            "https://render.guildwars2.com/file/09F42753049B20A54F6017B1F26A9447613016FE/1302179.png",
            "https://render.guildwars2.com/file/35BC2D35511C806348730A5E63152B2E260D4A5C/919363.png",
            "https://render.guildwars2.com/file/B0051EB5FF730C9EF7C2A3781D3F9B732D4D1A55/455857.png",
            "https://render.guildwars2.com/file/D90CB863E7F4E4BCD458DE0575CC5745570F9D04/1201865.png",
            "https://render.guildwars2.com/file/1932B731E2F70F2F1E3D453A4B7C26B24CF647C0/603246.png",
        };
        private const int NavW = 230, NavGap = 12, FooterH = 210, TitleH = 44;
        private readonly List<MenuItem> _menuItems = new List<MenuItem>();
        private readonly List<Panel> _tabPanels = new List<Panel>();
        // Tabs 0-6 show account data for the picked weight; each has a body and a note shown instead while there is no model.
        private const int AccountTabs = 7;
        private readonly List<Panel> _bodies = new List<Panel>();
        private readonly List<Label> _notes = new List<Label>();
        private Label _resets, _updated;
        private LoadingSpinner _spinner;
        private OptionsView _options;
        private TrackerModel _model;

        /// <summary>Draws the Today tab from <paramref name="model"/>; a saved read is hours or days old, so the tab (dailies, weeklies, ticks) waits for the live one.</summary>
        private void ShowToday(TrackerModel model)
        {
            if (model.Saved) ShowTodayNote(TodayWaitText);
            else _today.Show(model, Today.Rows(model));
        }

        /// <summary>Shows the panel of tab <paramref name="tab"/>, hides the others and sets the window subtitle.</summary>
        private void SelectTab(int tab)
        {
            for (var i = 0; i < _tabPanels.Count; i++) _tabPanels[i].Visible = _tints[i].Visible = i == tab;
            _window.Subtitle = TabNames[tab];
        }

        /// <summary>Menu click: a top item opens its tab; a Guides sub-item opens Guides at that group.</summary>
        private void OnMenuSelected(object sender, ControlActivatedEventArgs e)
        {
            if (!(e.ActivatedControl is MenuItem item)) return;
            var i = _menuItems.IndexOf(item);
            if (i >= 0) { SelectTab(i); return; }
            SelectTab(GuidesTab);
            _guides.ShowGroup(item.Text);
        }

        /// <summary>"Guide" button: the Guides tab (marked in the menu) at the topic and section that cover material <paramref name="key"/>.</summary>
        private void OpenGuide(GuideBook book, string key)
        {
            if (book == null || _guides == null) return;
            var topic = book.ForMaterial(key, out var anchor);
            if (topic == null) return;
            // Blish throws on Select() of a MenuItem with children (the Guides item has one per group): mark the topic's group.
            var group = _menuItems[GuidesTab].Children.OfType<MenuItem>().FirstOrDefault(g => g.Text == topic.Group);
            SelectTab(GuidesTab);
            group?.Select();   // fires OnMenuSelected (opens the group's first topic); ShowTopic below replaces it
            _guides.ShowTopic(topic.Id, anchor);
        }

        /// <summary>Hides the account tabs behind one message (no API access, loading, ...); Guides stays as it is.</summary>
        private void ShowMessage(string text)
        {
            for (var i = 0; i < AccountTabs; i++)
            {
                _bodies[i].Visible = false;
                _notes[i].Text = text;
                _notes[i].Visible = true;
            }
            _menuItems[0].Text = TabNames[0];
            _menuItems[0].TextColor = Theme.Text;
        }

        private static string TodayWaitText => Loc.T("main.todayWait");

        /// <summary>The Today tab shows <paramref name="text"/> instead of its rows (the other tabs keep theirs).</summary>
        private void ShowTodayNote(string text)
        {
            _bodies[0].Visible = false;
            _notes[0].Text = text;
            _notes[0].Visible = true;
        }

        /// <summary>Puts a finished model on every tab (UI thread).</summary>
        private void ShowModel(TrackerModel model)
        {
            model.ShowSuffused = _suffused.Value && model.Req?.Set.HasVariantSkins == true;
            model.FirstPiece = _firstPiece.Value;
            model.SinglePiece = _singlePiece.Value;
            if (model.Req != null)
            {
                model.Omitted.Clear();
                model.Omitted.UnionWith(OmittedFor(model.Req.Set.Id, model.Req.Weight));
            }
            Tracker.Focus(model, _singlePiece.Value ? _onlyPiece.Value : null);
            for (var i = 0; i < AccountTabs; i++)
            {
                _notes[i].Visible = false;
                _bodies[i].Visible = true;
            }
            if (model.Second != null) model.Second.ShowSuffused = _suffused.Value && model.Second.Req?.Set.HasVariantSkins == true;
            foreach (var swap in _swaps) swap.Show(model);
            _mapGifts.Show(model);
            _stripPieces = Views.Pieces(model);
            _options?.Show(model);
            _modelFacts = model.Saved ? null : Tips.Facts(model);
            if (!model.Saved) SeeConvergences(model);
            Announcements(model);
            var days = Views.Timegates(model).BottleneckDays;
            _finishUtc = days.HasValue ? model.NowUtc.AddDays(days.Value) : (DateTime?)null;
        }

        /// <summary>
        /// The process-wide statics that follow the tracked set, all set here before the views are made: the window colours
        /// (<see cref="Theme"/>), the recipe book (<see cref="RecipeTree.Book"/>), the item names linked in text
        /// (<see cref="ItemText.Matcher"/>) and the guide links of item rows (<see cref="ItemUi"/>). <see cref="Prices.Instant"/>
        /// is the only other one; it follows a setting, not the set.
        /// </summary>
        private void ApplySetStatics(SetDef set, GuideBook guideBook)
        {
            Theme.Apply(Palette.Merge(set, _colors.Value));
            var book = SetData.LoadRecipes(_session.Id);
            var second = _session.SecondReq;
            if (second != null && second.Set.Id != _session.Id) book.Merge(SetData.LoadRecipes(second.Set.Id));
            RecipeTree.Book = book;
            ItemText.Matcher = guideBook == null ? null : new ItemMentions(guideBook.Mentions);
            ItemUi.HasGuide = key => guideBook?.ForMaterial(key, out _) != null;
            ItemUi.OpenGuide = key => OpenGuide(guideBook, key);
            SetSwap.PaletteOf = s => Palette.Merge(s, _colors.Value);
        }

        /// <summary>Drops the hooks <see cref="ApplySetStatics"/> left on static classes, so none points at a disposed window.</summary>
        private static void ClearSetStatics()
        {
            ItemUi.HasGuide = key => false;
            ItemUi.OpenGuide = key => { };
        }

        /// <summary>
        /// Builds the window and every tab for the tracked set, in its colours. Called at load and again after a set switch
        /// (the old window is disposed first), so every view is made fresh from the new set's data.
        /// </summary>
        private void BuildUi()
        {
            var set = _session.Req?.Set ?? SetData.LoadSet(_session.Id);
            var guideBook = SetData.LoadGuides(_session.Id);
            ApplySetStatics(set, guideBook);
            _window = new StandardWindow(
                AsyncTexture2D.FromAssetId(155985),
                new Rectangle(40, 26, 913, 691),    // regions are in texture pixels;
                new Rectangle(44, 34, 905, 679),    // the window size below stretches the texture to fit; content runs edge to edge, just under the title bar
                new Point(1180, 920))
            {
                Parent = GameService.Graphics.SpriteScreen,
                Title = Loc.T("main.title"),
                Subtitle = Loc.T("tab.today"),
                Location = new Point(300, 300),
                SavesPosition = true,
                Id = ModuleIds.Window("MainWindow")
            };

            // The set's tint (Theme.Shade) over the stone window texture, behind everything else: one under the menu column and
            // one per tab, shown with its tab, so a tab that shows the second armor tints its side in that armor's colours.
            var cw = _window.ContentRegion.Width - NavW - NavGap;
            var ch = _window.ContentRegion.Height;
            new Panel { Parent = _window, Location = new Point(-8, -8), Size = new Point(NavW + NavGap + 8, ch + 16), BackgroundColor = Theme.Shade };
            for (var i = 0; i < TabNames.Length; i++)
                _tints.Add(new Panel { Parent = _window, Location = new Point(NavW + NavGap, -8), Size = new Point(cw + 8, ch + 16), BackgroundColor = Theme.Shade });
            BuildNav(guideBook);

            // One panel per tab right of the menu: a big title, then the tab's own body. Only the selected panel is visible.
            var bodies = new List<Panel>();
            var titles = new List<Heading>();
            for (var i = 0; i < TabNames.Length; i++)
            {
                var page = new Panel { Parent = _window, Location = new Point(NavW + NavGap, 0), Size = new Point(cw, ch) };
                titles.Add(new Heading(TabNames[i], cw - 10, Theme.TitleFont) { Parent = page, Color = Theme.TitleC });
                bodies.Add(new Panel { Parent = page, Location = new Point(0, TitleH), Size = new Point(cw, ch - TitleH) });
                _tabPanels.Add(page);
                if (i >= AccountTabs) continue;
                _bodies.Add(bodies[i]);
                _notes.Add(new Label
                {
                    Parent = page, Location = new Point(10, TitleH + 10), Width = cw - 30, AutoSizeHeight = true, WrapText = true,
                    TextColor = Theme.Text, Visible = false, Text = ""
                });
            }
            _tips = SetData.LoadTips(_session.Id);
            _today = new TodayView(bodies[0], OnTick, NotifyOn, OnNotify, OnTrade);
            _today.SetMap(GameService.Gw2Mumble.CurrentMap.Id);   // a rebuilt Today would show no "you are here" until the next map change
            _timegates = new TimegateView(bodies[1], OnResetTimegates);
            _materials = new MaterialsView(bodies[2]);
            _crafting = new CraftingView(bodies[3], _useOwn, _allowPromote);
            _pieces = new PiecesView(bodies[4], OnFirstPiece, OnOnlyPiece, OnOmitPiece);
            _mapGifts = new MapGiftsView(bodies[5]);
            _history = new HistoryView(bodies[6], () => OnTrade(new[] { VendorLine.FarmKey }), ShowLatestFarm);
            // "Farm more than one legendary armor": each of these tabs swaps between the two armors on its own.
            // The button sits at the right end of the tab's title row, level with the title.
            _swaps.Clear();
            var at = new Point(cw - Ui.ScrollW - TabShell.CornerBtnW, TitleH - 32);
            SetSwap Swap(int tab, System.Action<TrackerModel> show) => new SetSwap(_tabPanels[tab], at, _tints[tab], titles[tab], show);
            _swaps.Add(Swap(0, ShowToday));
            _swaps.Add(Swap(1, _timegates.Show));
            _swaps.Add(Swap(2, _materials.Show));
            _swaps.Add(Swap(3, _crafting.Show));
            _swaps.Add(Swap(4, _pieces.Show));
            _swaps.Add(Swap(6, _history.Show));
            _guides = new GuidesView(bodies[GuidesTab], guideBook, path => ContentsManager.GetTexture(path));
            _options = new OptionsView(bodies[SettingsTab], _set, _session.Sets, _weight, _suffused, _singlePiece, _stripCfg, _showBanner, _bannerSeconds, _reminders, _weeklyNotices, _readyNotices, _priceDip, _priceDipRate, _showTips, _guideSize, _colors, _shardSilver, _priceGreen, _priceRed, _multiSet, _secondSet, _secondWeight, _toggleKey, ExportData, ImportData, ImportSource);
            if (_model != null && _model.Req.Set.Id == _session.Id) _options.Show(_model);   // a rebuilt Settings tab gets the shown model's pieces and materials
            _apiShown = -1; // new views: show the API problems again
            _menuItems[MapGiftsTab].Visible = set.Has("map_gifts");
            SelectTab(0);
            _menuItems[0].Select();
            _guides.SetTextSize(_guideSize.Value);
            ShowMessage(Loc.T("main.waitingApi"));
        }

        /// <summary>Disposes the window and its views (set switch); the settings, corner icon and HUD strip stay.</summary>
        private void DisposeUi()
        {
            _today?.Dispose();
            _timegates?.Dispose();
            _materials?.Dispose();
            _crafting?.Dispose();
            _pieces?.Dispose();
            _mapGifts?.Dispose();
            _history?.Dispose();
            _farmWin?.Dispose();
            _farmWin = null;
            _guides?.Dispose();
            _options?.Dispose();
            _window?.Dispose();
            _menuItems.Clear();
            _tabPanels.Clear();
            _tints.Clear();
            _bodies.Clear();
            _notes.Clear();
        }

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
            if (book != null)
            {
                var guides = _menuItems[GuidesTab];
                foreach (var g in book.Topics.Select(t => t.Group).Where(g => !string.IsNullOrEmpty(g)).Distinct())
                    new MenuItem(g) { Parent = guides };
                guides.Collapse();
            }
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

        /// <summary>Once a second: reset timers, "updated" time, spinner, menu badges (text only, nothing rebuilt).</summary>
        private void TickNav(DateTime now)
        {
            _resets.Text = Loc.F("main.resets", Text.Until((Time.NextDailyReset(now) - now).TotalMilliseconds), Text.Until((Time.NextWeeklyReset(now) - now).TotalMilliseconds));
            _updated.Text = _model == null ? Loc.T("main.notRead") : Loc.F("main.updated", Ago(now - _dataUtc), _model.Saved ? Loc.T("main.savedCopy") : RenewText(now));
            _updated.BasicTooltipText = _model == null ? null : Ui.Tip(RenewTooltip(now));
            _spinner.Visible = _loop.Running;
            if (LayoutCheck.On)
                foreach (var w in GameService.Graphics.SpriteScreen.Children.OfType<WindowBase2>().Where(w => w.Visible && w.Id != null && w.Id.StartsWith(ModuleIds.Namespace, StringComparison.Ordinal)).ToList())
                    LayoutCheck.Run(w);
            if (_model == null) return;
            var (pending, now_) = _today.Counts(now);
            var text = pending > 0 ? TabNames[0] + "  (" + pending + ")" : TabNames[0];
            if (_menuItems[0].Text != text) _menuItems[0].Text = text;
            _menuItems[0].TextColor = now_ > 0 ? Theme.Good : (pending > 0 ? Theme.Warn : Theme.Text);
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
