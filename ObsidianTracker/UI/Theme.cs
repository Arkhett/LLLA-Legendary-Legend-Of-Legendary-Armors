// Colours, fonts, textures and text-wrapping helpers shared by every tab.
// Apply swaps the tinted colours per set; the other values are fixed.
using Blish_HUD;
using Blish_HUD.Content;
using Microsoft.Xna.Framework;
using MonoGame.Extended.BitmapFonts;
using LLLA.Core;

namespace LLLA.UI
{
    /// <summary>
    /// One palette, font set and texture set for every tab, in the game's own style: warm gold headings,
    /// cream titles, soft white text on dark translucent panels, rarity colours for items.
    /// </summary>
    internal static class Theme
    {
        // Obsidian look: volcanic black glass with a violet glow, pale lavender text. Other sets swap the tinted colours
        // (text and surfaces) through Apply; status, coin and rarity colours are the same for every set.

        // Text
        /// <summary>Heading colour.</summary>
        public static Color Accent = new Color(196, 160, 255);   // headings
        /// <summary>Colour of big titles.</summary>
        public static Color TitleC = new Color(236, 228, 255);   // big titles
        /// <summary>Body text colour.</summary>
        public static Color Text = new Color(226, 222, 236);
        /// <summary>Colour of secondary text.</summary>
        public static Color Muted = new Color(150, 142, 168);
        /// <summary>Colour of column titles.</summary>
        public static Color Head = new Color(165, 150, 200);     // column titles

        // Status
        /// <summary>Done / positive status colour.</summary>
        public static readonly Color Good = new Color(120, 220, 120);
        /// <summary>Warning status colour.</summary>
        public static readonly Color Warn = new Color(255, 200, 80);
        /// <summary>Problem / negative status colour.</summary>
        public static readonly Color Bad = new Color(255, 110, 90);
        /// <summary>Informational status colour.</summary>
        public static readonly Color Info = new Color(110, 180, 255);

        // Coins
        /// <summary>Gold coin colour.</summary>
        public static readonly Color GoldC = new Color(238, 197, 82);
        /// <summary>Silver coin colour.</summary>
        public static readonly Color SilverC = new Color(200, 200, 205);
        /// <summary>Copper coin colour.</summary>
        public static readonly Color CopperC = new Color(205, 127, 70);

        // Surfaces (drawn over the window texture)
        /// <summary>Tint over the whole window texture.</summary>
        public static Color Shade = new Color(10, 6, 18) * 0.62f;   // over the whole window texture
        /// <summary>Card background.</summary>
        public static Color Card = new Color(22, 12, 36) * 0.70f;
        /// <summary>Background of alternate rows.</summary>
        public static Color RowAlt = new Color(18, 10, 30) * 0.55f;
        /// <summary>Background of a hovered row or card.</summary>
        public static Color Hover = new Color(168, 110, 255) * 0.12f;
        /// <summary>Top edge highlight of cards.</summary>
        public static Color Edge = new Color(168, 110, 255) * 0.28f;  // glassy top edge of cards
        /// <summary>Background track of progress bars.</summary>
        public static Color Track = new Color(6, 3, 12) * 0.80f;
        /// <summary>Divider line colour.</summary>
        public static Color Line = new Color(168, 110, 255) * 0.25f;

        // The Obsidian values of the tinted colours, so a set without a palette (or with a partial one) falls back to them.
        private static readonly System.Collections.Generic.Dictionary<string, Color> Obsidian = new System.Collections.Generic.Dictionary<string, Color>
        {
            ["accent"] = Accent, ["title"] = TitleC, ["text"] = Text, ["muted"] = Muted, ["head"] = Head, ["shade"] = Shade, ["card"] = Card,
            ["row_alt"] = RowAlt, ["hover"] = Hover, ["edge"] = Edge, ["track"] = Track, ["line"] = Line,
        };

        /// <summary>
        /// Takes a set's palette (set.json "palette": name -> [r, g, b] or [r, g, b, opacity %]); names it leaves out keep
        /// the Obsidian colour. Call before building the window: controls read the colours when they are made.
        /// </summary>
        public static void Apply(System.Collections.Generic.IDictionary<string, int[]> palette)
        {
            Color C(string key)
            {
                if (palette == null || !palette.TryGetValue(key, out var v) || v == null || v.Length < 3) return Obsidian[key];
                var c = new Color(v[0], v[1], v[2]);
                return v.Length > 3 ? c * (v[3] / 100f) : c;
            }
            Accent = C("accent"); TitleC = C("title"); Text = C("text"); Muted = C("muted"); Head = C("head");
            Shade = C("shade"); Card = C("card"); RowAlt = C("row_alt"); Hover = C("hover"); Edge = C("edge"); Track = C("track"); Line = C("line");
        }

