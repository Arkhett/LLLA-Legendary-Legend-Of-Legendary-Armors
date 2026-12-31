// UI string table: every user-visible UI text by key, English in Data/strings/en.json, other languages beside it.
// The text of the set data and the tips is translated by <lang>-data.json, English text -> text. Guide text stays English;
// item, currency and achievement names come from the API (Names).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Newtonsoft.Json;

namespace LLLA.Core
{
    /// <summary>
    /// The UI strings: <see cref="T"/> gives the text of a key in the chosen language (<see cref="Use"/>), falling back to English,
    /// and to the key itself when English lacks it too. Data/strings/&lt;lang&gt;.json holds one language: a flat object key -> text;
    /// format strings take {0}, {1} like string.Format.
    /// </summary>
    public static class Loc
    {
        private static Dictionary<string, string> _en, _lang, _data;

        /// <summary>Two-letter code of the language in use ("en" until <see cref="Use"/> picks another).</summary>
        public static string Lang { get; private set; } = "en";

        /// <summary>Whether the UI shows a translation: false in English and in a language without a strings file.</summary>
        public static bool Translated => _lang != null;

        /// <summary>English, read from the embedded en.json on first use.</summary>
        public static IReadOnlyDictionary<string, string> English => _en ?? (_en = Read("en") ?? new Dictionary<string, string>());

        /// <summary>Uses <paramref name="lang"/> (two-letter code); a language without a strings file shows English.</summary>
        public static void Use(string lang)
        {
            Lang = string.IsNullOrEmpty(lang) ? "en" : lang.ToLowerInvariant();
            _lang = Lang == "en" ? null : Read(Lang);
            var data = Lang == "en" ? null : Read(Lang + "-data");
            _data = data == null ? null : new Dictionary<string, string>(data, StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>The text of <paramref name="key"/> in the language in use, else English, else the key.</summary>
        public static string T(string key)
        {
            if (_lang != null && _lang.TryGetValue(key, out var s)) return s;
            return English.TryGetValue(key, out var en) ? en : key;
        }

        /// <summary>The number and date format of the language in use (<see cref="Lang"/>), invariant in English and any other language.</summary>
        public static CultureInfo Culture => Cultures.TryGetValue(Lang, out var c) ? c : CultureInfo.InvariantCulture;

        /// <summary>The text of <paramref name="key"/> with {0}, {1} ... filled in (numbers in the format of <see cref="Culture"/>).</summary>
        public static string F(string key, params object[] args) => string.Format(Culture, T(key), args);

        /// <summary>
        /// The text of <paramref name="key"/> for an English text that also lives in the code or the set data. It is translated only
        /// while the table's English still says the same (upper and lower case aside); otherwise <paramref name="english"/> is shown.
        /// </summary>
        public static string Or(string key, string english) =>
            _lang != null && English.TryGetValue(key, out var en) && string.Equals(en, english, StringComparison.OrdinalIgnoreCase) ? T(key) : english;

        /// <summary>A text of the set data or the tips in the language in use; itself when it is not listed (see <see cref="DataText"/>).</summary>
        public static string Data(string english) => _data != null && !string.IsNullOrEmpty(english) && _data.TryGetValue(english, out var s) ? s : english;

        /// <summary>
        /// A label for the middle of a sentence: lower case in English, only the first letter in a translation (its other capitals
        /// belong to names); German keeps its nouns as they are.
        /// </summary>
        public static string Lower(string text) =>
            Lang == "de" || string.IsNullOrEmpty(text) ? text : _lang == null ? text.ToLowerInvariant() : char.ToLowerInvariant(text[0]) + text.Substring(1);

        /// <summary>A number with the decimal mark of the language in use: 6.91 in English, 6,91 in the others.</summary>
        public static string Decimal(double n) => n.ToString("0.##", Culture);

        /// <summary>A date or time with the month and day names of the language in use; German writes "22. Dez" and a bare day "22.".</summary>
        public static string Date(DateTime t, string format) =>
            t.ToString(Lang == "de" ? (format == "dd" ? "dd." : format.Replace("dd MMM", "dd. MMM")) : format, Culture);
        private static readonly Dictionary<string, CultureInfo> Cultures = new Dictionary<string, CultureInfo>
        {
            ["de"] = CultureInfo.GetCultureInfo("de-DE"), ["es"] = CultureInfo.GetCultureInfo("es-ES"), ["fr"] = French(),
        };

        // fr-FR with a plain no-break space between thousands: the game fonts have no narrow one.
        private static CultureInfo French()
        {
            var c = (CultureInfo)CultureInfo.GetCultureInfo("fr-FR").Clone();
            c.NumberFormat.NumberGroupSeparator = "\u00a0";
            return c;
        }

        /// <summary>Reads Data/strings/<paramref name="lang"/>.json from the assembly; null when it is not there.</summary>
        private static Dictionary<string, string> Read(string lang)
        {
            using (var s = typeof(Loc).Assembly.GetManifestResourceStream(ModuleIds.DataResource + "strings." + lang + ".json"))
            {
                if (s == null) return null;
                using (var r = new StreamReader(s))
                    return JsonConvert.DeserializeObject<Dictionary<string, string>>(r.ReadToEnd());
            }
        }
    }
}
