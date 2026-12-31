// Small building blocks shared by the tabs: cells, rows, bars, coins, tooltips and column maths.
// Used by the tab views and pop-up windows; colours come from Theme.
using System;
using System.Linq;
using Blish_HUD;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using LLLA.Core;

namespace LLLA.UI
{
    /// <summary>Small building blocks shared by the tabs: table cells, rows, separators, progress bars and money text.</summary>
    internal static class Ui
    {
        /// <summary>
        /// Scrolls a CanScroll panel to <paramref name="offset"/> pixels from its top. The panel's scrollbar (a sibling, not a child)
        /// owns the position as a 0-1 ScrollDistance, resets it to 0 whenever the content height changes and rewrites
        /// VerticalScrollOffset from it, so a plain VerticalScrollOffset write does not hold; this sets the scrollbar instead.
        /// </summary>
        internal static void ScrollTo(Container panel, int offset)
        {
            var bar = panel.Parent?.Children.OfType<Scrollbar>().FirstOrDefault(b => b.AssociatedContainer == panel);
            if (bar == null) { panel.VerticalScrollOffset = offset; return; }
            bar.RecalculateLayout(); // takes in the new content height first (this is what resets the position)
            int lowest = Math.Max(panel.Children.Where(c => c.Visible).Select(c => c.Bottom).DefaultIfEmpty(0).Max(), panel.ContentRegion.Height);
            int range = lowest - panel.ContentRegion.Height;
            bar.ScrollDistance = range <= 0 ? 0f : MathHelper.Clamp(offset / (float)range, 0f, 1f);
        }

        /// <summary>Horizontal gap between cells (<c>ColGap</c>) and width kept free for the scroll bar (<c>ScrollW</c>), in pixels.</summary>
        public const int ColGap = 14, ScrollW = 24;

        /// <summary>
        /// A tiny bar sparkline (3 px per value, 16 px high, scaled between the series' low and high). Nothing until
        /// <see cref="PriceHistory.MinDays"/> + 1 values: two or three bars read as stray "/" and "|" marks.
        /// Returns the chart's panel, or null when nothing was drawn.
        /// </summary>
        public static Panel Spark(Container parent, System.Collections.Generic.IList<long> values, Color color, string tip)
        {
            if (values.Count <= PriceHistory.MinDays) return null;
            const int h = 16, bw = 3;
            long lo = values.Min(), hi = values.Max();
            var box = new Panel { Parent = parent, Width = values.Count * bw + 6, Height = h, BasicTooltipText = tip };
            for (var i = 0; i < values.Count; i++)
            {
                var bar = hi == lo ? h / 2 : 2 + (int)((h - 2) * (values[i] - lo) / (double)(hi - lo));
                new Panel { Parent = box, Left = 6 + i * bw, Top = h - bar, Width = bw - 1 + (i == values.Count - 1 ? 1 : 0), Height = bar,
                            BackgroundColor = i == values.Count - 1 ? color : Theme.Muted * 0.6f, BasicTooltipText = tip };
            }
            return box;
        }

        /// <summary>
        /// A bar chart <paramref name="width"/> by <paramref name="height"/>, oldest value left, scaled between the series' low and high
        /// like <see cref="Spark"/>; the low and high are written at the left. Bar <paramref name="mark"/> is drawn in
        /// <paramref name="color"/>, the others muted. Each bar has its own tooltip and calls <paramref name="onClick"/> with its index.
        /// Draws only the newest values that fit at 3 px a bar; nothing below two values.
        /// </summary>
        public static Panel Chart(Container parent, int width, int height, System.Collections.Generic.IList<double> values, System.Collections.Generic.IList<string> tips,
                                  int mark, Color color, Func<double, string> label, Action<int> onClick)
        {
            var box = new Panel { Parent = parent, Width = width, Height = height };
            if (values.Count < 2) return box;
            const int axisW = 46, top = 8;
            int plotW = width - axisW - 4, plotH = height - top - 8;
            var n = Math.Min(values.Count, plotW / 3);
            var skip = values.Count - n;
            var bw = Math.Max(3, Math.Min(14, plotW / n));
            double lo = values.Skip(skip).Min(), hi = values.Skip(skip).Max();
            new Label { Parent = box, Location = new Point(0, top - 7), Width = axisW - 4, Height = 14, Text = label(hi), Font = Theme.SmallFont, TextColor = Theme.Muted, HorizontalAlignment = HorizontalAlignment.Right };
            new Label { Parent = box, Location = new Point(0, top + plotH - 7), Width = axisW - 4, Height = 14, Text = label(lo), Font = Theme.SmallFont, TextColor = Theme.Muted, HorizontalAlignment = HorizontalAlignment.Right };
            new Panel { Parent = box, Location = new Point(axisW, top + plotH), Width = n * bw, Height = 1, BackgroundColor = Theme.Muted * 0.5f };
            for (var j = 0; j < n; j++)
            {
                var i = skip + j;
                var bar = hi - lo < 1e-9 ? plotH / 2 : 2 + (int)((plotH - 2) * (values[i] - lo) / (hi - lo));
                var b = new Panel
                {
                    Parent = box, Left = axisW + j * bw, Top = top + plotH - bar, Width = bw - 1, Height = bar,
                    BackgroundColor = i == mark ? color : Theme.Muted * 0.6f, BasicTooltipText = tips[i],
                };
                if (onClick != null) b.Click += (s, e) => onClick(i);
            }
            return box;
        }

