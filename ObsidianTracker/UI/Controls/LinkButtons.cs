// Buttons for waypoints and web links, all of one width.
using System;
using System.Diagnostics;
using System.Linq;
using Blish_HUD.Controls;
using LLLA.Core;

namespace LLLA.UI
{
    /// <summary>The waypoint and link buttons of the cards, guides and pop-up windows.</summary>
    internal static class LinkButtons
    {
        /// <summary>Width of a card button (WP, Wiki, Done, Untrack), in pixels.</summary>
        internal static int BtnW => new[] { "today.track", "today.untrack", "today.undo", "status.done" }.Max(k => Ui.FitW(Loc.T(k), 62));

        /// <summary>
        /// WP: copies the chat code and pastes it when the chat box is already open (see <see cref="ItemUi.ToChat"/>).
        /// GW2 only opens the map on a waypoint when its link is clicked in a sent message, so the user sends it with Enter.
        /// </summary>
        internal static void AddWp(Container parent, string code, string name)
        {
            if (string.IsNullOrEmpty(code)) return;
            Button(parent, Loc.T("today.wp"), (name ?? Loc.T("today.waypoint")) + "\n" + code + "\n" + Loc.T("today.wp.tip"),
                () => ItemUi.ToChat(code, WpLabel(name)));
        }

        /// <summary>"Waypoint NAME" for the copy notice; GW2 names already ending in "Waypoint" stay as they are.</summary>
        internal static string WpLabel(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return Loc.T("today.waypoint");
            return name.IndexOf("Waypoint", StringComparison.OrdinalIgnoreCase) >= 0 ? name : Loc.F("today.waypoint.named", name);
        }

        /// <summary>A button of the shared width, with an optional icon.</summary>
        internal static void Button(Container parent, string text, string tooltip, Action onClick, Blish_HUD.Content.AsyncTexture2D icon = null)
        {
            var b = new StandardButton { Parent = parent, Text = text, Width = BtnW, BasicTooltipText = string.IsNullOrEmpty(tooltip) ? null : Ui.Tip(tooltip) };
            if (icon != null) { b.Icon = icon; b.ResizeIcon = true; }
            b.Click += (s, e) => onClick();
        }

        /// <summary>Opens an http(s) <paramref name="url"/> in the browser; other text is ignored, and a failure shows a screen notification.</summary>
        internal static void OpenLink(string url)
        {
            if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return;
            try { Process.Start(url); } catch (Exception) { Notice.ShowNow(Loc.T("today.openFailed")); }
        }
    }
}
