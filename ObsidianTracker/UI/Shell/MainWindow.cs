// Main window part of the module class: builds and disposes the window with its tabs, and sets the statics that follow the set.
using System.Collections.Generic;
using System.Linq;
using Blish_HUD;
using Blish_HUD.Content;
using Blish_HUD.Controls;
using Blish_HUD.Modules.Managers;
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
        private RequirementsView _requirements;
        private MaterialsView _materials;
        private CraftingView _crafting;
        private PiecesView _pieces;
        private MapGiftsView _mapGifts;
        private HistoryView _history;
        // The set dropdown of the Today, Timegate, Requirements, Materials, Craft & Forge, Pieces and History tabs, by tab, and the pick they
        // share; the pick outlives a rebuilt window.
        private readonly Dictionary<int, SetSwap> _swaps = new Dictionary<int, SetSwap>();
        private readonly SetPick _setPick = new SetPick();
        // The two whose buttons write progress: it goes to the sets of the row.
        private SetSwap _todaySwap, _timegateSwap;
        private readonly List<Panel> _tints = new List<Panel>();
        // The menu column's tint and every tab's title, kept to follow the picked set's colours (ShowPickedLook).
        private Panel _navTint;
        private readonly List<Heading> _titles = new List<Heading>();
        private GuidesView _guides;
        // The key of the set whose colours the Guides tab was drawn in; null for the window's own.
        private string _guidesLook;
        // The guides of the tracked sets; made anew with the window, as a change of the tracked list rebuilds it.
        private GuideShelf _shelf;
        private static string[] TabNames => new[]
        {
            Loc.T("tab.today"), Loc.T("tab.timegate"), Loc.T("tab.requirements"), Loc.T("tab.materials"), Loc.T("tab.craft"), Loc.T("tab.pieces"),
            Loc.T("tab.mapGifts"), Loc.T("tab.history"), Loc.T("tab.guides"), Loc.T("tab.settings"),
        };
        // Positions in TabNames.
        private const int TodayTab = 0, TimegateTab = 1, RequirementsTab = 2, MaterialsTab = 3, CraftTab = 4, PiecesTab = 5, MapGiftsTab = 6, HistoryTab = 7, GuidesTab = 8, SettingsTab = 9;
        // Settings has no item icon: Blish's cog (asset 155052).
        private const int SettingsIcon = 155052;
        // Menu icons: item icons from the render service (Mystic Coin, Mystic Clover, Writ of Experience, Obsidian Shard, Gift of Condensed Magic, Amalgamated Gemstone, Gift of Exploration, Coarse Book Cover, Tome of Knowledge).
        private static readonly string[] TabIcons =
        {
            "https://render.guildwars2.com/file/AB0317DF5B0E1BA47436A5420248660765154C08/62864.png",
            "https://render.guildwars2.com/file/FE9DC3E10D4B2AE16DADEB07CF28A058570E2EF3/455855.png",
            "https://render.guildwars2.com/file/3A29B6E603230CDDED0141CCAFA8CF42D634BC05/924565.png",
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
        // The tabs before Guides show account data for the picked weight; each has a body and a note shown instead while there is no model.
        private const int AccountTabs = GuidesTab;
        private readonly List<Panel> _bodies = new List<Panel>();
        private readonly List<Label> _notes = new List<Label>();
        private Label _resets, _updated;
        private LoadingSpinner _spinner;
        private OptionsView _options;
        private TrackerModel _model;
        private int _tab;

        /// <summary>Shows the panel of tab <paramref name="tab"/> with the picked set, hides the others and sets the window subtitle.</summary>
        private void SelectTab(int tab)
        {
            _tab = tab;
            if (_swaps.TryGetValue(tab, out var swap)) swap.CatchUp();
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

        /// <summary>The guides the Guides tab and its sub-items show now: the picked set's, or all of them when unified.</summary>
        private GuideBook ShownGuides => _shelf.Shown(_setPick.Key, UnifyAll);

        /// <summary>The model of the picked set when it is not the first one and the tabs are not unified; null otherwise (the window's own colours).</summary>
        private TrackerModel PickedLater => UnifyAll ? null : _model?.More.FirstOrDefault(m => m.Key == _setPick.Key);

        /// <summary>
        /// Puts <see cref="ShownGuides"/> on the Guides tab and in the menu, in the colours of the picked set (<see cref="PickedLater"/>);
        /// <paramref name="redraw"/> after a colour change.
        /// </summary>
        private void ShowGuides(bool redraw = false)
        {
            if (_guides == null) return;
            var picked = PickedLater;
            // another set's colours than those the tab was drawn in: draw it again
            redraw |= picked?.Key != _guidesLook;
            _guidesLook = picked?.Key;
            _guides.SetBook(ShownGuides, redraw);   // drawn in the picked set's colours (the Look hook BuildUi gives it)
            NavGuides(ShownGuides);
        }

        /// <summary>
        /// The menu column's tint and the tint and title of Map Gifts, Guides and Settings (tabs with no dropdown of their own) in the colours of the picked set
        /// (<see cref="PickedLater"/>), like the tabs that show it.
        /// </summary>
        private void ShowPickedLook()
        {
            if (_navTint == null) return;
            if (PickedLater?.Key != _guidesLook) ShowGuides();   // the model of a picked later set came after the Guides tab was drawn
            using (SetSwap.Look(PickedLater))
            {
                _navTint.BackgroundColor = Theme.Shade;
                foreach (var tab in new[] { MapGiftsTab, GuidesTab, SettingsTab })
                {
                    _tints[tab].BackgroundColor = Theme.Shade;
                    _titles[tab].Color = Theme.TitleC;
                }
            }
        }

        /// <summary>"Guide" button: the Guides tab (marked in the menu) at the topic and section that cover material <paramref name="key"/>.</summary>
        private void OpenGuide(string key, string row)
        {
            if (_guides == null) return;
            var topic = _shelf.Find(key, row, _setPick.Key, UnifyAll, out var anchor, out var of);
            if (topic == null) return;
            // From the Shopping list or a farm window the main window may be closed: open it, as the token guide does.
            if (_window != null)
            {
                if (!_window.Visible) ToggleMain();
                _window.BringWindowToFront();
            }
            // The Guides tab follows the dropdown: for a row of a set not shown there (farm, shopping list) that set is picked first.
            if (_shelf.Shown(of, UnifyAll) != ShownGuides)
            {
                _setPick.Key = of;
                _setPick.Changed?.Invoke();
            }
            // Blish throws on Select() of a MenuItem with children (the Guides item has one per group): mark the topic's group.
            var group = _menuItems[GuidesTab].Children.OfType<MenuItem>().FirstOrDefault(g => g.Text == topic.Head);
            SelectTab(GuidesTab);
            group?.Select();   // fires OnMenuSelected (opens the group's first topic); ShowTopic below replaces it
            _guides.ShowTopic(topic.Uid, anchor);
        }

        /// <summary>
        /// The process-wide statics that follow the tracked set, all set here before the views are made: the window colours
        /// (<see cref="Theme"/>), the recipe book (<see cref="RecipeTree.Book"/>), the item names linked in text
        /// (<see cref="ItemText.Matcher"/>) and the guide links of item rows (<see cref="ItemUi"/>).
        /// </summary>
        private void ApplySetStatics(SetDef set)
        {
            Theme.Apply(Palette.Merge(set, _colors.Value, LookItem(_session.Req)));
            var book = SetData.LoadRecipes(_session.Id);
            foreach (var id in _session.More.Select(r => r.Set.Id).Distinct().Where(id => id != _session.Id)) book.Merge(SetData.LoadRecipes(id));
            RecipeTree.Book = book;
            var mentions = _shelf.Mentions();
            ItemText.Matcher = mentions == null ? null : new ItemMentions(mentions);
            ItemUi.HasGuide = (key, row) => _shelf.Find(key, row, _setPick.Key, UnifyAll, out _, out _) != null;
            ItemUi.OpenGuide = OpenGuide;
            ItemUi.SavedIcon = SetData.ItemIcon;
            SetSwap.PaletteOf = r => Palette.Merge(r.Set, _colors.Value, LookItem(r));
            SetSwap.Unify = () => UnifyAll;
            SetTags.ColorOf = row => RowColors.Of(_rowColors.Value, row);
        }

        /// <summary>Drops the hooks <see cref="ApplySetStatics"/> left on static classes, so none points at a disposed window.</summary>
        private static void ClearSetStatics()
        {
            ItemUi.HasGuide = (key, row) => false;
            ItemUi.OpenGuide = (key, row) => { };
            ItemUi.SavedIcon = id => null;
            SetSwap.PaletteOf = req => null;
            SetSwap.Unify = () => false;
            SetTags.ColorOf = row => null;
        }

        /// <summary>
        /// Builds the window and every tab for the tracked set, in its colours. Called at load and again after a set switch
        /// (the old window is disposed first), so every view is made fresh from the new set's data.
        /// </summary>
        private void BuildUi()
        {
            var set = _session.Req?.Set ?? SetData.LoadSet(_session.Id);
            _shelf = new GuideShelf(new[] { _session.Req ?? new Req { Set = set } }.Concat(_session.More), SetData.LoadGuides);
            ApplySetStatics(set);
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
            // one per tab, shown with its tab, so a tab that shows another set tints its side in that set's colours.
            var cw = _window.ContentRegion.Width - NavW - NavGap;
            var ch = _window.ContentRegion.Height;
            _navTint = new Panel { Parent = _window, Location = new Point(-8, -8), Size = new Point(NavW + NavGap + 8, ch + 16), BackgroundColor = Theme.Shade };
            for (var i = 0; i < TabNames.Length; i++)
                _tints.Add(new Panel { Parent = _window, Location = new Point(NavW + NavGap, -8), Size = new Point(cw + 8, ch + 16), BackgroundColor = Theme.Shade });
            BuildNav(ShownGuides);

            // One panel per tab right of the menu: a big title, then the tab's own body. Only the selected panel is visible.
            var bodies = new List<Panel>();
            var titles = _titles;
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
            _tipSets = _session.Id;
            _today = new TodayView(bodies[TodayTab], OnTick, (models, id) => StatesOf(models).All(s => NotifyOn(s, id)), OnNotify, OnTrade);
            _today.SetMap(GameService.Gw2Mumble.CurrentMap.Id);   // a rebuilt Today would show no "you are here" until the next map change
            _timegates = new TimegateView(bodies[TimegateTab], OnResetTimegates, OnTimegateLast);
            _requirements = new RequirementsView(bodies[RequirementsTab]);
            _materials = new MaterialsView(bodies[MaterialsTab], () => { _swaps[PiecesTab].CatchUp(); _pieces.OpenShop(); });
            _crafting = new CraftingView(bodies[CraftTab], _useOwn, _allowPromote);
            _pieces = new PiecesView(bodies[PiecesTab], OnFirstPiece, OnOnlyPiece, OnOmitPiece);
            _mapGifts = new MapGiftsView(bodies[MapGiftsTab]);
            _history = new HistoryView(bodies[HistoryTab], () => OnTrade(new[] { VendorLine.FarmKey }), ShowLatestFarm);
            // "Farm more than one legendary set": these tabs show the picked one of the tracked sets.
            // The dropdown sits at the right end of the tab's title row, just above the line under the title.
            _swaps.Clear();
            _setPick.Changed = () => { if (_model != null) ShowTabs(_model); ShowGuides(); ShowPickedLook(); };   // the left menu, the guides and their colours follow the picked set
            var at = new Point(cw - Ui.ScrollW - TabShell.CornerBtnW, titles[0].Height - Heading.LineUp - Dropdown.Standard.Size.Y - 4);
            SetSwap Swap(int tab, System.Action<TrackerModel> show, System.Action<TrackerModel> showAll) =>
                _swaps[tab] = new SetSwap(_setPick, _tabPanels[tab], at, _tints[tab], titles[tab], show, showAll);
            _todaySwap = Swap(TodayTab, ShowToday, ShowTodayAll);
            _timegateSwap = Swap(TimegateTab, _timegates.Show, _timegates.ShowAll);
            Swap(RequirementsTab, _requirements.Show, _requirements.ShowAll);
            Swap(MaterialsTab, _materials.Show, _materials.ShowAll);
            Swap(CraftTab, _crafting.Show, _crafting.ShowAll);
            Swap(PiecesTab, _pieces.Show, _pieces.ShowAll);
            Swap(HistoryTab, _history.Show, _history.ShowAll);
            _guides = new GuidesView(bodies[GuidesTab], ShownGuides, path => ContentsManager.GetTexture(path), () => OnTrade(new[] { VendorLine.ShopKey }), SetTags.ColorOfRow);
            _guides.Look = () => SetSwap.Look(PickedLater);
            _guides.PinLook = () => { var picked = PickedLater; return () => SetSwap.Look(picked); };
            _options = new OptionsView(bodies[SettingsTab], _set, _session.Sets, _weight, _suffused, _singlePiece, _stripCfg, _showBanner, _bannerSeconds, _reminders, _weeklyNotices, _readyNotices, _priceDip, _priceDipRate, _showTips, _guideSize, _colors, _shardSilver, _priceGreen, _priceRed, _priceFill, _multiSet, _unify, _unifyPicked, _rowColors, ResetColors, ResetSettings, Tracked(), OnTracked, _toggleKey, ExportData, ImportData, ImportSource, _session.Req, _session.More, PickedCount, OnPickItem);
            if (_model != null && _model.Req.Set.Id == _session.Id) _options.Show(_model);   // a rebuilt Settings tab gets the shown model's pieces and materials
            _apiShown = -1; // new views: show the API problems again
            _menuItems[MapGiftsTab].Visible = set.Has("map_gifts") || _session.More.Any(r => r.Set.Has("map_gifts"));   // any tracked set, like ShowModel
            if (_session.Req != null) ShowPiecesTab(!OmitList.HidesPieces(_session.Req, OmittedFor(_session.Req), _session.More.Count > 0));
            SelectTab(TodayTab);
            _menuItems[TodayTab].Select();
            _guides.SetTextSize(_guideSize.Value);
            ShowMessage(ApiHealth.ReadingText);
        }

        /// <summary>Disposes the view of every tab, the farm session window and the provisioner window.</summary>
        private void DisposeViews()
        {
            _today?.Dispose();
            _timegates?.Dispose();
            _requirements?.Dispose();
            _materials?.Dispose();
            _crafting?.Dispose();
            _pieces?.Dispose();
            _mapGifts?.Dispose();
            _history?.Dispose();
            _farmWin?.Dispose();
            _farmWin = null;
            _shopWin?.Dispose();
            _shopWin = null;
            _guides?.Dispose();
            _options?.Dispose();
        }

        /// <summary>Disposes the window and its views (set switch); the settings, corner icon and HUD strip stay.</summary>
        private void DisposeUi()
        {
            DisposeViews();
            _window?.Dispose();
            _menuItems.Clear();
            _tabPanels.Clear();
            _tints.Clear();
            _titles.Clear();
            _navTint = null;
            _guidesLook = null;   // the new Guides tab is drawn in the window's own colours
            _bodies.Clear();
            _notes.Clear();
        }
    }
}
