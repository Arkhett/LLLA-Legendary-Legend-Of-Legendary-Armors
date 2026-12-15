// Colour picker popup opened from the colour swatches of the Settings tab.
// One popup at a time; the gradient texture is shared and freed with the tab.
using System;
using Blish_HUD;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

using LLLA.Core;

namespace LLLA.UI
{
    /// <summary>
    /// "Customize colors": a small window by a swatch with a colour gradient (hues across, white at the top, black at the bottom,
    /// greys on the right). Hovering or dragging shows the colour and its RRGGBB; releasing the button hands it back as RRGGBB.
    /// Stays open (also over the window rebuilt by the change) until Done. One open at a time.
    /// </summary>
    internal sealed class ColorPopup : Panel
    {
        private const int HueW = 256, GreyW = 20, GradW = HueW + GreyW, GradH = 128, Pad = 8, BarH = 26;
        private static Texture2D _gradient;
        private static ColorPopup _open;
        private readonly EventHandler<Blish_HUD.Input.MouseEventArgs> _move, _release;
        private bool _dragging;

        /// <summary>Opens the picker by <paramref name="anchor"/> (closing any other); <paramref name="pick"/> gets the clicked RRGGBB.</summary>
        public static void Show(Control anchor, string current, Action<string> pick)
        {
            Close();
            _open = new ColorPopup(anchor, current, pick);
        }

        /// <summary>Closes the open picker, if any.</summary>
        public static void Close() => _open?.Dispose();

        /// <summary>Closes the picker and frees the gradient (the Settings tab goes away).</summary>
        public static void Release()
        {
            Close();
            _gradient?.Dispose();
            _gradient = null;
        }

        private ColorPopup(Control anchor, string current, Action<string> pick)
        {
            Parent = GameService.Graphics.SpriteScreen;
            ZIndex = Screen.CONTEXTMENU_BASEINDEX;
            BackgroundColor = new Color(16, 16, 16, 245);
            Size = new Point(GradW + Pad * 2, GradH + BarH + Pad * 3);

            var img = new Image(Gradient()) { Parent = this, Location = new Point(Pad, Pad), Size = new Point(GradW, GradH) };
            var barY = GradH + Pad * 2;
            var preview = new Panel { Parent = this, Location = new Point(Pad, barY), Size = new Point(BarH, BarH) };
            var hex = new Label { Parent = this, Location = new Point(Pad + BarH + 8, barY), Size = new Point(100, BarH), Text = current, TextColor = Theme.Text, Font = Theme.BodyFont, VerticalAlignment = VerticalAlignment.Middle };
            if (Palette.TryHex(current, out var rgb)) preview.BackgroundColor = new Color(rgb[0], rgb[1], rgb[2]);
            var done = new StandardButton { Parent = this, Text = Loc.T("colors.done"), Width = 80, Location = new Point(Width - Pad - 80, barY) };
            done.Click += (s, e) => Close();

            // hover or drag shows the colour; releasing the button keeps it (each change rebuilds the module window, too heavy
            // to do on every mouse move). The picker stays open for another try until Done.
            void Preview() { var c = At(img.RelativeMousePosition); preview.BackgroundColor = c; hex.Text = Hex(c); }
            img.MouseMoved += (s, e) => { if (!_dragging) Preview(); };
            img.LeftMouseButtonPressed += (s, e) => { _dragging = true; Preview(); };
            _move = (s, e) => { if (_dragging) Preview(); };
            _release = (s, e) =>
            {
                if (!_dragging) return;
                _dragging = false;
                pick(Hex(At(img.RelativeMousePosition)));
            };
            GameService.Input.Mouse.MouseMoved += _move;
            GameService.Input.Mouse.LeftMouseButtonReleased += _release;

            // under the swatch, or above it near the bottom of the screen; kept inside the screen
            var a = anchor.AbsoluteBounds;
            var screen = Parent.Size;
            var y = a.Bottom + 4 + Height <= screen.Y ? a.Bottom + 4 : a.Top - 4 - Height;
            Location = new Point(MathHelper.Clamp(a.Left, 0, Math.Max(0, screen.X - Width)), Math.Max(0, y));
        }

        protected override void DisposeControl()
        {
            if (_open == this) _open = null;
            GameService.Input.Mouse.MouseMoved -= _move;
            GameService.Input.Mouse.LeftMouseButtonReleased -= _release;
            base.DisposeControl();
        }

        private static string Hex(Color c) => $"{c.R:X2}{c.G:X2}{c.B:X2}";

        /// <summary>The colour at a point of the gradient (also how the gradient is drawn).</summary>
        private static Color At(Point p)
        {
            var x = MathHelper.Clamp(p.X, 0, GradW - 1);
            var t = MathHelper.Clamp(p.Y, 0, GradH - 1) / (float)(GradH - 1); // 0 top .. 1 bottom
            if (x >= HueW) return new Color(new Vector3(1 - t));
            var h = x * 6f / HueW;
            var pure = new Vector3(Sat(Math.Abs(h - 3) - 1), Sat(2 - Math.Abs(h - 2)), Sat(2 - Math.Abs(h - 4)));
            return new Color(t < 0.5f ? Vector3.Lerp(Vector3.One, pure, t * 2) : Vector3.Lerp(pure, Vector3.Zero, (t - 0.5f) * 2));
        }

        private static float Sat(float v) => MathHelper.Clamp(v, 0, 1);

        private static Texture2D Gradient()
        {
            if (_gradient != null) return _gradient;
            var data = new Color[GradW * GradH];
            for (var y = 0; y < GradH; y++)
                for (var x = 0; x < GradW; x++)
                    data[y * GradW + x] = At(new Point(x, y));
            using (var ctx = GameService.Graphics.LendGraphicsDeviceContext())
                _gradient = new Texture2D(ctx.GraphicsDevice, GradW, GradH);
            _gradient.SetData(data);
            return _gradient;
        }
    }
}
