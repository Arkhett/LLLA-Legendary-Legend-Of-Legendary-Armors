// The marks that tell the tracked legendaries apart on a tab that shows them all ("Unify all tracked legendary tabs").
// Used by the Today, Timegate, Requirements, Materials, Craft & Forge, Pieces and History tabs and the shopping list.
using System;
using System.Collections.Generic;
using System.Linq;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using LLLA.Core;

namespace LLLA.UI
{
    /// <summary>Name tags, row tint and section band of a tracked legendary, all in its colour (<see cref="RowColors"/>).</summary>
    internal static class SetTags
    {
        private const int MaxTags = 3;
        private static Dictionary<string, string> _names = new Dictionary<string, string>();

        /// <summary>Set by the module: the colour of a tracked row (<see cref="TrackerModel.Key"/>) as [r, g, b].</summary>
        public static Func<string, int[]> ColorOf = row => null;

        /// <summary>Takes the names of the tracked legendaries; two with the same one get their weight added.</summary>
        public static void Track(IEnumerable<TrackerModel> models)
        {
            var names = new Dictionary<string, string>();
            foreach (var same in models.GroupBy(m => Words.SetName(m.Req, true)))
                foreach (var m in same) names[m.Key] = same.Count() > 1 ? Words.WithWeight(same.Key, m.Req) : same.Key;
            _names = names;
        }

        /// <summary>The short name of a tracked legendary.</summary>
        public static string Name(TrackerModel m) => _names.TryGetValue(m.Key, out var n) ? n : Words.SetName(m.Req, true);

        /// <summary>The colour of a tracked legendary.</summary>
        public static Color Color(TrackerModel m) => ColorOfRow(m.Key);

        /// <summary>The colour of a tracked row, by its key; the accent colour when it has none.</summary>
        public static Color ColorOfRow(string row)
        {
            var c = ColorOf(row);
            return c == null ? Theme.Accent : new Color(c[0], c[1], c[2]);
        }

        /// <summary>
        /// The tags of the legendaries that share a row, wrapping inside <paramref name="width"/>: at most three, then "+N" with the others
        /// in its tooltip. <paramref name="tip"/> gives the text of the n-th one, such as its own have / need.
        /// </summary>
        public static FlowPanel Add(Container parent, int width, IList<TrackerModel> of, Func<int, string> tip = null)
        {
            var box = new FlowPanel { Parent = parent, Width = width, HeightSizingMode = SizingMode.AutoSize, FlowDirection = ControlFlowDirection.LeftToRight, ControlPadding = new Vector2(4, 2) };
            string Line(int i) => Words.WithWeight(Words.SetName(of[i].Req), of[i].Req) + (tip == null ? "" : ": " + tip(i));
            var shown = of.Count > MaxTags ? MaxTags : of.Count;
            for (var i = 0; i < shown; i++)
                new Badge(Fit(Name(of[i]), width - 14), Color(of[i])) { Parent = box, BasicTooltipText = Ui.Tip(Line(i)) };
            if (of.Count > shown)
                new Badge("+" + (of.Count - shown), Theme.Muted) { Parent = box, BasicTooltipText = Ui.Tip(string.Join("\n", Enumerable.Range(shown, of.Count - shown).Select(Line))) };
            return box;
        }

        /// <summary>A cell that stacks an item's name and the tags of the legendaries that need it.</summary>
        public static FlowPanel Cell(Container row, int width) => new FlowPanel
        {
            Parent = row, Width = width, HeightSizingMode = SizingMode.AutoSize, FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 3),
        };

        /// <summary>Tints a row of one legendary with a faint shade of its colour; a shared row stays neutral.</summary>
        public static void Tint(Card row, IList<TrackerModel> of) { if (of.Count == 1) row.Tint = Faint(Color(of[0]), 0.05f); }

        /// <summary>
        /// <paramref name="color"/> half way to grey, at <paramref name="alpha"/>: a slight change of tone over the background
        /// that tells the legendaries apart without colouring the rows (user, 2026-12-31).
        /// </summary>
        private static Color Faint(Color color, float alpha) => Microsoft.Xna.Framework.Color.Lerp(color, Microsoft.Xna.Framework.Color.Gray, 0.5f) * alpha;

        /// <summary>The band above the section of one legendary, or of what several need when <paramref name="only"/> is null.</summary>
        public static Card Band(Container parent, int width, TrackerModel only)
        {
            var color = only == null ? Theme.Accent : Color(only);
            var band = Ui.RowCard(parent, width, color);
            band.Hover = false;
            band.Tint = Faint(color, 0.08f);
            new Label
            {
                Parent = band, Width = width - 24, Height = 24, Font = Theme.SectionFont, TextColor = color, VerticalAlignment = VerticalAlignment.Middle,
                Text = only == null ? Loc.T("unify.several") : Words.WithWeight(Words.SetName(only.Req), only.Req),
                BasicTooltipText = only == null ? Ui.Tip(Loc.T("unify.several.tip")) : null,
            };
            return band;
        }

        /// <summary>Opened around the build of a row: its Guide buttons open the guides of the first legendary that has it.</summary>
        public static IDisposable Guides(IEnumerable<TrackerModel> of)
        {
            var before = ItemUi.GuideRow;
            ItemUi.GuideRow = of.FirstOrDefault()?.Key;
            return new SetSwap.Undo(() => ItemUi.GuideRow = before);
        }

        private static string Fit(string text, int width)
        {
            bool Fits(string s) => Theme.TinyFont.MeasureString(s).Width <= width;
            if (Fits(text)) return text;
            var n = text.Length;
            while (n > 1 && !Fits(text.Substring(0, n).TrimEnd() + "...")) n--;
            return text.Substring(0, n).TrimEnd() + "...";
        }
    }
}
