// A line chart of several series, for the History tab when it shows every tracked legendary.
using System;
using System.Collections.Generic;
using System.Linq;
using Blish_HUD;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace LLLA.UI
{
    /// <summary>The lines of a chart, one per series over the same days; <see cref="Create"/> adds the axis, tooltips and clicks.</summary>
    internal sealed class LineChart : Control
    {
        private const int AxisW = 46, TopPad = 8, Dot = 4;
        private List<(Color Color, List<Point> At)> _lines;
        private int _markX;

        /// <summary>
        /// A chart <paramref name="width"/> by <paramref name="height"/>, oldest day left, all series on one scale between their low and high,
        /// as <see cref="Ui.Chart"/>. A series without a value on a day (null) runs straight on to its next one. Day <paramref name="mark"/> has a line
        /// behind it; each day has its tooltip and calls <paramref name="onClick"/> with its index. Only the newest days that fit are drawn;
        /// nothing below two days.
        /// </summary>
        public static Panel Create(Container parent, int width, int height, IList<(Color Color, IList<double?> Values)> series, IList<string> tips, int mark,
                                   Func<double, string> label, Action<int> onClick)
        {
            var box = new Panel { Parent = parent, Width = width, Height = height };
            int plotW = width - AxisW - 4, plotH = height - TopPad - 8;
            var n = Math.Min(tips.Count, plotW / 3);
            if (n < 2) return box;
            var skip = tips.Count - n;
            var seen = series.SelectMany(s => s.Values.Skip(skip)).Where(v => v.HasValue).Select(v => v.Value).ToList();
            if (seen.Count == 0) return box;
            double lo = seen.Min(), hi = seen.Max();
            var dayW = Math.Min(24.0, (double)plotW / n);
            int X(int j) => (int)((j + 0.5) * dayW);
            int Y(double v) => TopPad + (hi - lo < 1e-9 ? plotH / 2 : plotH - (int)Math.Round(plotH * (v - lo) / (hi - lo)));

            new Label { Parent = box, Location = new Point(0, TopPad - 7), Width = AxisW - 4, Height = 14, Text = label(hi), Font = Theme.SmallFont, TextColor = Theme.Muted, HorizontalAlignment = HorizontalAlignment.Right };
            new Label { Parent = box, Location = new Point(0, TopPad + plotH - 7), Width = AxisW - 4, Height = 14, Text = label(lo), Font = Theme.SmallFont, TextColor = Theme.Muted, HorizontalAlignment = HorizontalAlignment.Right };
            new LineChart
            {
                Parent = box, Location = new Point(AxisW, 0), Size = new Point(plotW, height), _markX = mark >= skip ? X(mark - skip) : -1,
                _lines = series.Select(s => (s.Color, Enumerable.Range(0, n).Where(j => s.Values[skip + j].HasValue).Select(j => new Point(X(j), Y(s.Values[skip + j].Value))).ToList())).ToList(),
            };
            // the days take the mouse, above the lines
            for (var j = 0; j < n; j++)
            {
                var i = skip + j;
                var left = (int)(j * dayW);
                var day = new Panel { Parent = box, Location = new Point(AxisW + left, 0), Size = new Point((int)((j + 1) * dayW) - left, height), ZIndex = 10, BasicTooltipText = tips[i] };
                day.Click += (s, e) => onClick(i);
            }
            return box;
        }

        protected override void Paint(SpriteBatch sb, Rectangle bounds)
        {
            var px = ContentService.Textures.Pixel;
            sb.DrawOnCtrl(this, px, new Rectangle(0, Height - 8, Width, 1), Theme.Muted * 0.5f);
            if (_markX >= 0) sb.DrawOnCtrl(this, px, new Rectangle(_markX, TopPad, 1, Height - TopPad - 8), Theme.Text * 0.5f);
            foreach (var (color, at) in _lines)
            {
                for (var i = 1; i < at.Count; i++)
                {
                    int dx = at[i].X - at[i - 1].X, dy = at[i].Y - at[i - 1].Y;
                    var length = (int)Math.Ceiling(Math.Sqrt(dx * dx + dy * dy));
                    sb.DrawOnCtrl(this, px, new Rectangle(at[i - 1].X, at[i - 1].Y, length, 2), null, color, (float)Math.Atan2(dy, dx), new Vector2(0, 0.5f));
                }
                foreach (var p in at) if (at.Count == 1 || p.X == _markX) sb.DrawOnCtrl(this, px, new Rectangle(p.X - Dot / 2, p.Y - Dot / 2, Dot, Dot), color);
            }
        }
    }
}
