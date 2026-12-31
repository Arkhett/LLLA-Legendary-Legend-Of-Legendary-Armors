// Step by step window: the cheapest way to make the selected recipe part, as numbered steps.
// Opened from the Craft & Forge tab; the two switches are shared with it.
using System.Collections.Generic;
using System.Linq;
using Blish_HUD;
using Blish_HUD.Controls;
using Blish_HUD.Settings;
using Microsoft.Xna.Framework;
using LLLA.Core;

namespace LLLA.UI
{
    /// <summary>
    /// The Craft &amp; Forge tab's "Step by step" window: the selected item's icon, the "buy every material" cost against the cheapest way,
    /// then numbered steps from the bottom of the tree up: trading post, vendors, what to get, forge promotions, then each part to craft or forge.
    /// One window, refilled on every open.
    /// </summary>
    internal sealed class CraftStepsWindow
    {
        private const int BigIcon = 48;
        /// <summary>Room kept for a step's price ("123g 45s 67c").</summary>
        private const int CoinsW = 150;
        private StandardWindow _win;
        private FlowPanel _body;
        private int _w;
        private readonly SettingEntry<bool> _own, _promote;
        // What the last Show drew, to refill the window when a switch, the prices or the account change.
        private RecipeNode _node;
        private string _icon;
        private Color? _nameColor;
        private IList<MaterialRow> _mats;
        private TrackerModel _model;
        // Set by Show for another recipe or set than the one open: the next fill starts at the top.
        private bool _top;
        private Panel _tint;

        /// <summary>Creates the window object (the window itself is built on the first <see cref="Show"/>); <paramref name="own"/> and <paramref name="promote"/> are the shared switches.</summary>
        public CraftStepsWindow(SettingEntry<bool> own, SettingEntry<bool> promote)
        {
            _own = own;
            _promote = promote;
            _own.SettingChanged += OnOwnChanged;
            _promote.SettingChanged += OnOwnChanged;
            Prices.Changed += OnPricesChanged;
        }

        /// <summary>Height of the two stacked switches.</summary>
        public const int SwitchesH = 86;

        /// <summary>Width of the two stacked switches: room for the longer text.</summary>
        public static int SwitchesW => System.Math.Max(SwitchW("craftsteps.own"), SwitchW("craftsteps.promote"));

        private static int SwitchW(string key) => Ui.FitW(Loc.F("craftsteps.switch", Loc.T(key), Loc.T("switch.off")), 190);

        /// <summary>The "Use own materials" and "Allow promotion" switches, one under the other, the same in the Craft &amp; Forge tab and this window.</summary>
        public static void Switches(Container parent, SettingEntry<bool> own, SettingEntry<bool> promote)
        {
            var col = new FlowPanel { Parent = parent, Width = SwitchesW, Height = SwitchesH, FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 4) };
            Switch(col, own, Loc.T("craftsteps.own"), SwitchesW, Loc.T("craftsteps.own.tip"));
            Switch(col, promote, Loc.T("craftsteps.promote"), SwitchesW, Loc.F("craftsteps.promote.tip", Pct(BuyVsCraft.SureMargin)));
            PriceSwitch.Add(col, SwitchesW);
        }

        /// <summary>The warning shown wherever a promotion saving is: wallet gold is not the whole cost.</summary>
        public static string GoldVsMaterials => Loc.T("craftsteps.goldVsMaterials");

        /// <summary>"Plus N Spirit Shards (...)": the shards the promotions take, with their value when one is set in Settings; "" for none.</summary>
        public static string ShardText(long shards) =>
            shards <= 0 ? "" : (shards == 1 ? Loc.F("craftsteps.shards.one", Text.N(shards), ShardTail()) : Loc.F("craftsteps.shards", Text.N(shards), ShardTail()));

        /// <summary>Whether the prices count the Spirit Shards at a value.</summary>
        internal static string ShardTail() => Prices.Shard > 0 ? Loc.T("craftsteps.shards.counted") : Loc.T("craftsteps.shards.notCounted");

        /// <summary>A share from 0 to 1 as a whole percent, for example "5%".</summary>
        public static string Pct(double share) => System.Math.Round(100 * share) + "%";

        private static void Switch(Container parent, SettingEntry<bool> entry, string text, int width, string tip)
        {
            var b = new StandardButton { Parent = parent, Width = width, Text = Loc.F("craftsteps.switch", text, entry.Value ? Loc.T("switch.on") : Loc.T("switch.off")), BasicTooltipText = tip };
            b.Click += (s, e) => entry.Value = !entry.Value;
        }

        private void OnPricesChanged()
        {
            if (_mats != null) Prices.Apply(_mats);
            Refill();
        }

