// The trading post price switch (order or instant), merged into the Buy button.
// It relabels itself when Prices.Changed fires, so every instance stays in step.
using System;
using Blish_HUD.Controls;
using LLLA.Core;

namespace LLLA.UI
{
    /// <summary>The "Buy: order / instant" button (<see cref="Prices"/>): the Buy filter and the price switch in one.</summary>
    public static class PriceSwitch
    {
        /// <summary>The material group name of things bought on the trading post (the Buy filter).</summary>
        public const string BuyGroup = "Buy";
        private static string PriceTip => Loc.T("price.tip");

        private static string Way => Prices.Instant ? Loc.T("price.way.instant") : Loc.T("price.way.order");

        /// <summary>The Buy filter's label: "Buy: order", with <paramref name="extra"/> after "Buy" and brackets while it is the filter on.</summary>
        public static string BuyText(bool on, string extra = "") =>
            on ? "[ Buy" + extra + ": " + Way + " ]" : "Buy" + extra + ": " + Way;

        /// <summary>Whether <paramref name="b"/> is a Buy filter button from <see cref="AddBuy"/>.</summary>
        public static bool IsBuy(StandardButton b) => b.Text.StartsWith("Buy") || b.Text.StartsWith("[ Buy");

        /// <summary>
        /// The Buy filter with the price switch in it. The first click calls <paramref name="select"/> (show only what you buy);
        /// once <paramref name="on"/> says it is the filter on, a click switches order / instant.
        /// </summary>
        public static StandardButton AddBuy(Container parent, int width, Func<bool> on, Action select, string tip, string extra = "")
        {
            var b = new StandardButton { Parent = parent, Width = width };
            void Relabel()
            {
                b.Text = BuyText(on(), extra);
                b.BasicTooltipText = tip + "\n" + (on() ? Loc.T("price.again") : Loc.T("price.once")) + "\n" + PriceTip;
            }
            b.Click += (s, e) =>
            {
                if (on()) Prices.Toggle?.Invoke();
                else select();
                Relabel();
            };
            Relabel();
            Prices.Changed += Relabel;
            b.Disposed += (s, e) => Prices.Changed -= Relabel;
            return b;
        }

        /// <summary>Only the price switch, labelled as the Buy button, where there is no Buy filter (Craft &amp; Forge).</summary>
        public static StandardButton Add(Container parent, int width = 150)
        {
            var b = new StandardButton
            {
                Parent = parent, Width = width,
                BasicTooltipText = Loc.F("price.tip.all", PriceTip),
            };
            void Relabel() => b.Text = "Buy: " + Way;
            b.Click += (s, e) => Prices.Toggle?.Invoke();
            Relabel();
            Prices.Changed += Relabel;
            b.Disposed += (s, e) => Prices.Changed -= Relabel;
            return b;
        }
    }
}