        /// <summary>
        /// Takes <paramref name="palette"/> until the result is disposed, then puts the colours back: a tab that shows the second
        /// armor builds its controls in that armor's colours (controls keep the colours they were made with).
        /// </summary>
        public static System.IDisposable Scope(System.Collections.Generic.IDictionary<string, int[]> palette)
        {
            var saved = new[] { Accent, TitleC, Text, Muted, Head, Shade, Card, RowAlt, Hover, Edge, Track, Line };
            Apply(palette);
            return new Restore(() =>
            {
                Accent = saved[0]; TitleC = saved[1]; Text = saved[2]; Muted = saved[3]; Head = saved[4]; Shade = saved[5];
                Card = saved[6]; RowAlt = saved[7]; Hover = saved[8]; Edge = saved[9]; Track = saved[10]; Line = saved[11];
            });
        }

        private sealed class Restore : System.IDisposable
        {
            private System.Action _undo;
            public Restore(System.Action undo) { _undo = undo; }
            public void Dispose() { _undo?.Invoke(); _undo = null; }
        }

        /// <summary>Vertical gap between rows in a list, in pixels.</summary>
        public const int RowGap = 4;

        // Textures from the game files (ids used by other published modules).
        /// <summary>Gold coin icon.</summary>
        public static AsyncTexture2D GoldIcon => AsyncTexture2D.FromAssetId(156904);
        /// <summary>Silver coin icon.</summary>
        public static AsyncTexture2D SilverIcon => AsyncTexture2D.FromAssetId(156907);
        /// <summary>Copper coin icon.</summary>
        public static AsyncTexture2D CopperIcon => AsyncTexture2D.FromAssetId(156902);
        /// <summary>Check mark icon.</summary>
        public static AsyncTexture2D CheckIcon => AsyncTexture2D.FromAssetId(154979);
        /// <summary>Cross icon.</summary>
        public static AsyncTexture2D CrossIcon => AsyncTexture2D.FromAssetId(154982);

        // Fonts
        /// <summary>Text sizes the user can pick (Settings sliders): every Menomonia size Blish ships but 8, smallest first.</summary>
        public static readonly int[] TextSizes = { 11, 12, 14, 16, 18, 20, 22, 24, 32, 34, 36 };

        /// <summary>Position of <paramref name="pt"/> on <see cref="TextSizes"/>; a size not on it counts as the nearest one.</summary>
        public static int SizeIndex(int pt)
        {
            int best = 0;
            for (int i = 1; i < TextSizes.Length; i++)
                if (System.Math.Abs(TextSizes[i] - pt) < System.Math.Abs(TextSizes[best] - pt)) best = i;
            return best;
        }

        /// <summary>The font size <paramref name="step"/> places along <see cref="TextSizes"/> from <paramref name="pt"/>, kept on the ladder.</summary>
        public static ContentService.FontSize SizeOf(int pt, int step = 0)
        {
            int i = System.Math.Max(0, System.Math.Min(TextSizes.Length - 1, SizeIndex(pt) + step));
            return (ContentService.FontSize)System.Enum.Parse(typeof(ContentService.FontSize), "Size" + TextSizes[i]);
        }

        /// <summary>The Menomonia font at <paramref name="size"/>, regular or bold.</summary>
        public static BitmapFont Font(ContentService.FontSize size, bool bold = false) =>
            GameService.Content.GetFont(ContentService.FontFace.Menomonia, size, bold ? ContentService.FontStyle.Bold : ContentService.FontStyle.Regular);
        /// <summary>Font of tab titles (24).</summary>
        public static BitmapFont TitleFont => Font(ContentService.FontSize.Size24);
        /// <summary>Font of card titles (18).</summary>
        public static BitmapFont SectionFont => Font(ContentService.FontSize.Size18);
        /// <summary>Default body font (16).</summary>
        public static BitmapFont BodyFont => GameService.Content.DefaultFont16;
        /// <summary>Small font (14).</summary>
        public static BitmapFont SmallFont => GameService.Content.DefaultFont14;
        /// <summary>Smallest font (12).</summary>
        public static BitmapFont TinyFont => GameService.Content.DefaultFont12;

