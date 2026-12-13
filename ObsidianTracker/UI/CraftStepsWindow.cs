// Step by step window: the cheapest way to make the selected recipe part, as numbered steps.
// Opened from the Crafting tab; the two switches are shared with it.
using System.Collections.Generic;
using System.Linq;
using Blish_HUD;
using Blish_HUD.Content;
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
        // The last Show, to refill the window when a switch changes.
        private System.Action _reshow;

        /// <summary>Creates the window object (the window itself is built on the first <see cref="Show"/>); <paramref name="own"/> and <paramref name="promote"/> are the shared switches.</summary>
        public CraftStepsWindow(SettingEntry<bool> own, SettingEntry<bool> promote)
        {
            _own = own;
            _promote = promote;
            _own.SettingChanged += OnOwnChanged;
            _promote.SettingChanged += OnOwnChanged;
            Prices.Changed += OnPricesChanged;
        }

        /// <summary>Size of the two stacked switches.</summary>
        public const int SwitchesW = 190, SwitchesH = 86;

        /// <summary>The "Use own materials" and "Allow promotion" switches, one under the other, the same in the Craft &amp; Forge tab and this window.</summary>
        public static void Switches(Container parent, SettingEntry<bool> own, SettingEntry<bool> promote)
        {
            var col = new FlowPanel { Parent = parent, Width = SwitchesW, Height = SwitchesH, FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 4) };
            Switch(col, own, "Use own materials", SwitchesW,
                   "ON: what you hold is used first and the prices are for what you still lack.\nOFF: prices from scratch, as if you held nothing.");
            Switch(col, promote, "Allow promotion", SwitchesW,
                   "ON: forges a material from the tier below when that saves at least " + Pct(BuyVsCraft.SureMargin) + ", your own inputs counted at their price.\n"
                   + "Smaller gains are only suggested. Less gold spent can still mean more value used up in materials.\nOFF: every material is bought outright, no Mystic Forge gamble.");
            PriceSwitch.Add(col, SwitchesW);
        }

        /// <summary>The warning shown wherever a promotion saving is: wallet gold is not the whole cost.</summary>
        public const string GoldVsMaterials =
            "Gold or materials: a promotion can spend less gold yet use up materials worth more than it saves. "
            + "These savings count every input at its trading post price, your own included, and use average yields: "
            + "bad rolls can turn a small gain into a loss.";

        /// <summary>"Plus N Spirit Shards (...)": the shards the promotions take, with their value when one is set in Settings; "" for none.</summary>
        public static string ShardText(long shards) =>
            shards <= 0 ? "" : "Plus " + Text.N(shards) + " Spirit Shard" + (shards == 1 ? "" : "s") + " for Philosopher's Stones"
                + (Prices.Shard > 0 ? ", counted at your Settings value." : ", not in the gold (set a value in Settings).");

        /// <summary>A share from 0 to 1 as a whole percent, for example "5%".</summary>
        public static string Pct(double share) => System.Math.Round(100 * share) + "%";

        private static void Switch(Container parent, SettingEntry<bool> entry, string text, int width, string tip)
        {
            var b = new StandardButton { Parent = parent, Width = width, Text = text + ": " + (entry.Value ? "ON" : "OFF"), BasicTooltipText = tip };
            b.Click += (s, e) => entry.Value = !entry.Value;
        }

        private void OnPricesChanged()
        {
            if (_win != null && _win.Visible) _reshow?.Invoke();
        }

        private void OnOwnChanged(object sender, ValueChangedEventArgs<bool> e)
        {
            if (_win != null && _win.Visible) _reshow?.Invoke();
        }

        /// <summary>Fills and shows the window for <paramref name="node"/>; <paramref name="mats"/> are the materials the plan is priced from and <paramref name="nameColor"/> tints the title. Refills itself on a price or switch change while visible.</summary>
        public void Show(RecipeNode node, string iconUrl, IList<MaterialRow> mats, Color? nameColor = null, TrackerModel model = null)
        {
            if (_win == null) Build();
            _reshow = () => { Prices.Apply(mats); Show(node, iconUrl, mats, nameColor, model); };
            var own = _own.Value;
            var plan = CraftSteps.For(node, mats, own, _promote.Value);
            var shown = node.Alt && node.For != null ? node.For : node;
            _win.Subtitle = shown.Name;
            _body.ClearChildren();

            Switches(_body, _own, _promote);
            var head = new Panel { Parent = _body, Width = _w, Height = BigIcon + 4 };
            var tx = 0;
            if (iconUrl != null)
            {
                new Image { Parent = head, Size = new Point(BigIcon, BigIcon), Texture = GameService.Content.GetRenderServiceTexture(iconUrl) };
                tx = BigIcon + 10;
            }
            new Label { Parent = head, Location = new Point(tx, 0), Size = new Point(_w - tx, 26), Text = shown.Name, Font = Theme.SectionFont, TextColor = nameColor ?? Theme.TitleC, ShowShadow = true };
            new Label { Parent = head, Location = new Point(tx, 28), Size = new Point(_w - tx, 20), Text = own ? "One, after what you hold." : "One, from scratch (as if you held nothing).", Font = Theme.SmallFont, TextColor = Theme.Muted };

            Section("Buy all vs cheapest");
            CoinLine(own ? "Buy what you lack (" + Prices.Words + "):" : "Buy every material (" + Prices.Words + "):", plan.BuyAll, Theme.Text);
            CoinLine("Cheapest way, gold to spend (steps below):", plan.Cheapest, Theme.Good);
            if (plan.HeldInputs > 0.5) CoinLine("Plus your own materials it forges with, at their price:", plan.HeldInputs, Theme.Text);
            if (plan.ShardCost > 0.5) CoinLine("Plus Spirit Shards, at your Settings value:", plan.ShardCost, Theme.Text);
            if (plan.BuyAll > plan.FullCost + 0.5) CoinLine("The cheapest way saves, on average:", plan.BuyAll - plan.FullCost, Theme.Good, big: true);
            else Line("Buying every material is already the cheapest way right now.", Theme.Muted);
            if (plan.Shards > 0) Line(ShardText(plan.Shards), Theme.Muted);
            if (plan.Steps.Any(s => s.Kind == CraftStep.Promote) || plan.Suggestions.Count > 0) Line(GoldVsMaterials, Theme.Muted);
            if (plan.Unpriced.Count > 0) Line("Not counted (no trading post price): " + string.Join(", ", plan.Unpriced.OrderBy(s => s)), Theme.Muted);

            var n = 0;
            void Group(string title, string kind, System.Func<CraftStep, string> text)
            {
                var steps = plan.Steps.Where(s => s.Kind == kind).ToList();
                if (steps.Count == 0) return;
                Section(title);
                foreach (var s in steps) Step((++n) + ".", text(s), s.Copper, s.Note, kind == CraftStep.Buy ? mats.FirstOrDefault(m => m.Key == s.Key) : null, model);
            }
            Group("Buy on the trading post", CraftStep.Buy, s => "Buy " + Text.N(s.Qty) + " " + s.Name);
            Group("Buy from vendors", CraftStep.Vendor, s => "Buy " + Text.N(s.Qty) + " " + s.Name + " from " + s.Where);
            Group("Get", CraftStep.Get, s => "Get " + Text.N(s.Qty) + " " + s.Name + (string.IsNullOrEmpty(s.Where) ? "" : " (" + s.Where + ")"));
            Group("Forge promotions, lowest tier first", CraftStep.Promote, s => "Forge " + s.Name + " " + Text.N(s.Qty) + " time" + (s.Qty == 1 ? "" : "s"));
            Group("Make the parts, in this order", CraftStep.Make, s => s.Note + " " + Text.N(s.Qty) + " " + s.Name + (string.IsNullOrEmpty(s.Where) ? "" : " at " + s.Where));
            if (plan.Steps.Any(s => s.Kind == CraftStep.Promote))
                Line("Promotion yields are random: the counts use the average, so keep some spare.", Theme.Muted);
            if (plan.Suggestions.Count > 0)
            {
                Section("Suggestions (small gain, not in the steps)");
                Line("These promotions beat buying on average by less than " + Pct(BuyVsCraft.SureMargin) + ", so the steps buy instead. Average gain on the right.", Theme.Muted);
                foreach (var s in plan.Suggestions) Step("?", "Forge " + s.Name + " " + Text.N(s.Qty) + " time" + (s.Qty == 1 ? "" : "s"), s.Copper, s.Note);
            }

            _win.Show();
            _win.BringWindowToFront();
        }

        private void Build()
        {
            _win = new StandardWindow(
                AsyncTexture2D.FromAssetId(155985),
                new Rectangle(40, 26, 913, 691),
                new Rectangle(44, 34, 905, 679),
                new Point(620, 760))
            {
                Parent = GameService.Graphics.SpriteScreen,
                Title = "Step by step",
                Location = new Point(500, 200),
                SavesPosition = true,
                Id = ModuleIds.Window("CraftSteps"),
            };
            new Panel { Parent = _win, Location = new Point(-8, -8), Size = _win.ContentRegion.Size + new Point(16, 16), BackgroundColor = Theme.Shade };
            _body = new FlowPanel
            {
                Parent = _win, Size = _win.ContentRegion.Size, CanScroll = true,
                FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 6), OuterControlPadding = new Vector2(8, 4),
            };
            _w = _body.Width - Ui.ScrollW - 16;
        }

        private void Step(int n, string text, double? copper, string note) => Step(n + ".", text, copper, note);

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
