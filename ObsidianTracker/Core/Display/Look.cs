// Display decisions the UI colours by, free of Blish HUD types so they can be unit-tested.
using System.Collections.Generic;
using System.Linq;

namespace LLLA.Core
{
    /// <summary>How close a scheduled task is.</summary>
    public enum Timing
    {
        /// <summary>Not scheduled.</summary>
        None,
        /// <summary>Starts later.</summary>
        Later,
        /// <summary>Starts soon.</summary>
        Soon,
        /// <summary>Running now.</summary>
        Now
    }

    /// <summary>Pure display decisions the UI colours by (no Blish refs, so they are unit-tested).</summary>
    public static class Look
    {
        /// <summary>Minutes before the next start that count as Soon.</summary>
        public const int SoonMinutes = 30;

        /// <summary>Now when any run is on, Soon when the next start is within 30 min, else Later; None without a schedule.</summary>
        public static Timing TimingOf(IEnumerable<Run> runs)
        {
            var list = runs?.ToList() ?? new List<Run>();
            if (list.Count == 0) return Timing.None;
            if (list.Any(r => r.IsNow)) return Timing.Now;
            return list.Min(r => r.MinutesToNext) <= SoonMinutes ? Timing.Soon : Timing.Later;
        }

        /// <summary>Copper split into gold, silver and copper coins (negative values count as 0).</summary>
        public static (long Gold, long Silver, long Copper) Coins(long copper)
        {
            if (copper < 0) copper = 0;
            return (copper / 10000, copper / 100 % 100, copper % 100);
        }
    }
}
