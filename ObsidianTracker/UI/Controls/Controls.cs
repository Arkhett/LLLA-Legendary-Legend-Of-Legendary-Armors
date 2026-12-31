// Small shared drawing controls: coin amounts, progress bar, badge, card row and section heading.
// Used by Ui, the tab views and the pop-up windows.
using System;
using Blish_HUD;
using Blish_HUD.Content;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MonoGame.Extended.BitmapFonts;
using LLLA.Core;

namespace LLLA.UI
{
    /// <summary>
    /// Money the way the game shows it: "12 [gold] 34 [silver] 56 [copper]", numbers tinted per coin,
    /// leading zero coins left out, a dash when there is no price. Sizes itself to its content.
    /// </summary>
    internal sealed class CoinLabel : Control
    {
        private const int Icon = 16, IconGap = 2, CoinGap = 6;
        private long? _copper;
        private BitmapFont _font = Theme.SmallFont;
        private (string Text, AsyncTexture2D Tex, Color Color, int W)[] _parts = Array.Empty<(string, AsyncTexture2D, Color, int)>();

        /// <summary>Creates a label for <paramref name="copper"/>; <paramref name="font"/> defaults to the small font.</summary>
        public CoinLabel(long? copper, BitmapFont font = null)
        {
            if (font != null) _font = font;
            Height = Math.Max(Icon, (int)_font.LineHeight) + 2;
            Copper = copper;
        }

        /// <summary>Copper; null or 0 shows a dash.</summary>
        public long? Copper
        {
            get => _copper;
            set { _copper = value; Layout(); }
        }

        private void Layout()
        {
            if (!_copper.HasValue || _copper.Value <= 0)
            {
                _parts = new[] { ("-", (AsyncTexture2D)null, Theme.Muted, (int)_font.MeasureString("-").Width) };
            }
            else
            {
                var (g, s, c) = Look.Coins(_copper.Value);
                var list = new System.Collections.Generic.List<(string, AsyncTexture2D, Color, int)>();
                void Add(long n, AsyncTexture2D t, Color col)
                {
                    var txt = Core.Text.N(n);
                    list.Add((txt, t, col, (int)Math.Ceiling(_font.MeasureString(txt).Width)));
                }
                if (g > 0) Add(g, Theme.GoldIcon, Theme.GoldC);
                if (g > 0 || s > 0) Add(s, Theme.SilverIcon, Theme.SilverC);
                if (g == 0) Add(c, Theme.CopperIcon, Theme.CopperC);   // copper only matters below 1 gold
                _parts = list.ToArray();
            }
            var w = 0;
            foreach (var p in _parts) w += p.W + (p.Tex != null ? IconGap + Icon + CoinGap : 0);
            Width = Math.Max(1, w);
        }

        protected override void Paint(SpriteBatch sb, Rectangle bounds)
        {
            var x = 0;
            foreach (var p in _parts)
            {
                sb.DrawStringOnCtrl(this, p.Text, _font, new Rectangle(x, 0, p.W + 2, Height), p.Color);
                x += p.W;
                if (p.Tex == null) continue;
                sb.DrawOnCtrl(this, p.Tex, new Rectangle(x + IconGap, (Height - Icon) / 2, Icon, Icon));
                x += IconGap + Icon + CoinGap;
            }
        }
    }

    /// <summary>A progress bar: dark track, coloured fill with a light top edge, optional centred text.</summary>
    internal sealed class Bar : Control
    {
        /// <summary>Fill ratio, 0 to 1.</summary>
        public double Value;
        /// <summary>Colour of the filled part.</summary>
        public Color Fill = Theme.Warn;
        /// <summary>Text centred on the bar; null or empty draws none.</summary>
        public string Label;

        // The set colours when the bar is made (a tab may draw the second armor in its own colours, see Theme.Scope).
        private readonly Color _track = Theme.Track, _line = Theme.Line;

        /// <summary>Creates a bar; <paramref name="value"/> is clamped to 0..1 and the height defaults to 8 (18 with a label).</summary>
        public Bar(double value, Color fill, string label = null, int height = 0)
        {
            Value = Math.Max(0, Math.Min(1, value));
            Fill = fill;
            Label = label;
            Height = height > 0 ? height : (label == null ? 8 : 18);
        }

        protected override void Paint(SpriteBatch sb, Rectangle bounds)
        {
            var px = ContentService.Textures.Pixel;
            sb.DrawOnCtrl(this, px, new Rectangle(0, 0, Width, Height), _track);
            var w = (int)Math.Round(Width * Value);
            if (w > 0)
            {
                // polished-glass fill: darker lower half, lighter upper half, bright top line
                sb.DrawOnCtrl(this, px, new Rectangle(0, 0, w, Height), Fill * 0.70f);
                sb.DrawOnCtrl(this, px, new Rectangle(0, 0, w, Height / 2), Color.White * 0.10f);
                sb.DrawOnCtrl(this, px, new Rectangle(0, 0, w, 1), Color.White * 0.40f);
            }
            sb.DrawOnCtrl(this, px, new Rectangle(0, 0, Width, 1), _line);
            sb.DrawOnCtrl(this, px, new Rectangle(0, Height - 1, Width, 1), _line);
            if (!string.IsNullOrEmpty(Label))
                sb.DrawStringOnCtrl(this, Label, Theme.TinyFont, new Rectangle(0, 0, Width, Height), Color.White, false, true, 1, HorizontalAlignment.Center, VerticalAlignment.Middle);
        }
    }

