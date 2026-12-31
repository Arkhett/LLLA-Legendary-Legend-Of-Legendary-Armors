// Settings tab: the list of tracked sets of "Farm more than one legendary set".
using System;
using System.Collections.Generic;
using System.Linq;
using Blish_HUD.Controls;
using LLLA.Core;

namespace LLLA.UI
{
    /// <summary>One row per tracked set (set, weight or item, copies, up, remove) and the "+" below them.</summary>
    internal static class TrackedRows
    {
        /// <summary>
        /// Adds the rows of <paramref name="list"/> to <paramref name="rows"/>; <paramref name="changed"/> gets the new list after each
        /// change, <paramref name="copies"/> adds the number of copies to a row. A row offers only sets, weights and items no other row has.
        /// </summary>
        public static void Add(OptionRows rows, IList<TrackedSet> list, IList<SetDef> sets, Action<List<TrackedSet>> changed, Action<Container, TrackedSet> copies)
        {
            // the same columns in every row; the last ones keep their room when an item's name is long
            var gear = list.Any(t => t.Piece != null);
            int upW = Ui.FitW(Loc.T("options.up"), BtnW), removeW = Ui.FitW(Loc.T("options.remove"), BtnW);
            var setW = Widest(sets.Select(d => d.Label), 180);
            var used = 24 + setW + (gear ? PiecePickers.StepW + Gap : 0) + (list.Count > 1 ? upW + removeW + 2 * Gap : 0) + 2 * Gap;
            var pickW = Math.Min(Math.Max(WeightW, rows.W - used), Widest(list.SelectMany((t, i) => TrackedList.PicksFor(list, i, t.Set, sets).Select(p => PickText(t, p))), WeightW));
            for (var i = 0; i < list.Count; i++)
            {
                var at = i;
                var mine = list[i];
                var row = rows.Row();
                new Label { Parent = row, Text = (i + 1) + ".", Width = 24, Height = OptionRows.RowH, TextColor = Theme.Text, Font = Theme.BodyFont, BasicTooltipText = Ui.Tip(Loc.T("options.multi.tip")) };
                var free = TrackedList.SetsFor(list, at, sets).Select(id => sets.First(d => d.Id == id)).ToList();
                Pick(row, setW, free.Select(d => d.Label).ToList(), free.FindIndex(d => d.Id == mine.Set), i == 0 ? Loc.T("options.set.tip") : Loc.T("options.setMore.tip"),
                    n => changed(TrackedList.Change(list, at, free[n].Id, mine.Weight, sets)));
                if (mine.Pick == SetDef.NoWeight) Ui.Spacer(row, pickW);
                else
                {
                    var picks = TrackedList.PicksFor(list, at, mine.Set, sets);
                    Pick(row, pickW, picks.Select(p => PickText(mine, p)).ToList(), picks.IndexOf(mine.Pick), mine.Piece != null ? Loc.T("options.item.tip") : Loc.T("options.weight.tip"),
                        n => changed(TrackedList.Change(list, at, mine.Set, picks[n], sets)));
                }
                if (gear) copies(row, mine);
                if (list.Count == 1) continue;
                if (i == 0) Ui.Spacer(row, upW);
                else Button(row, Loc.T("options.up"), Loc.T("options.up.tip"), BtnW, () => changed(TrackedList.Up(list, at)));
                Button(row, Loc.T("options.remove"), Loc.T("options.remove.tip"), BtnW, () => changed(TrackedList.Remove(list, at)));
            }
            var more = TrackedList.Free(list, sets).Count > 0;
            Button(rows.Row(), "+", more ? Loc.T("options.add.tip") : Loc.T("options.add.none"), 40, () => changed(TrackedList.Add(list, sets))).Enabled = more;
        }

        /// <summary>Gap: the space <see cref="OptionRows.Row"/> leaves between controls.</summary>
        private const int WeightW = 110, BtnW = 80, Gap = 12;

        private static string PickText(TrackedSet row, string pick) => row.Piece != null ? Words.Slot(pick) : Words.Weight(pick);

        /// <summary>Width of a dropdown that shows every one of <paramref name="items"/> whole.</summary>
        private static int Widest(IEnumerable<string> items, int min) =>
            items.Select(i => (int)Math.Ceiling(Blish_HUD.GameService.Content.DefaultFont14.MeasureString(i).Width) + 44).DefaultIfEmpty(min).Max(w => Math.Max(w, min));

        private static void Pick(Container row, int width, List<string> items, int shown, string tip, Action<int> picked)
        {
            var pick = new Dropdown { Parent = row, Width = width, BasicTooltipText = Ui.Tip(tip) };
            foreach (var i in items) pick.Items.Add(i);
            if (shown >= 0) pick.SelectedItem = items[shown];
            pick.ValueChanged += (s, e) => { var n = items.IndexOf(e.CurrentValue); if (n >= 0 && n != shown) picked(n); };
        }

        private static StandardButton Button(Container row, string text, string tip, int width, Action click)
        {
            var b = new StandardButton { Parent = row, Text = text, Width = Ui.FitW(text, width), BasicTooltipText = Ui.Tip(tip) };
            b.Click += (s, e) => click();
            return b;
        }
    }
}