        private void Refill()
        {
            if (_win != null && _win.Visible) Fill();
        }

        /// <summary>After an account update: the open window plans the same recipe again with what the same set in <paramref name="models"/> holds now.</summary>
        public void Update(IEnumerable<TrackerModel> models)
        {
            var now = _model == null ? null : models.FirstOrDefault(m => m.Key == _model.Key);
            if (now == null || now == _model) return;
            _model = now;
            _mats = RecipeTree.WithLowTiers(now.Mats, now.Cat);
            Refill();
        }

        private void OnOwnChanged(object sender, ValueChangedEventArgs<bool> e)
        {
            Refill();
        }

        /// <summary>Fills and shows the window for <paramref name="node"/>; <paramref name="mats"/> are the materials the plan is priced from and <paramref name="nameColor"/> tints the title. Refills itself on a price or switch change while visible.</summary>
        public void Show(RecipeNode node, string iconUrl, IList<MaterialRow> mats, Color? nameColor = null, TrackerModel model = null)
        {
            if (_win == null) Build();
            _top = !_win.Visible || node?.Key != _node?.Key || model?.Key != _model?.Key;   // another recipe or set: its plan starts at the top
            (_node, _icon, _mats, _nameColor, _model) = (node, iconUrl, mats, nameColor, model);
            Fill();
            _win.Show();
            _win.BringWindowToFront();
        }

        // In the colours of the piece's set (the second armor's own, see SetSwap.Look).
        private void Fill()
        {
            using (SetSwap.Look(_model))
            {
                _tint.BackgroundColor = Theme.Shade;
                FillInLook();
            }
        }

        private void FillInLook()
        {
            var (node, iconUrl, mats, nameColor, model) = (_node, _icon, _mats, _nameColor, _model);
            var own = _own.Value;
            var plan = CraftSteps.For(node, mats, own, _promote.Value, Tracker.Held(model?.Acc));
            var shown = node.Alt && node.For != null ? node.For : node;
            _win.Subtitle = shown.Name + (model?.Req != null ?" - " + Words.WithWeight(Words.SetName(model.Req), model.Req) : "");
            if (_top) ScrollHold.Top(_body); else ScrollHold.Clear(_body);
            _top = false;

            Switches(_body, _own, _promote);
            var head = new Panel { Parent = _body, Width = _w, Height = BigIcon + 4 };
            var tx = 0;
            if (iconUrl != null)
            {
                new Image { Parent = head, Size = new Point(BigIcon, BigIcon), Texture = GameService.Content.GetRenderServiceTexture(iconUrl) };
                tx = BigIcon + 10;
            }
            new Label { Parent = head, Location = new Point(tx, 0), Size = new Point(_w - tx, 26), Text = shown.Name, Font = Theme.SectionFont, TextColor = nameColor ?? Theme.TitleC, ShowShadow = true };
            new Label { Parent = head, Location = new Point(tx, 28), Size = new Point(_w - tx, 20), Text = own ? Loc.T("craftsteps.one.own") : Loc.T("craftsteps.one.scratch"), Font = Theme.SmallFont, TextColor = Theme.Muted };

            Section(Loc.T("craftsteps.vs"));
            CoinLine(own ? Loc.F("craftsteps.buyLack", Prices.Words) : Loc.F("craftsteps.buyAll", Prices.Words), plan.BuyAll, Theme.Text);
            CoinLine(Loc.T("craftsteps.cheapest"), plan.Cheapest, Theme.Good);
            if (plan.HeldInputs > 0.5) CoinLine(Loc.T("craftsteps.plusHeld"), plan.HeldInputs, Theme.Text);
            if (plan.ShardCost > 0.5) CoinLine(Loc.T("craftsteps.plusShards"), plan.ShardCost, Theme.Text);
            if (plan.BuyAll > plan.FullCost + 0.5) CoinLine(Loc.T("craftsteps.saves"), plan.BuyAll - plan.FullCost, Theme.Good, big: true);
            else Line(Loc.T("craftsteps.buyIsCheapest"), Theme.Muted);
            if (plan.Shards > 0) Line(ShardText(plan.Shards), Theme.Muted);
            if (plan.Steps.Any(s => s.Kind == CraftStep.Promote) || plan.Suggestions.Count > 0) Line(GoldVsMaterials, Theme.Muted);
            if (plan.Unpriced.Count > 0) Line(Loc.F("craftsteps.unpriced", string.Join(", ", plan.Unpriced.OrderBy(s => s))), Theme.Muted);

            var n = 0;
            void Group(string title, string kind, System.Func<CraftStep, string> text)
            {
                var steps = plan.Steps.Where(s => s.Kind == kind).ToList();
                if (steps.Count == 0) return;
                Section(title);
                foreach (var s in steps) Step((++n) + ".", text(s), s.Copper, s.Note, kind == CraftStep.Buy ? mats.FirstOrDefault(m => m.Key == s.Key) : null, model);
            }
            Group(Loc.T("craftsteps.group.buy"), CraftStep.Buy, s => Loc.F("craftsteps.buy", Text.N(s.Qty), s.Name));
            Group(Loc.T("craftsteps.group.vendor"), CraftStep.Vendor, s => Loc.F("craftsteps.buyFrom", Text.N(s.Qty), s.Name, Words.Where(s.Where)));
            Group(Loc.T("craftsteps.group.get"), CraftStep.Get, s => string.IsNullOrEmpty(s.Where) ? Loc.F("craftsteps.get", Text.N(s.Qty), s.Name) : Loc.F("craftsteps.get.where", Text.N(s.Qty), s.Name, Words.Where(s.Where)));
            Group(Loc.T("craftsteps.group.promote"), CraftStep.Promote, ForgeText);
            Group(Loc.T("craftsteps.group.make"), CraftStep.Make, s => string.IsNullOrEmpty(s.Where) ? Loc.F("craftsteps.make", s.Note, Text.N(s.Qty), s.Name) : Loc.F("craftsteps.make.at", s.Note, Text.N(s.Qty), s.Name, Words.Where(s.Where)));
            if (plan.Steps.Any(s => s.Kind == CraftStep.Promote))
                Line(Loc.T("craftsteps.random"), Theme.Muted);
            if (plan.Suggestions.Count > 0)
            {
                Section(Loc.T("craftsteps.suggestions"));
                Line(Loc.F("craftsteps.suggestions.tip", Pct(BuyVsCraft.SureMargin)), Theme.Muted);
                foreach (var s in plan.Suggestions) Step("?", ForgeText(s), s.Copper, s.Note);
            }
        }

