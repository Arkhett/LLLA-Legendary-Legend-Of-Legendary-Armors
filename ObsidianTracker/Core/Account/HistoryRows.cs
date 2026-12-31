// A saved day and the weekly summary shown on the History tab.
using System.Collections.Generic;

namespace LLLA.Core
{
    /// <summary>
    /// One reset day's account picture for one armor weight: the last update of that day.
    /// Today's snapshot is replaced on every update until the daily reset.
    /// </summary>
    public class DaySnapshot
    {
        /// <summary>UTC reset day "yyyy-MM-dd".</summary>
        public string Day;
        /// <summary>Armor weight the snapshot is for.</summary>
        public string Weight;
        /// <summary>Unix time in milliseconds of the update.</summary>
        public long T;
        /// <summary>Progress towards the full set, 0..1 (see <c>History.SetProgress</c>).</summary>
        public double SetPct;
        /// <summary>Number of pieces crafted.</summary>
        public int Crafted;
        /// <summary>Slots of the pieces crafted; null in days saved without it (see <see cref="History.CraftedOf(DaySnapshot)"/>).</summary>
        public List<string> CraftedSlots;
        /// <summary>Gold in the wallet at the update.</summary>
        public double Gold;
        /// <summary>Piece slot -> progress 0..1.</summary>
        public Dictionary<string, double> Pieces = new Dictionary<string, double>();
        /// <summary>Material key -> how many the account had.</summary>
        public Dictionary<string, long> V = new Dictionary<string, long>();
        /// <summary>
        /// True for a day taken from the shared records (<see cref="TrackerModel.SharedDays"/>): from before this set was tracked, with the
        /// plain account counts in <see cref="V"/> and no progress or pieces.
        /// </summary>
        [Newtonsoft.Json.JsonIgnore] public bool Shared;
    }

    /// <summary>The History tab's weekly card: what changed over up to 7 reset days.</summary>
    public class WeekSummary
    {
        /// <summary>The day measured from and the last day, "yyyy-MM-dd".</summary>
        public string From, To;
        /// <summary>Progress gained, in 0..1 share points.</summary>
        public double Progress;
        /// <summary>Wallet gold change.</summary>
        public double Gold;
        /// <summary>Change in trading post value of the tracked materials, what went into crafted pieces not a loss, in copper (count change times the last day's buy-order price).</summary>
        public long MaterialsCopper;
        /// <summary>Timegate days crafted and the days a timegate could have been crafted.</summary>
        public int GatesDone, GatesPossible;
    }
}
