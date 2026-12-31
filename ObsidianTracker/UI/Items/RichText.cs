// RichText control: wrapping guide text with item icons and rarity-coloured, clickable item names.
// Used by ItemText and the Guides tab for text that mentions items.
using System;
using System.Collections.Generic;
using Blish_HUD;
using Blish_HUD.Content;
using Blish_HUD.Controls;
using Blish_HUD.Input;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MonoGame.Extended.BitmapFonts;
using LLLA.Core;

namespace LLLA.UI
{
    /// <summary>
    /// Wrapping guide text with a small item icon before each item name (the name in its rarity colour), like a Label that can hold pictures.
    /// The icon is one text line high and stays on the line of the name's first word. Hovering the icon or the
    /// name shows the item name; a click puts its chat link into chat. Height follows the text.
    /// </summary>
    internal sealed class RichText : Control
    {
        private const int IconGap = 3;
        private static readonly Dictionary<string, AsyncTexture2D> Icons = new Dictionary<string, AsyncTexture2D>();

        private readonly List<TextRun> _runs;
        private readonly BitmapFont _font;
        private readonly Color _color;
        private readonly string _tip;
        /// <summary>Laid-out words and icons, in control coordinates.</summary>
        private readonly List<(Rectangle Box, string Text, AsyncTexture2D Icon, GuideMention Item)> _parts = new List<(Rectangle, string, AsyncTexture2D, GuideMention)>();
        private int _laidOutW = -1;
        private GuideMention _hover;

        /// <summary>Lays out <paramref name="runs"/> in <paramref name="font"/> at <paramref name="width"/>; <paramref name="tip"/> is the tooltip away from item names (may be empty).</summary>
        public RichText(List<TextRun> runs, BitmapFont font, Color color, string tip, int width)
        {
            _runs = runs;
            _font = font;
            _color = color;
            _tip = string.IsNullOrEmpty(tip) ? null : Ui.Tip(tip);
            BasicTooltipText = _tip;
            Width = width;
            Layout();
        }

        /// <summary>The render-service texture for <paramref name="url"/>, cached; null for an empty url.</summary>
        private static AsyncTexture2D Icon(string url)
        {
            if (string.IsNullOrEmpty(url)) return null;
            if (!Icons.TryGetValue(url, out var t)) Icons[url] = t = GameService.Content.GetRenderServiceTexture(url);
            return t;
        }

        /// <summary>Places words left to right and starts a new line when the next word (with its icon) would not fit.</summary>
        private void Layout()
        {
            _laidOutW = Width;
            _parts.Clear();
            var line = _font.LineHeight;
            var glyphs = line - Theme.LineGap(_font); // the letters' own height; the rest is the gap below them
            var icon = Math.Max(8, glyphs - 2);
            var space = (int)Math.Round(_font.MeasureString("a a").Width - _font.MeasureString("aa").Width);
            int x = 0, y = 0;

            void Place(string word, GuideMention item, bool withIcon)
            {
                var w = (int)Math.Ceiling(_font.MeasureString(word).Width);
                var need = w + (withIcon ? icon + IconGap : 0);
                if (x > 0 && x + need > Width) { x = 0; y += line; }
                if (withIcon)
                {
                    _parts.Add((new Rectangle(x, y + (glyphs - icon) / 2, icon, icon), null, Icon(item.Icon), item));
                    x += icon + IconGap;
                }
                _parts.Add((new Rectangle(x, y, w, line), word, null, item));
                x += w + space;
            }

            foreach (var run in _runs)
            {
                var words = run.Text.Replace("\n", " \n ").Split(' ');
                var first = run.Item != null;
                for (var k = 0; k < words.Length; k++)
                {
                    var word = words[k];
                    if (word == "") continue;
                    if (word == "\n") { x = 0; y += line; continue; }
                    // Punctuation right after a name ("Coins,") starts the next plain run: keep it on the name's line.
                    if (k == 0 && run.Item == null && _parts.Count > 0 && _parts[_parts.Count - 1].Item != null)
                    {
                        var last = _parts[_parts.Count - 1].Box;
                        var w = (int)Math.Ceiling(_font.MeasureString(word).Width);
                        _parts.Add((new Rectangle(last.Right, last.Y, w, line), word, null, null));
                        x = last.Right + w + space;
                        continue;
                    }
                    Place(word, run.Item, first);
                    first = false;
                }
            }
            Height = Math.Max(line, y + line);
        }

        /// <summary>Lays the words out again when the width changed.</summary>
        protected override void OnResized(ResizedEventArgs e)
        {
            base.OnResized(e);
            if (_font != null && Width != _laidOutW) Layout();
        }

        /// <summary>Tracks the item under the mouse and shows its name as the tooltip.</summary>
        protected override void OnMouseMoved(MouseEventArgs e)
        {
            base.OnMouseMoved(e);
            var at = RelativeMousePosition;
            GuideMention hit = null;
            foreach (var p in _parts)
                if (p.Item != null && p.Box.Contains(at)) { hit = p.Item; break; }
            if (hit == _hover) return;
            _hover = hit;
            BasicTooltipText = hit == null ? _tip : hit.Name + (string.IsNullOrEmpty(hit.ChatLink) ? "" : "\n" + Loc.T("richtext.linkTip"));
        }

        /// <summary>Clears the hovered item and restores the plain tooltip.</summary>
        protected override void OnMouseLeft(MouseEventArgs e)
        {
            base.OnMouseLeft(e);
            _hover = null;
            BasicTooltipText = _tip;
        }

        /// <summary>Pastes the hovered item's chat link into chat.</summary>
        protected override void OnClick(MouseEventArgs e)
        {
            base.OnClick(e);
            if (!string.IsNullOrEmpty(_hover?.ChatLink)) ItemUi.PasteLink(_hover.ChatLink, _hover.Name);
        }

        /// <summary>Draws the icons and the words; item names use their rarity colour.</summary>
        protected override void Paint(SpriteBatch sb, Rectangle bounds)
        {
            foreach (var p in _parts)
            {
                if (p.Text == null)
                {
                    if (p.Icon != null) sb.DrawOnCtrl(this, p.Icon, p.Box);
                    continue;
                }
                // An item name is drawn in its rarity colour, like in game; the words around it keep the text colour.
                var color = string.IsNullOrEmpty(p.Item?.Rarity) ? _color : Theme.Rarity(p.Item.Rarity);
                sb.DrawStringOnCtrl(this, p.Text, _font, new Rectangle(p.Box.X, p.Box.Y, p.Box.Width + 2, p.Box.Height), color,
                    false, false, 1, HorizontalAlignment.Left, VerticalAlignment.Top);
            }
        }
    }
}