        private void Build()
        {
            _win = PopupWindow.Create("CraftSteps", new Point(620, 760), new Point(500, 200));
            _win.Title = Loc.T("craftsteps.title");
            _tint = PopupWindow.Tint(_win);
            _body = new FlowPanel
            {
                Parent = _win, Size = _win.ContentRegion.Size, CanScroll = true,
                FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 6), OuterControlPadding = new Vector2(8, 4),
            };
            _w = _body.Width - Ui.ScrollW - 16;
        }

        private static string ForgeText(CraftStep s) => s.Qty == 1 ? Loc.F("craftsteps.forge.one", s.Name, Text.N(s.Qty)) : Loc.F("craftsteps.forge", s.Name, Text.N(s.Qty));

        private void Step(string mark, string text, double? copper, string note, MaterialRow mat = null, TrackerModel model = null)
        {
            var row = new FlowPanel { Parent = _body, Width = _w, HeightSizingMode = SizingMode.AutoSize, FlowDirection = ControlFlowDirection.LeftToRight, ControlPadding = new Vector2(8, 2) };
            new Label { Parent = row, Text = mark, Width = 30, Height = 20, Font = Theme.BodyFont, TextColor = Theme.Accent, VerticalAlignment = VerticalAlignment.Middle };
            var priced = copper.HasValue && copper.Value > 0;
            // Item names in the step get their icon and rarity colour; the coins keep a fixed slot on the right.
            // Trading post buys get the "$" price mark before the name.
            if (mat != null) ItemUi.PriceMark(row, model, mat, 20);
            ItemText.Block(row, _w - 38 - (mat != null ? ItemUi.MarkW + 8 : 0) - (priced ? CoinsW : 0), text, Theme.BodyFont, Theme.Text);
            if (priced) Ui.Coins(row, (long)System.Math.Round(copper.Value));
            if (!string.IsNullOrEmpty(note))
                ItemText.Block(_body, _w - 38, note, Theme.SmallFont, Theme.Muted).Left = 38;
        }

        private void Section(string text) =>
            Ui.SectionLabel(_body, _w, text);

        private void Line(string text, Color color) => ItemText.Block(_body, _w, text, Theme.SmallFont, color);

        private void CoinLine(string text, double copper, Color color, bool big = false) => Ui.CoinLine(_body, _w, text, copper, color, big);

        /// <summary>Unsubscribes from the switches and prices and disposes the window.</summary>
        public void Dispose()
        {
            _own.SettingChanged -= OnOwnChanged;
            _promote.SettingChanged -= OnOwnChanged;
            Prices.Changed -= OnPricesChanged;
            _win?.Dispose();
        }
    }
}
