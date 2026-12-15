// UI string table: every user-visible UI text by key, English in Data/strings/en.json, other languages beside it.
// Guide text and game names (items, currencies, achievements) are not in the table.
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
        private static Dictionary<string, string> _en, _lang;

        /// <summary>Two-letter code of the language in use ("en" until <see cref="Use"/> picks another).</summary>
        public static string Lang { get; private set; } = "en";

        /// <summary>English, read from the embedded en.json on first use.</summary>
        public static IReadOnlyDictionary<string, string> English => _en ?? (_en = Read("en") ?? new Dictionary<string, string>());

        /// <summary>Uses <paramref name="lang"/> (two-letter code); a language without a strings file shows English.</summary>
        public static void Use(string lang)
        {
            Lang = string.IsNullOrEmpty(lang) ? "en" : lang.ToLowerInvariant();
            _lang = Lang == "en" ? null : Read(Lang);
        }

        /// <summary>The text of <paramref name="key"/> in the language in use, else English, else the key.</summary>
        public static string T(string key)
        {
            if (_lang != null && _lang.TryGetValue(key, out var s)) return s;
            return English.TryGetValue(key, out var en) ? en : key;
        }

        /// <summary>The text of <paramref name="key"/> with {0}, {1} ... filled in (invariant number format, as elsewhere in the module).</summary>
        public static string F(string key, params object[] args) => string.Format(CultureInfo.InvariantCulture, T(key), args);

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
