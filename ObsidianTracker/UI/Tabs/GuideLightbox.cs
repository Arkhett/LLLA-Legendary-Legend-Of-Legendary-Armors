// Guides tab: a guide image at full size over the tab.
using System;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MonoGame.Extended.BitmapFonts;
using LLLA.Core;

namespace LLLA.UI
{
    /// <summary>Shows one guide image over the whole Guides tab.</summary>
    internal sealed class GuideLightbox
    {
        private readonly Panel _root;
        private Panel _panel;

        /// <summary>A lightbox over <paramref name="root"/>, the Guides tab; nothing shows until <see cref="Open"/>.</summary>
        public GuideLightbox(Panel root) { _root = root; }

        /// <summary>The image over the whole Guides tab, scaled to fit (up to 2x); a click anywhere closes it.</summary>
        public void Open(Texture2D tex, BitmapFont font)
        {
            Close();
            _panel = new Panel
            {
                Parent = _root, Location = Point.Zero, Size = _root.Size, ZIndex = 100,
                BackgroundColor = new Color(0, 0, 0, 230), BasicTooltipText = Loc.T("guides.close"),
            };
            var scale = Math.Min(2.0, Math.Min((double)_root.Width / tex.Width, (double)_root.Height / tex.Height));
            var size = new Point((int)(tex.Width * scale), (int)(tex.Height * scale));
            var at = new Point((_root.Width - size.X) / 2, (_root.Height - size.Y) / 2);
            // a thin frame in the accent colour around the picture
            new Panel { Parent = _panel, Location = at - new Point(2, 2), Size = size + new Point(4, 4), BackgroundColor = Theme.Accent * 0.7f };
            var img = new Image { Parent = _panel, Texture = tex, Size = size, BasicTooltipText = Loc.T("guides.close"), Location = at };
            new Label { Parent = _panel, Text = Loc.T("guides.closeAny"), Font = font, TextColor = Theme.Muted, AutoSizeWidth = true, AutoSizeHeight = true, Location = new Point(8, 4) };
            _panel.Click += (o, e) => Close();
            img.Click += (o, e) => Close();
        }

        /// <summary>Removes the shown image, if any.</summary>
        public void Close()
        {
            _panel?.Dispose();
            _panel = null;
        }
    }
}
