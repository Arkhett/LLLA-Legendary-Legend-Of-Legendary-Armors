// Common frame of the list tabs: root column, summary row and scrolling list.
// Used by the Materials, Pieces and Map gifts tabs.
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;

namespace LLLA.UI
{
    /// <summary>The frame every list tab starts from: a root column, a summary row and a scrolling list below it.</summary>
    internal static class TabShell
    {
        /// <summary>The tab's root column, as big as its parent; <paramref name="w"/> is the content width left of the scroll bar.</summary>
        public static FlowPanel Root(Container parent, out int w)
        {
            var root = new FlowPanel
            {
                Parent = parent, Size = parent.ContentRegion.Size,
                FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 8),
            };
            w = root.Width - Ui.ScrollW;
            return root;
        }

        /// <summary>
        /// The summary row (holding the "Waiting for the first refresh..." line) and the scrolling list under it;
        /// the list is <paramref name="reserve"/> px shorter than the root and spaces its rows by <paramref name="rowGap"/>.
        /// </summary>
        public static void Body(FlowPanel root, int w, int reserve, int rowGap, out FlowPanel summary, out FlowPanel list)
        {
            summary = Ui.Summary(root, w);
            Ui.Cell(summary, w, "Waiting for the first refresh...", Theme.Muted, big: true);
            list = new FlowPanel
            {
                Parent = root, Size = new Point(root.Width, root.Height - reserve),
                FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, rowGap), CanScroll = true,
            };
        }

        /// <summary>Width of the top-right button row, and of one button in it.</summary>
        public const int CornerW = 140, CornerBtnW = 130;

        /// <summary>
        /// The tab's top-right button row ("Shopping list"), over the summary row: buttons added to it line up
        /// from the right edge, first added rightmost.
        /// </summary>
        public static FlowPanel Corner(Container parent) => new FlowPanel
        {
            Parent = parent, Location = new Point(parent.ContentRegion.Width - Ui.ScrollW - CornerW, 0), Size = new Point(CornerW, 30),
            FlowDirection = ControlFlowDirection.SingleRightToLeft, ControlPadding = new Vector2(6, 0),
        };

        /// <summary>A whole tab frame: <see cref="Root"/> then <see cref="Body"/>.</summary>
        public static FlowPanel Create(Container parent, int reserve, int rowGap, out int w, out FlowPanel summary, out FlowPanel list)
        {
            var root = Root(parent, out w);
            Body(root, w, reserve, rowGap, out summary, out list);
            return root;
        }
    }
}