    /// <summary>A small pill: tinted box, coloured frame and text ("NOW", "DONE", "3 left"). Sizes itself to the text.</summary>
    internal sealed class Badge : Control
    {
        private string _text;
        /// <summary>Colour of the frame and text; the box is the same colour, faint.</summary>
        public Color Color;

        /// <summary>Creates a badge with <paramref name="text"/> in <paramref name="color"/>.</summary>
        public Badge(string text, Color color)
        {
            Color = color;
            Height = 20;
            Text = text;
        }

        /// <summary>Badge text; setting it resizes the width to fit.</summary>
        public string Text
        {
            get => _text;
            set { _text = value ?? ""; Width = (int)Math.Ceiling(Theme.TinyFont.MeasureString(_text).Width) + 14; }
        }

        protected override void Paint(SpriteBatch sb, Rectangle bounds)
        {
            var px = ContentService.Textures.Pixel;
            sb.DrawOnCtrl(this, px, new Rectangle(0, 0, Width, Height), Color * 0.22f);
            sb.DrawOnCtrl(this, px, new Rectangle(0, 0, Width, 1), Color * 0.8f);
            sb.DrawOnCtrl(this, px, new Rectangle(0, Height - 1, Width, 1), Color * 0.8f);
            sb.DrawOnCtrl(this, px, new Rectangle(0, 0, 1, Height), Color * 0.8f);
            sb.DrawOnCtrl(this, px, new Rectangle(Width - 1, 0, 1, Height), Color * 0.8f);
            sb.DrawStringOnCtrl(this, _text, Theme.TinyFont, new Rectangle(0, 0, Width, Height), Color, false, HorizontalAlignment.Center, VerticalAlignment.Middle);
        }
    }

    /// <summary>
    /// A row or card: a FlowPanel with a dark translucent background, an optional coloured stripe on the left,
    /// and a light highlight while the mouse is over it.
    /// </summary>
    internal class Card : FlowPanel
    {
        /// <summary>Fill colour of the row.</summary>
        public Color Background = Theme.RowAlt;
        /// <summary>Colour of the 3 px stripe on the left; null draws none.</summary>
        public Color? Stripe;
        /// <summary>A faint colour over the background, for a row of one tracked legendary (<see cref="SetTags.Tint"/>); null draws none.</summary>
        public Color? Tint;
        /// <summary>True to lighten the row while the mouse is over it.</summary>
        public bool Hover = true;
        // The set colours when the card is made (a tab may draw the second armor in its own colours, see Theme.Scope).
        private readonly Color _edge = Theme.Edge, _hover = Theme.Hover;

        public override void PaintBeforeChildren(SpriteBatch sb, Rectangle bounds)
        {
            var px = ContentService.Textures.Pixel;
            sb.DrawOnCtrl(this, px, new Rectangle(0, 0, Width, Height), Background);
            if (Tint.HasValue) sb.DrawOnCtrl(this, px, new Rectangle(0, 0, Width, Height), Tint.Value);
            // glass look: a faint edge in the set's line colour on top, a darker one at the bottom
            sb.DrawOnCtrl(this, px, new Rectangle(0, 0, Width, 1), _edge);
            sb.DrawOnCtrl(this, px, new Rectangle(0, Height - 1, Width, 1), Color.Black * 0.5f);
            if (Hover && AbsoluteBounds.Contains(GameService.Input.Mouse.Position))
                sb.DrawOnCtrl(this, px, new Rectangle(0, 0, Width, Height), _hover);
            if (Stripe.HasValue)
                sb.DrawOnCtrl(this, px, new Rectangle(0, 0, 3, Height), Stripe.Value);
            base.PaintBeforeChildren(sb, bounds);
        }
    }

    /// <summary>A section heading: gold text with a fading line under it.</summary>
    internal sealed class Heading : Control
    {
        /// <summary>Distance from the bottom of the heading up to its line.</summary>
        public const int LineUp = 3;
        private readonly string _text;
        private readonly BitmapFont _font;
        /// <summary>Colour of the text and of the line under it.</summary>
        public Color Color = Theme.Accent;

        /// <summary>Creates a heading of the given width; <paramref name="font"/> defaults to the section font.</summary>
        public Heading(string text, int width, BitmapFont font = null)
        {
            _text = text ?? "";
            _font = font ?? Theme.SectionFont;
            Width = width;
            Height = (int)_font.LineHeight + 8;
        }

        protected override void Paint(SpriteBatch sb, Rectangle bounds)
        {
            var px = ContentService.Textures.Pixel;
            sb.DrawStringOnCtrl(this, _text, _font, new Rectangle(2, 0, Width, Height - 6), Color, false, true, 1, HorizontalAlignment.Left, VerticalAlignment.Middle);
            // line fading out to the right in 4 steps
            var q = Width / 4;
            for (var i = 0; i < 4; i++)
                sb.DrawOnCtrl(this, px, new Rectangle(i * q, Height - LineUp, q, 1), Color * (0.6f - i * 0.15f));
        }
    }
}
