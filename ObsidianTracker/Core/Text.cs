// Number, text and time helpers shared by the tabs: formatting, wrapping, resets and unix time.
using System;
using System.Globalization;
using System.Linq;

namespace LLLA.Core
{
    /// <summary>Number and text formatting shared by the tabs.</summary>
    public static class Text
    {
        /// <summary>Lower-case invariant text; empty for null.</summary>
        public static string Lower(string s) => (s ?? "").ToLowerInvariant();

        /// <summary>JavaScript Math.round: halves round up.</summary>
        public static double JsRound(double x) => Math.Floor(x + 0.5);

        /// <summary>Copper to gold with 2 decimals.</summary>
        public static double Gold(double copper) => JsRound(copper / 100) / 100;

        /// <summary>Thousands separators (en-US).</summary>
        public static string N(long n) => n.ToString("#,0", CultureInfo.InvariantCulture);

        /// <summary>"3h 05m", or "2d 4h" past a day.</summary>
        public static string Until(double ms)
        {
            var m = (long)Math.Max(0, Math.Floor(ms / 60000));
            var h = m / 60;
            return h >= 24 ? Loc.F("unit.dh", h / 24, h % 24) : Hours(m);
        }

        /// <summary>"45 min" under an hour, else "1h 05m".</summary>
        public static string InMinutes(long mins) => mins < 60 ? Loc.F("unit.min", mins) : Hours(mins);

        /// <summary>Minutes as "1h 05m".</summary>
        public static string Hours(long mins) => Loc.F("unit.hm", mins / 60, (mins % 60).ToString("00"));

        /// <summary>Gold, silver and copper as "1g 23s 45c"; a null part is left out.</summary>
        public static string Coins(string g, long? s, long? c) => string.Join(" ", new[]
        {
            g == null ? null : Loc.F("unit.g", g), s == null ? null : Loc.F("unit.s", s), c == null ? null : Loc.F("unit.c", c),
        }.Where(x => x != null));

        /// <summary>Breaks text at spaces into lines of at most <paramref name="width"/> chars (a longer word keeps its own line).
        /// Past <paramref name="maxLines"/> the last line ends in "...".</summary>
        public static string Wrap(string s, int width, int maxLines = int.MaxValue)
        {
            var lines = new System.Collections.Generic.List<string>();
            var line = "";
            foreach (var word in (s ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (line.Length > 0 && line.Length + 1 + word.Length > width) { lines.Add(line); line = word; }
                else line = line.Length == 0 ? word : line + " " + word;
            }
            if (line.Length > 0) lines.Add(line);
            if (lines.Count > maxLines)
            {
                lines.RemoveRange(maxLines, lines.Count - maxLines);
                lines[maxLines - 1] += " ...";
            }
            return string.Join("\n", lines);
        }
    }

    /// <summary>Time helpers in UTC: unix milliseconds, reset days and reset times.</summary>
    public static class Time
    {
        private static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        /// <summary>Unix time in milliseconds of a UTC instant.</summary>
        public static long ToUnixMs(DateTime utc) => (long)(utc - Epoch).TotalMilliseconds;
        /// <summary>The UTC instant of a unix time in milliseconds.</summary>
        public static DateTime FromUnixMs(double ms) => Epoch.AddMilliseconds(ms);

        /// <summary>The reset day of an instant: "yyyy-MM-dd" in UTC.</summary>
        public static string UtcDay(DateTime utc) => utc.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        /// <summary>A UTC instant shown in <paramref name="tz"/> with <paramref name="format"/> (invariant culture).</summary>
        public static string Local(DateTime utc, TimeZoneInfo tz, string format) =>
            Loc.Date(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), tz), format);

        /// <summary>00:00 UTC of the day of an instant.</summary>
        public static DateTime DayStart(DateTime utc) => new DateTime(utc.Year, utc.Month, utc.Day, 0, 0, 0, DateTimeKind.Utc);

        /// <summary>Next daily reset (00:00 UTC).</summary>
        public static DateTime NextDailyReset(DateTime utc) => DayStart(utc).AddDays(1);

        /// <summary>Next weekly reset (Monday 07:30 UTC).</summary>
        public static DateTime NextWeeklyReset(DateTime utc)
        {
            var dow = ((int)utc.DayOfWeek + 6) % 7; // Monday = 0
            var wk = DayStart(utc).AddDays(-dow).AddHours(7.5);
            return wk <= utc ? wk.AddDays(7) : wk;
        }
    }
}
