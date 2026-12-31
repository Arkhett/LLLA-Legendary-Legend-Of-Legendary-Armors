// Translation check for development: a language forced by a file, and a log line for every text wider than its control.
// Debug builds only.
#if DEBUG
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Blish_HUD;
using Blish_HUD.Controls;

namespace LLLA.UI
{
    /// <summary>
    /// Off unless the module's save folder has a "dev-language.txt" with a two-letter code ("de"). The UI then loads in that language
    /// whatever Blish HUD uses (item names keep Blish's language), and texts cut by a fixed width are written to Blish HUD's log.
    /// </summary>
    internal static class LayoutCheck
    {
        private static readonly Logger Logger = Logger.GetLogger(typeof(LayoutCheck));
        private static readonly HashSet<string> Seen = new HashSet<string>();

        /// <summary>Whether <see cref="Run"/> looks at anything.</summary>
        public static bool On { get; set; }

        /// <summary>The code in <paramref name="dir"/>'s dev-language.txt; null without the file.</summary>
        public static string ForcedLanguage(string dir)
        {
            var file = Path.Combine(dir, "dev-language.txt");
            if (!File.Exists(file)) return null;
            var code = File.ReadAllText(file).Trim();
            return code.Length == 2 ? code.ToLowerInvariant() : null;
        }

        /// <summary>Logs each cut text under <paramref name="root"/> once.</summary>
        public static void Run(Container root)
        {
            if (!On || root == null) return;
            foreach (var c in root.Children.ToList())
            {
                if (!c.Visible) continue;
                if (c is Label l) { if (!l.AutoSizeWidth && !l.WrapText) Check(l.Text, l.Font, l.Width, 0, "label"); }
                else if (c is StandardButton b) Check(b.Text, GameService.Content.DefaultFont14, b.Width, 8, "button");
                else if (c is Checkbox x) Check(x.Text, GameService.Content.DefaultFont14, x.Width, 20, "checkbox");
                if (c is Container inner) Run(inner);
            }
        }

        private static void Check(string text, MonoGame.Extended.BitmapFonts.BitmapFont font, int width, int pad, string kind)
        {
            if (string.IsNullOrEmpty(text) || font == null) return;
            var need = text.Split('\n').Max(line => (int)System.Math.Ceiling(font.MeasureString(line).Width)) + pad;
            if (need > width && Seen.Add(kind + width + text)) Logger.Warn("Cut " + kind + ": \"" + text + "\" needs " + need + " px, has " + width);
        }
    }
}
#endif