        /// <summary>
        /// Tooltip text with a line break at the last space before <paramref name="max"/> characters on each line
        /// (Blish tooltips do not wrap); existing line breaks stay.
        /// </summary>
        public static string Tip(string text, int max = 90)
        {
            if (string.IsNullOrEmpty(text)) return text;
            var sb = new System.Text.StringBuilder();
            foreach (var raw in text.Split('\n'))
            {
                if (sb.Length > 0) sb.Append('\n');
                var line = raw;
                while (line.Length > max)
                {
                    var cut = line.LastIndexOf(' ', max);
                    if (cut <= 0) cut = line.IndexOf(' ', max);
                    if (cut <= 0) break;
                    sb.Append(line, 0, cut).Append('\n');
                    line = line.Substring(cut + 1);
                }
                sb.Append(line);
            }
            return sb.ToString();
        }

        /// <summary>A wrapping text cell of fixed width.</summary>
        public static Label Cell(Container parent, int width, string text, Color? color = null, string tip = null, bool big = false)
        {
            var l = new Label
            {
                Parent = parent, Width = width, AutoSizeHeight = true, WrapText = true, Text = text ?? "",
                TextColor = color ?? Theme.Text, BasicTooltipText = string.IsNullOrEmpty(tip) ? null : Tip(tip),
            };
            if (big) l.Font = GameService.Content.DefaultFont16;
            return l;
        }

        /// <summary>A left-to-right row that grows with its tallest cell.</summary>
        public static FlowPanel Row(Container parent, int width) => new FlowPanel
        {
            Parent = parent, Width = width, HeightSizingMode = SizingMode.AutoSize,
            FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(ColGap, 0),
        };

        /// <summary>A wrapping small-font label in the column title colour.</summary>
        public static Label SmallHead(Container parent, int width, string text) =>
            new Label { Parent = parent, Width = width, AutoSizeHeight = true, WrapText = true, Text = text ?? "", Font = Theme.SmallFont, TextColor = Theme.Head };

        /// <summary>A 1 px divider line of the given width.</summary>
        public static void Separator(Container parent, int width) =>
            new Panel { Parent = parent, Width = width, Height = 1, BackgroundColor = Theme.Line };

        /// <summary>A blank spacer <paramref name="width"/> wide and 1 px high, to line cells up.</summary>
        public static Panel Spacer(Container parent, int width) => new Panel { Parent = parent, Width = width, Height = 1 };

        /// <summary>The wrapping summary row of a tab (badges, text and coins side by side).</summary>
        public static FlowPanel Summary(Container parent, int width) => new FlowPanel
        {
            Parent = parent, Width = width, HeightSizingMode = SizingMode.AutoSize,
            FlowDirection = ControlFlowDirection.LeftToRight, ControlPadding = new Vector2(8, 4),
        };

        /// <summary>A one-line piece of summary text in the heading colour.</summary>
        public static Label SummaryLabel(Container parent, string text) =>
            new Label { Parent = parent, Text = text, AutoSizeWidth = true, Height = 22, Font = Theme.BodyFont, TextColor = Theme.Head, VerticalAlignment = VerticalAlignment.Middle };

        /// <summary>A one-line body text of the given colour that is only as wide as its text.</summary>
        public static Label Word(Container parent, string text, Color color) =>
            new Label { Parent = parent, Text = text, AutoSizeWidth = true, Height = 20, Font = Theme.BodyFont, TextColor = color, VerticalAlignment = VerticalAlignment.Middle };

        /// <summary>A section heading in the accent colour, bottom aligned in a row <paramref name="height"/> high.</summary>
        public static Label SectionLabel(Container parent, int width, string text, int height = 28) =>
            new Label { Parent = parent, Width = width, Height = height, Text = text, Font = Theme.SectionFont, TextColor = Theme.Accent, VerticalAlignment = VerticalAlignment.Bottom };

