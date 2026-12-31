// The trading post price switch (order or instant), merged into the Buy button.
// It relabels itself when Prices.Changed fires, so every instance stays in step. Redraws drop these buttons without disposing
// them, so they are held weakly.
using System;
using System.Linq;
using Blish_HUD.Controls;
using LLLA.Core;

namespace LLLA.UI
{
    /// <summary>The "Buy: order / instant" button (<see cref="Prices"/>): the Buy filter and the price switch in one.</summary>
    public static class PriceSwitch
    {
        private static readonly WeakActions Live = new WeakActions();

        static PriceSwitch() => Prices.Changed += Live.Run;

        /// <summary>Relabels <paramref name="b"/> on every price change until it is disposed or dropped by a redraw.</summary>
        private static void Keep(StandardButton b, Action relabel)
        {
            Live.Add(b, relabel);
            b.Disposed += (s, e) => Live.Remove(b);
        }

        private static string PriceTip => Loc.T("price.tip");

        private static string Way => Prices.Instant ? Loc.T("price.way.instant") : Loc.T("price.way.order");

        /// <summary>The Buy filter's label: "Buy: order", with <paramref name="extra"/> after "Buy" and brackets while it is the filter on.</summary>
        public static string BuyText(bool on, string extra = "") =>
            on ? "[ " + BuyText(false, extra) + " ]" : MatGroup.Label(MatGroup.Buy) + extra + ": " + Way;

        /// <summary>
        /// The Buy filter with the price switch in it. The first click calls <paramref name="select"/> (show only what you buy);
        /// once <paramref name="on"/> says it is the filter on, a click switches order / instant.
        /// </summary>
        public static StandardButton AddBuy(Container parent, int width, Func<bool> on, Action select, string tip, string extra = "")
        {
            // wide enough for both price ways with the filter on, so a long translation stays inside the button
            var wide = new[] { "price.way.order", "price.way.instant" }.Max(way => Ui.FitW("[ " + MatGroup.Label(MatGroup.Buy) + extra + ": " + Loc.T(way) + " ]", width));
            var b = new StandardButton { Parent = parent, Width = wide };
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
            Keep(b, Relabel);
            return b;
        }

        /// <summary>Only the price switch, labelled as the Buy button, where there is no Buy filter (the step-by-step and shopping windows).</summary>
        public static StandardButton Add(Container parent, int width = 150)
        {
            var b = new StandardButton
            {
                Parent = parent, Width = width,
                BasicTooltipText = Loc.F("price.tip.all", PriceTip),
            };
            void Relabel() => b.Text = BuyText(false);
            b.Click += (s, e) => Prices.Toggle?.Invoke();
            Relabel();
            Keep(b, Relabel);
            return b;
        }
    }
}
