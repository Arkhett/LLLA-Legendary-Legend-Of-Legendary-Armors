// Settings: the setting entries and their definitions.
// Part of the module class.
using Blish_HUD;
using Blish_HUD.Controls;
using Blish_HUD.Input;
using Blish_HUD.Settings;
using Microsoft.Xna.Framework;
using LLLA.Core;
using LLLA.Sets;
using LLLA.UI;

namespace LLLA
{
    public partial class LLLAModule
    {
        private SettingEntry<ArmorWeight> _weight;
        /// <summary>Id of the tracked armor set (a folder under Data/); picked at the top of the Settings tab.</summary>
        private SettingEntry<string> _set;
        /// <summary>"Farm more than one legendary set at the same time" (Settings tab), and the sets after the first one (<see cref="TrackedList"/>; not shown in Blish's list).</summary>
        private SettingEntry<bool> _multiSet;
        private SettingEntry<string> _moreSets;
        /// <summary>"Unify all tracked legendary tabs" (Settings tab, under the list's tick): every tab shows all tracked sets at once.</summary>
        private SettingEntry<bool> _unify;
        /// <summary>The same tick with one set tracked and several of its pieces picked; ticked, they are shown together (not shown in Blish's list).</summary>
        private SettingEntry<bool> _unifyPicked;
        /// <summary>Every tab shows all tracked legendaries: <see cref="_unify"/>, which counts only with "Farm more than one".</summary>
        private bool UnifyAll => _multiSet.Value && _unify.Value;
        /// <summary>The colour of each row of that list, "set/Weight/item=RRGGBB;..." (see <see cref="RowColors"/>).</summary>
        private SettingEntry<string> _rowColors;
        /// <summary>The item of the first row of that list (<see cref="TrackedSet.Piece"/>); "" for an armor. Its set and weight are <see cref="_set"/> and <see cref="_weight"/>.</summary>
        private SettingEntry<string> _firstItem;
        private SettingEntry<bool> _suffused;
        private SettingEntry<bool> _showBanner, _reminders;
        /// <summary>"Weekly notices" (Settings tab): from Friday until the weekly reset, the open weekly tasks on Today, on screen once a day and on the HUD strip.</summary>
        private SettingEntry<bool> _weeklyNotices;
        /// <summary>UTC day ("yyyy-MM-dd") of the last on-screen weekly notice, so it shows once a day (not shown in settings).</summary>
        private SettingEntry<string> _weeklyShown;
        /// <summary>"Ready to craft notices" (Settings tab): an on-screen notice when a piece gets every part.</summary>
        private SettingEntry<bool> _readyNotices;
        /// <summary>"Announce cheap materials" (Settings tab): percent under the usual buy-order price that announces a needed material; 0 = off.</summary>
        private SettingEntry<int> _priceDip;
        /// <summary>"Cheap materials rate" (Settings tab): slider position in <see cref="Announce.Rates"/>, from once per day to every update.</summary>
        private SettingEntry<int> _priceDipRate;
        /// <summary>When each cheap material was last announced, "key=yyyyMMddHHmm,..." (UTC), for the rate (not shown in settings).</summary>
        private SettingEntry<string> _priceDipShown;
        private SettingEntry<int> _bannerSeconds;
        /// <summary>Slot of the Pieces tab's "Farm first" piece ("" = craft order); set from its checkbox, not shown in settings.</summary>
        private SettingEntry<string> _firstPiece;
        /// <summary>"Farm a single piece" (Settings) and the slot of the Pieces tab's "Farm only this piece" tick ("" = none, not shown in settings).</summary>
        private SettingEntry<bool> _singlePiece;
        private SettingEntry<string> _onlyPiece;
        /// <summary>Pieces tab "Omit this piece" ticks, per armor and weight: "set/Weight:Slot,Slot;..." (not shown in settings).</summary>
        private SettingEntry<string> _omitPieces;
        /// <summary>"Customize colors" (Settings tab): the user's colours per armor set, "set:key=RRGGBB,...;..." (see <see cref="Palette"/>).</summary>
        private SettingEntry<string> _colors;
        private SettingEntry<bool> _showTips;
        /// <summary>Guides body text size in points (Settings slider, one of <see cref="Theme.TextSizes"/>).</summary>
        private SettingEntry<int> _guideSize;
        /// <summary>Craft &amp; Forge tab and "Step by step" switch: prices count the player's own materials first (not shown in settings).</summary>
        private SettingEntry<bool> _useOwn;
        /// <summary>Same place, "Allow promotion": off prices every material bought outright, no Mystic Forge promotions (not shown in settings).</summary>
        private SettingEntry<bool> _allowPromote;
        /// <summary>"Price: order / instant" switch next to the Buy buttons: instant uses sell listings (not shown in settings).</summary>
        private SettingEntry<bool> _instantPrices;
        /// <summary>Settings tab "Spirit Shard value", in silver: prices the Philosopher's Stones of promotions (<see cref="Prices.Shard"/>).</summary>
        private SettingEntry<int> _shardSilver;
        // Percent under / over the usual price at which the "$" mark turns green / red.
        private SettingEntry<int> _priceGreen, _priceRed;
        /// <summary>Settings tab "Price history from DataWars2": fills the days the price history lacks (<see cref="PriceFill"/>).</summary>
        private SettingEntry<bool> _priceFill;
        /// <summary>Settings tab "Open/close key": a key or combination that toggles the window, like the corner icon; unbound by default.</summary>
        private SettingEntry<KeyBinding> _toggleKey;

