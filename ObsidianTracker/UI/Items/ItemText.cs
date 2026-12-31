// Text blocks that show item names with their icon and rarity colour.
// Used wherever the window shows free text: step lists, notes and info lines.
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using MonoGame.Extended.BitmapFonts;
using LLLA.Core;

namespace LLLA.UI
{
    /// <summary>
    /// Text anywhere in the window (step lists, notes, info lines) with the same item look as the Guides tab:
    /// each item name it holds gets its small icon and its rarity colour. Text that names no item stays a plain label.
    /// </summary>
    internal static class ItemText
    {
        /// <summary>The tracked armor's guide mentions (set + shared); rebuilt with the window on a set switch.</summary>
        public static ItemMentions Matcher;

        /// <summary>A wrapping text block <paramref name="width"/> wide.</summary>
        public static Control Block(Container parent, int width, string text, BitmapFont font, Color color, string tip = null)
        {
            var runs = Matcher?.Split(text ?? "");
            if (runs != null && runs.Exists(r => r.Item != null))
                return new RichText(runs, font, color, tip, width) { Parent = parent };
            return new Label
            {
                Parent = parent, Width = width, AutoSizeHeight = true, WrapText = true, Font = font,
                Text = text ?? "", TextColor = color, BasicTooltipText = string.IsNullOrEmpty(tip) ? null : Ui.Tip(tip),
            };
        }
    }
}
