// Small-caption head row shown above a table of item rows.
// Used by the History, Materials and Timegate tabs and the Farm and Shopping list windows.
using System;
using Blish_HUD.Controls;

namespace LLLA.UI
{
    /// <summary>The small-caption head row above a table of item rows.</summary>
    internal static class TableHead
    {
        /// <summary>
        /// A head row: a spacer over the item icon, one caption per column (<paramref name="tipOf"/> gives a column's tooltip),
        /// then an optional caption of width <paramref name="tailW"/> for the tail cell.
        /// </summary>
        public static FlowPanel Add(Container parent, int w, int[] cols, string[] titles, int tailW = 0, string tailTitle = null, Func<int, string> tipOf = null)
        {
            var head = Ui.Row(parent, w);
            Ui.Spacer(head, 8 + ItemUi.IconCellW);
            for (var i = 0; i < cols.Length; i++)
            {
                var label = Ui.SmallHead(head, cols[i], titles[i]);
                if (tipOf != null) label.BasicTooltipText = Ui.Tip(tipOf(i));
            }
            if (tailTitle != null) Ui.SmallHead(head, tailW, tailTitle);
            return head;
        }
    }
}