        /// <summary>Every setting's default, for "Reset all settings"; define none without it.</summary>
        private readonly SettingDefaults _defaults = new SettingDefaults();

        /// <summary>Value of <see cref="_moreSets"/> before the first start with it.</summary>
        private const string NoList = "-";

        /// <summary>Defines the module's settings; the module window's Settings tab edits the user's choices, as Blish HUD's module page shows none.</summary>
        protected override void DefineSettings(SettingCollection settings)
        {
            // Hidden from Blish's settings list: the Settings tab shows it as a dropdown of set names.
            var setCol = settings.AddSubCollection("Set", false);
            _set = _defaults.Define(setCol, "TrackedSet", SetData.SetOrder[0]);
            _multiSet = _defaults.Define(setCol, "MultiSet", false);
            _moreSets = _defaults.DefineAs(setCol, "MoreSets", NoList, "");
            _firstItem = _defaults.Define(setCol, "FirstSetItem", "");
            _unify = _defaults.Define(setCol, "UnifyTabs", false);
            _unifyPicked = _defaults.Define(setCol, "UnifyPicked", true);
            _rowColors = _defaults.Define(setCol, "RowColors", "");
            // A version that tracked two sets kept the second one here: it starts the list, once.
            var secondSet = _defaults.Define(setCol, "SecondSet", SetData.SetOrder[1]);
            var secondWeight = _defaults.Define(setCol, "SecondWeight", ArmorWeight.Light);
            if (_moreSets.Value == NoList)
                _moreSets.Value = TrackedList.FromTwo(_multiSet.Value, secondSet.Value != SetData.SetOrder[1] || secondWeight.Value != ArmorWeight.Light,
                    secondSet.Value, secondWeight.Value.ToString(), SetData.AvailableSets());
            _weight = _defaults.Define(settings, "ArmorWeight", ArmorWeight.Light, () => Loc.T("settings.weight.name"),
                () => Loc.T("settings.weight.desc"));
            _suffused = _defaults.Define(settings, "TrackSuffused", true, () => Loc.T("settings.suffused.name"),
                () => Loc.T("settings.suffused.desc"));
            _stripCfg.Define(settings, _defaults);
            _showTips = _defaults.Define(settings, "ShowTips", true, () => Loc.T("settings.showTips.name"),
                () => Loc.T("settings.showTips.desc"));
            _singlePiece = _defaults.Define(settings, "FarmSinglePiece", false, () => Loc.T("settings.singlePiece.name"),
                () => Loc.T("settings.singlePiece.desc"));
            var pieces = settings.AddSubCollection("Pieces", false);
            _firstPiece = _defaults.Define(pieces, "FarmFirst", "");
            _onlyPiece = _defaults.Define(pieces, "FarmOnly", "");
            _omitPieces = _defaults.Define(pieces, "Omit", "");
            _colors = _defaults.Define(settings.AddSubCollection("Colors", false), "Custom", "");
            var crafting = settings.AddSubCollection("Crafting", false);
            _useOwn = _defaults.Define(crafting, "UseOwnMaterials", true);
            _allowPromote = _defaults.Define(crafting, "AllowPromotion", true);
            _instantPrices = _defaults.Define(crafting, "InstantPrices", false);
            Prices.Instant = _instantPrices.Value;
            Prices.Toggle = () => _instantPrices.Value = !_instantPrices.Value;
            _shardSilver = _defaults.Define(crafting, "SpiritShardSilver", 0);
            _shardSilver.SetRange(0, 100);
            Prices.SetShard(100.0 * _shardSilver.Value);
            _priceGreen = _defaults.Define(crafting, "PriceGreenPercent", PriceHistory.DefaultPercent);
            _priceGreen.SetRange(1, PriceHistory.MaxPercent);
            _priceRed = _defaults.Define(crafting, "PriceRedPercent", PriceHistory.DefaultPercent);
            _priceRed.SetRange(1, PriceHistory.MaxPercent);
            PriceHistory.SetLimits(_priceGreen.Value, _priceRed.Value);
            _priceFill = _defaults.Define(crafting, "PriceFillDataWars2", true);
            PriceFill.Enabled = _priceFill.Value;
            _showBanner = _defaults.Define(settings, "ShowMapBanner", true, () => Loc.T("settings.mapBanner.name"),
                () => Loc.T("settings.mapBanner.desc"));
            _bannerSeconds = _defaults.Define(settings, "MapBannerSeconds", 5, () => Loc.T("settings.bannerSeconds.name"),
                () => Loc.T("settings.bannerSeconds.desc"));
            _bannerSeconds.SetRange(BannerMinSeconds, BannerMaxSeconds);
            _reminders = _defaults.Define(settings, "EventReminders", true, () => Loc.T("settings.reminders.name"),
                () => Loc.T("settings.reminders.desc"));
            _weeklyNotices = _defaults.Define(settings, "WeeklyNotices", true, () => Loc.T("settings.weeklyNotices.name"),
                () => Loc.T("settings.weeklyNotices.desc"));
            var notices = settings.AddSubCollection("Notices", false);
            _weeklyShown = _defaults.Define(notices, "WeeklyShownDay", "");
            _priceDipShown = _defaults.Define(notices, "PriceDipShown", "");
            _readyNotices = _defaults.Define(settings, "ReadyNotices", true, () => Loc.T("options.ready"), () => Loc.T("options.ready.tip"));
            _priceDip = _defaults.Define(settings, "PriceDipPercent", 0, () => Loc.T("options.priceDip"), () => Loc.T("options.priceDip.tip"));
            _priceDip.SetRange(0, Announce.MaxPercent);
            _priceDipRate = _defaults.Define(settings, "PriceDipRate", 0, () => Loc.T("options.priceRate"), () => Loc.T("options.priceRate.tip"));
            _priceDipRate.SetRange(0, Announce.Rates.Length - 1);
            // GuideTextSize (Small/Medium/Large/Huge) is defined only so that a saved pick sets GuideTextPt's default.
            var oldGuide = _defaults.Define(settings, "GuideTextSize", GuideTextSize.Medium);
            _guideSize = _defaults.DefineAs(settings, "GuideTextPt", 14 + 2 * (int)oldGuide.Value, 14 + 2 * (int)GuideTextSize.Medium, () => Loc.T("settings.guideSize.name"),
                () => Loc.T("settings.guideSize.desc"));
            // No key by default, so it never clashes with a game key until the player picks one.
            _toggleKey = _defaults.DefineNew(settings, "ToggleWindowKey", () => new KeyBinding(), () => Loc.T("settings.toggleKey.name"),
                () => Loc.T("settings.toggleKey.desc"));
        }

        /// <summary>
        /// Blish HUD's module page shows no settings (only its own API permission boxes): every setting lives in the module
        /// window's Settings tab.
        /// </summary>
        public override Blish_HUD.Graphics.UI.IView GetSettingsView() => new SettingsPointerView();

        /// <summary>One line pointing to the module window's Settings tab.</summary>
        private sealed class SettingsPointerView : Blish_HUD.Graphics.UI.View
        {
            protected override void Build(Container buildPanel) =>
                new Label
                {
                    Parent = buildPanel, Location = new Point(10, 10), AutoSizeWidth = true, AutoSizeHeight = true, Font = GameService.Content.DefaultFont16,
                    Text = Loc.T("settings.note"),
                };
        }
    }
}
