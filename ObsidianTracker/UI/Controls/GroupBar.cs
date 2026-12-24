// Row of group filter buttons shown above a material table.
// Used by the tabs with a material table, such as History and the Farm window.
using LLLA.Core;
using System;
using System.Collections.Generic;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;

namespace LLLA.UI
{
    /// <summary>The row of group filter buttons above a material table.</summary>
    internal static class GroupBar
    {
        /// <summary>
        /// A 32 px button row with one button per group (<see cref="MatGroup"/> ids); a click calls <paramref name="set"/>. With <paramref name="disableCurrent"/>
        /// the button of the group <paramref name="get"/> returns is greyed out; <paramref name="perButton"/> runs after each button is added.
        /// With <paramref name="prices"/> off (tables of quantities only, as History and the farm session window) Buy is a plain filter.
        /// </summary>
        public static FlowPanel Create(Container parent, int w, IEnumerable<string> groups, Func<string> get, Action<string> set,
                                       bool disableCurrent, Action<StandardButton, string> perButton = null, bool prices = true)
        {
            var bar = new FlowPanel { Parent = parent, Width = w, Height = 32, FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(6, 0) };
            foreach (var g in groups)
            {
                StandardButton b;
                // Buy is the filter and the price switch in one: never greyed out, as its second click switches the price.
                if (prices && g == MatGroup.Buy)
                    b = PriceSwitch.AddBuy(bar, 140, () => get() == g, () => set(g), Loc.T("groups.buyTip"));
                else
                {
                    var label = MatGroup.Label(g);
                    b = new StandardButton { Parent = bar, Text = label, Width = Ui.FitW(label, label.Length > 6 ? 150 : 80), Enabled = !disableCurrent || g != get() };
                    b.Click += (s, e) => set(g);
                }
                perButton?.Invoke(b, g);
            }
            return bar;
        }
    }
}