        private static readonly System.Collections.Generic.Dictionary<BitmapFont, BitmapFont> SpacedFonts = new System.Collections.Generic.Dictionary<BitmapFont, BitmapFont>();
        private static readonly System.Collections.Generic.Dictionary<BitmapFont, int> LineGaps = new System.Collections.Generic.Dictionary<BitmapFont, int>();

        /// <summary>
        /// A copy of <paramref name="font"/> with <paramref name="spacing"/> extra pixels between letters and about a fifth of a
        /// line more between lines, for long reading text. Blish shares its fonts with every module, so the copy is made from the
        /// glyph map instead of changing the original; if the glyph map cannot be read (another MonoGame.Extended version), the
        /// original font is used.
        /// </summary>
        public static BitmapFont Spaced(BitmapFont font, int spacing = 1)
        {
            if (font == null) return null;
            if (SpacedFonts.TryGetValue(font, out var copy)) return copy;
            try
            {
                var field = typeof(BitmapFont).GetField("_characterMap", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                var map = field?.GetValue(font) as System.Collections.Generic.Dictionary<int, BitmapFontRegion>;
                var gap = System.Math.Max(3, font.LineHeight / 5);
                copy = map == null ? font : new BitmapFont(font.Name + " spaced", map.Values, font.LineHeight + gap) { LetterSpacing = font.LetterSpacing + spacing };
                if (copy != font) LineGaps[copy] = gap;
            }
            catch (System.Exception) { copy = font; }
            SpacedFonts[font] = copy;
            return copy;
        }

        /// <summary>
        /// <paramref name="text"/> with line breaks so no line is wider than <paramref name="width"/>, measuring whole lines the
        /// way they are drawn. Blish's own Label wrapping undercounts letter spacing, so spaced text can run past the right edge.
        /// </summary>
        public static string Wrap(BitmapFont font, string text, int width)
        {
            if (font == null || string.IsNullOrEmpty(text)) return text ?? "";
            var lines = new System.Collections.Generic.List<string>();
            foreach (var para in text.Replace("\r", "").Split('\n'))
            {
                var line = "";
                foreach (var word in para.Split(' '))
                {
                    var next = line == "" ? word : line + " " + word;
                    if (line != "" && font.MeasureString(next).Width > width) { lines.Add(line); line = word; }
                    else line = next;
                }
                lines.Add(line);
            }
            return string.Join("\n", lines);
        }

        /// <summary>The extra pixels <see cref="Spaced"/> added below each line of <paramref name="font"/> (0 for other fonts).</summary>
        public static int LineGap(BitmapFont font) => font != null && LineGaps.TryGetValue(font, out var gap) ? gap : 0;

        /// <summary>Item name colour for a rarity name; the text colour for an unknown one.</summary>
        public static Color Rarity(string rarity)
        {
            switch (rarity)
            {
                case "Junk": return new Color(170, 170, 170);
                case "Basic": return new Color(225, 225, 225);
                case "Fine": return new Color(74, 146, 236);
                case "Masterwork": return new Color(43, 184, 14);
                case "Rare": return new Color(237, 214, 30);
                case "Exotic": return new Color(235, 154, 1);
                case "Ascended": return new Color(234, 58, 132);
                case "Legendary": return new Color(159, 47, 244);
                default: return Text;
            }
        }

        /// <summary>Colour of a material group: Buy gold, Farm green, time-gated teal, Craft orange.</summary>
        public static Color Group(string group)
        {
            switch (group)
            {
                case MatGroup.Buy: return GoldC;
                case MatGroup.Farm: return new Color(120, 200, 110);
                case MatGroup.Gated: return new Color(80, 205, 210);   // teal: distinct from the default violet accent
                case MatGroup.Craft: return new Color(240, 150, 70);
                default: return Info;
            }
        }

        /// <summary>Colour of a timegate row by urgency.</summary>
        public static Color Of(Urgency u)
        {
            switch (u)
            {
                case Urgency.Done:
                case Urgency.Green: return Good;
                case Urgency.Yellow: return Warn;
                case Urgency.Red: return Bad;
                default: return Text;
            }
        }

        /// <summary>Colour of a task by its timing.</summary>
        public static Color Of(Timing t)
        {
            switch (t)
            {
                case Timing.Now: return Good;
                case Timing.Soon: return Warn;
                case Timing.Later: return Text;
                default: return Muted;
            }
        }
    }
}
