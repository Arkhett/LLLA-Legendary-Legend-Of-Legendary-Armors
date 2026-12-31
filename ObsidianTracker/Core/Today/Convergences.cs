// The weekly convergence achievements: their schedule texts and matching to the weekly rows.
using System;
using System.Collections.Generic;
using System.Linq;

namespace LLLA.Core
{
    /// <summary>
    /// The weekly convergence achievements ("(Weekly) Convergences: ..."), one per convergence, read from the API with the other weeklies
    /// (weekly reset Monday 07:30 UTC). A convergence boss also gives the Extractor buff for 6 h.
    /// </summary>
    public static class Convergences
    {
        /// <summary>How long the Extractor buff from a convergence boss lasts.</summary>
        public static readonly TimeSpan Extractor = TimeSpan.FromHours(6);

        /// <summary>Id, short name, the text that picks its weekly achievement (none for Outer Nayos, the first one), tooltip.</summary>
        public static readonly (string Id, string Name, string Match, string Tip)[] All =
        {
            ("soto", "Outer Nayos", null, "Secrets of the Obscure convergence: Wizard's Tower, every 3 h at :30 from 01:30 UTC."),
            ("jw", "Mount Balrior", "mount balrior", "Janthir Wilds convergence: Lowland Shore, Harvest Den, every 3 h from 00:00 UTC."),
            ("voe", "Nexus of Eternity", "nexus of eternity", "Visions of Eternity convergence: Leyspring Hollows, every 3 h from 01:00 UTC."),
        };

        /// <summary>The week a time belongs to: the "yyyy-MM-dd" of the weekly reset that started it.</summary>
        public static string Week(DateTime utc) => Time.UtcDay(Time.NextWeeklyReset(utc).AddDays(-7));

        /// <summary>
        /// Each convergence's weekly achievement among the weekly rows, in <see cref="All"/> order; null where the API has none.
        /// "(Weekly) Convergences" alone is Outer Nayos; challenge mode weeklies are left out.
        /// </summary>
        public static AchRow[] FromWeekly(IEnumerable<AchRow> weekly)
        {
            var conv = weekly.Where(w => Text.Lower(w.Name).Contains("convergences") && !Text.Lower(w.Name).Contains("challenge")).ToList();
            return All.Select(c => c.Match == null
                    ? conv.FirstOrDefault(w => !All.Any(o => o.Match != null && Text.Lower(w.Name).Contains(o.Match)))
                    : conv.FirstOrDefault(w => Text.Lower(w.Name).Contains(c.Match)))
                .ToArray();
        }

        /// <summary>
        /// True when <paramref name="name"/> is a convergence (<see cref="All"/>) whose weekly achievement among <paramref name="weekly"/> is done.
        /// The name is a run's, so it may be in the language in use (<see cref="DataText"/> translates the schedule names).
        /// </summary>
        public static bool WeeklyDone(IEnumerable<AchRow> weekly, string name)
        {
            var i = Array.FindIndex(All, c => c.Name == name || Loc.Data(c.Name) == name);
            return i >= 0 && FromWeekly(weekly)[i]?.Done == true;
        }

        /// <summary>
        /// The title shown for weekly row <paramref name="w"/>: a convergence weekly shows only its convergence name, in the language in use
        /// (the API's "(Weekly) Convergences" alone is Outer Nayos); other rows, challenge mode ones too, keep their own title.
        /// </summary>
        public static string Title(AchRow w)
        {
            var i = Array.IndexOf(FromWeekly(new[] { w }), w);
            return i >= 0 ? Loc.Data(All[i].Name) : w.Title;
        }

        /// <summary>Count shown for a weekly row: its tier progress, or the tier total once done.</summary>
        public static int Count(AchRow r) => r == null ? 0 : (int)(r.Done ? r.Max : r.Current);
    }
}
