// The window frame shared by the pop-up windows.
using Blish_HUD;
using Blish_HUD.Content;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using LLLA.Core;

namespace LLLA.UI
{
    /// <summary>Makes the pop-up windows: Blish HUD's stone window, tinted, at a position that is saved.</summary>
    internal static class PopupWindow
    {
        /// <summary>A hidden window of <paramref name="size"/>; <paramref name="id"/> names its saved position, <paramref name="at"/> is the first one.</summary>
        public static StandardWindow Create(string id, Point size, Point at) => new StandardWindow(
            AsyncTexture2D.FromAssetId(155985),
            new Rectangle(40, 26, 913, 691),
            new Rectangle(44, 34, 905, 679),
            size)
        {
            Parent = GameService.Graphics.SpriteScreen,
            Location = at,
            SavesPosition = true,
            Id = ModuleIds.Window(id),
        };

        /// <summary>The set's tint over the window texture; added first, so it lies behind the content.</summary>
        public static Panel Tint(StandardWindow win) => new Panel
        {
            Parent = win, Location = new Point(-8, -8), Size = win.ContentRegion.Size + new Point(16, 16), BackgroundColor = Theme.Shade,
        };
    }
}
