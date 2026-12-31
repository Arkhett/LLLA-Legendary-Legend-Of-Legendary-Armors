// The info card at the bottom of a tab: titled sections, text lines split into pieces, and rows of controls.
// Used by the Materials, Pieces and other tabs for their optional extras.
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using LLLA.Core;

namespace LLLA.UI
{
    /// <summary>The info card at the bottom of a tab: optional extras in titled sections, long lists one item per line.</summary>
    internal static class MoreInfo
    {
        private const int Pad = 12;

        /// <summary>Adds the card to the end of <paramref name="list"/>; fill it with <see cref="Title"/>, <see cref="Lines"/> and <see cref="Row"/>.</summary>
        public static Card Attach(Container list, int width) => new Card
        {
            Parent = list, Width = width, HeightSizingMode = SizingMode.AutoSize, Background = Theme.Card, Hover = false,
            FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 6), OuterControlPadding = new Vector2(Pad, 10),
        };

        /// <summary>Inner width of a card made by <see cref="Attach"/>.</summary>
        public static int Inner(Container card) => card.Width - 2 * Pad - 4;

        /// <summary>A section title inside the card.</summary>
        public static void Title(Container card, string text, string tip = null)
        {
            var h = new Heading(text, Inner(card), Theme.BodyFont) { Parent = card };
            if (tip != null) h.BasicTooltipText = Ui.Tip(tip);
        }

        /// <summary>
        /// One info line, split into readable pieces (see <see cref="InfoText"/>): each piece on its own line,
        /// lists as bullets in one to three columns.
        /// </summary>
        public static void Lines(Container card, string line, Color color, string tip = null)
        {
            var w = Inner(card);
            foreach (var p in InfoText.Split(line))
            {
                if (!p.IsList)
                {
                    ItemText.Block(card, w, p.Plain, Theme.BodyFont, color, tip);
                    continue;
                }
                if (p.Head != "")
                    new Label { Parent = card, Width = w, AutoSizeHeight = true, WrapText = true, Font = Theme.BodyFont, Text = p.Head + ":", TextColor = Theme.Head, BasicTooltipText = tip == null ? null : Ui.Tip(tip) };
                var cols = InfoText.Columns(p.Items);
                var grid = new FlowPanel
                {
                    Parent = card, Width = w, HeightSizingMode = SizingMode.AutoSize, FlowDirection = ControlFlowDirection.LeftToRight,
                    ControlPadding = new Vector2(0, 2), OuterControlPadding = new Vector2(16, 0),
                };
                var cw = (w - 16) / cols;
                foreach (var item in p.Items)
                    ItemText.Block(grid, cw, "- " + item, Theme.SmallFont, color, tip);
            }
        }

        /// <summary>A row of controls (buttons, counters) inside the card.</summary>
        public static FlowPanel Row(Container card) => new FlowPanel
        {
            Parent = card, Width = Inner(card), HeightSizingMode = SizingMode.AutoSize,
            FlowDirection = ControlFlowDirection.LeftToRight, ControlPadding = new Vector2(10, 0),
        };
    }
}