        /// <summary>
        /// A text with money after it. It wraps: when both do not fit on one line, the coins go under the text
        /// instead of behind the scroll bar.
        /// </summary>
        public static FlowPanel CoinLine(Container parent, int width, string text, double copper, Color color, bool big = false)
        {
            var row = new FlowPanel { Parent = parent, Width = width, HeightSizingMode = SizingMode.AutoSize, FlowDirection = ControlFlowDirection.LeftToRight, ControlPadding = new Vector2(8, 2) };
            Word(row, text, color);
            Coins(row, (long)Math.Round(copper), big);
            return row;
        }

        /// <summary>A green check when <paramref name="done"/>, else a red cross (dimmed with <paramref name="dimNo"/>).</summary>
        public static Image CheckIcon(Container parent, bool done, int size, string tip = null, bool dimNo = false)
        {
            var img = new Image { Parent = parent, Size = new Point(size, size), Texture = done ? Theme.CheckIcon : Theme.CrossIcon, BasicTooltipText = tip };
            if (dimNo) img.Tint = done ? Color.White : Color.White * 0.45f;
            return img;
        }

        /// <summary>A section heading with a fading line, <paramref name="width"/> wide.</summary>
        public static Heading Title(Container parent, string text, int width = 600) => new Heading(text, width) { Parent = parent };

        /// <summary>A progress bar filled to <paramref name="pct"/> (0..1), with optional text on it.</summary>
        public static Bar Bar(Container parent, int width, double pct, Color color, string label = null) =>
            new Bar(pct, color, label) { Parent = parent, Width = width };

        /// <summary>A table row card: dark background, hover highlight, optional coloured stripe.</summary>
        public static Card RowCard(Container parent, int width, Color? stripe = null) => new Card
        {
            Parent = parent, Width = width, HeightSizingMode = SizingMode.AutoSize, Stripe = stripe,
            FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(ColGap, 0), OuterControlPadding = new Vector2(8, 5),
        };

        /// <summary>Money with coin icons.</summary>
        public static CoinLabel Coins(Container parent, long? copper, bool big = false) =>
            new CoinLabel(copper, big ? Theme.BodyFont : null) { Parent = parent };

        /// <summary>A cell that holds the coins of an amount.</summary>
        public static FlowPanel CoinCell(Container parent, int width, long? copper, bool big = false)
        {
            var box = new FlowPanel { Parent = parent, Width = width, HeightSizingMode = SizingMode.AutoSize, FlowDirection = ControlFlowDirection.LeftToRight, ControlPadding = new Vector2(6, 2) };
            Coins(box, copper, big);
            return box;
        }

        /// <summary>
        /// Width of a button or other fixed box for <paramref name="text"/>: <paramref name="min"/>, or more when a translation needs it.
        /// English keeps <paramref name="min"/>: its widths are set by hand.
        /// </summary>
        public static int FitW(string text, int min, int pad = 16) =>
            Loc.Lang == "en" ? min : Math.Max(min, (int)Math.Ceiling(GameService.Content.DefaultFont14.MeasureString(text ?? "").Width) + pad);

        /// <summary>The same for a checkbox: its box needs more room beside the text.</summary>
        public static int FitCheckW(string text, int min) => FitW(text, min, 32);

        /// <summary>Splits <paramref name="total"/> into columns by percent; the last column takes the rest.</summary>
        public static int[] Columns(int total, params int[] percents)
        {
            var free = total - (percents.Length) * ColGap;
            var cols = percents.Select(p => free * p / 100).ToArray();
            return cols.Concat(new[] { free - cols.Sum() }).ToArray();
        }

        /// <summary>Copper as "1g 23s", "23s 45c" or "45c"; "-" when there is no price.</summary>
        public static string Coin(long? copper)
        {
            if (!copper.HasValue || copper.Value <= 0) return "-";
            long c = copper.Value, g = c / 10000, s = c / 100 % 100;
            return g > 0 ? Text.Coins(Text.N(g), s, null) : Text.Coins(null, s > 0 ? s : (long?)null, c % 100);
        }

        /// <summary>Gold as "1,234 g"; "-" when zero or less.</summary>
        public static string Gold(double gold) => gold <= 0 ? "-" : Loc.F("unit.gold", Text.D(gold, "N0"));

        /// <summary>"have / need" with thousands separators.</summary>
        public static string Count(long have, long need) => Text.N(have) + " / " + Text.N(need);
    }
}
