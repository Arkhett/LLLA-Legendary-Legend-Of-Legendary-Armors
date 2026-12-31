// Theme: fonts by text size, line gaps and text wrapping.
using Blish_HUD;
using MonoGame.Extended.BitmapFonts;

namespace LLLA.UI
{
    internal static partial class Theme
    {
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
    }
}
