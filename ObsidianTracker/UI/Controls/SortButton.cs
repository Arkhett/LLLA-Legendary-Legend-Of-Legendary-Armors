// The "Sort" button shared by the Pieces, Materials and History tabs and the Farm window, with a drawn up / down arrow.
// It steps a SortMode and calls back so the tab redraws.
using System;
using System.Linq;
using Blish_HUD;
using Blish_HUD.Controls;
using Blish_HUD.Input;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using LLLA.Core;

namespace LLLA.UI
{
    /// <summary>
    /// The "Sort" button of the Pieces, Materials and History tabs and the Farm window: each click moves <see cref="SortMode"/> on one step.
    /// Gathered and Cost show an up or down arrow after the text (drawn, as the game fonts have no arrow glyphs).
    /// </summary>
    internal static class SortButton
    {
        /// <summary>Width of the button: 170, wider when a translated label and the arrow beside it need it (the same for every mode).</summary>
        public static int W => Enumerable.Range(0, SortMode.Count).Max(m => Ui.FitW(new SortMode { Mode = m }.Label, 170, 2 * (ArrowW + 6) + 2));
        private const int ArrowW = 11, ArrowH = 7;
        private static Texture2D _up, _down;

        /// <summary>Adds the button to <paramref name="parent"/>; a click moves <paramref name="sort"/> on and calls <paramref name="changed"/>. Returns the panel that holds the button and arrow.</summary>
        public static Panel Add(Container parent, SortMode sort, Action changed)
        {
            var W = SortButton.W;
            var box = new Panel { Parent = parent, Width = W, Height = 26 };
            var tip = Ui.Tip(sort.WithPrice ? Loc.T("sort.tip.price") : Loc.T("sort.tip"));
            var b = new StandardButton { Parent = box, Width = W, Text = sort.Label, BasicTooltipText = tip };
            void Click(object s, MouseEventArgs e) { sort.Next(); changed(); }
            b.Click += Click;
            if (sort.Up is bool up)
            {
                // Right after the centred text: half the text width past the middle, plus a small gap.
                var textW = (int)GameService.Content.DefaultFont14.MeasureString(sort.Label).Width;
                var arrow = new Image
                {
                    Parent = box, Size = new Point(ArrowW, ArrowH), Texture = Arrow(up), BasicTooltipText = tip,
                    Location = new Point(Math.Min(W - ArrowW - 6, W / 2 + textW / 2 + 6), (26 - ArrowH) / 2),
                };
                arrow.Click += Click;
            }
            return box;
        }

        /// <summary>A filled triangle in the button text's dark colour, pointing up or down.</summary>
        private static Texture2D Arrow(bool up)
        {
            var hit = up ? _up : _down;
            if (hit != null) return hit;
            var data = new Color[ArrowW * ArrowH];
            var ink = new Color(30, 30, 30);
            for (var y = 0; y < ArrowH; y++)
            {
                var row = up ? y : ArrowH - 1 - y;          // widest row at the base
                var half = (ArrowW / 2) * row / (ArrowH - 1);
                for (var x = ArrowW / 2 - half; x <= ArrowW / 2 + half; x++) data[y * ArrowW + x] = ink;
            }
            Texture2D tex;
            using (var ctx = GameService.Graphics.LendGraphicsDeviceContext())
                tex = new Texture2D(ctx.GraphicsDevice, ArrowW, ArrowH);
            tex.SetData(data);
            if (up) _up = tex; else _down = tex;
            return tex;
        }

        /// <summary>Frees the two arrow textures (module unload).</summary>
        public static void Release()
        {
            _up?.Dispose();
            _down?.Dispose();
            _up = _down = null;
        }
    }
}
