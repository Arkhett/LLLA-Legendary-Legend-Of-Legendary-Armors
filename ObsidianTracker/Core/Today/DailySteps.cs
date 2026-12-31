// The Today tab's optional rows: collection steps that today's daily achievements favour.
// Built from Req.DailySteps and the day's achievement ids; shown for tracked pieces only.
using System;
using System.Collections.Generic;
using System.Linq;

namespace LLLA.Core
{
    /// <summary>A Today row made from a <see cref="DailyStep"/>; never part of <see cref="Req.Today"/>.</summary>
    public sealed class StepTask : TodayTask
    {
        /// <summary>The step's <see cref="DailyStep.Kind"/>; the daily achievement that asks for it (null in the map section); progress text, empty when there is none to show.</summary>
        public string Kind, Daily, Progress = "";
        /// <summary>True when the account has finished the step.</summary>
        public bool Done;
    }

    /// <summary>
    /// The two optional sections of the Today tab: steps a daily achievement of today asks for (<see cref="Events"/>), and the other
    /// steps on the maps that have dailies today (<see cref="MapEvents"/>). They count in no "x/y done" and no Daily or Weekly pill.
    /// </summary>
    public static class DailySteps
    {
        /// <summary>The <see cref="TodayTask.Period"/> of each section.</summary>
        public const string Events = "DailySteps", MapEvents = "MapSteps";
        /// <summary>The kinds in the order their headings are shown.</summary>
        public static readonly string[] Kinds = { "meta", "event", "raid", "fractal", "solo" };

        /// <summary>True for a row of the two sections.</summary>
        public static bool Is(TodayTask t) => t is StepTask;

        /// <summary>
        /// The steps of both sections by kind, then in data order. A finished step stays, as done. A step is left out when no tracked piece still
        /// needs the collection, when neither a daily nor its map is up today, and, unless finished, when the collection is done or the
        /// step cannot be done now (<see cref="Possible"/>). It is never in both sections.
        /// </summary>
        public static List<StepTask> Tasks(TrackerModel M)
        {
            var today = M.Cat.DailyIds;
            var maps = new HashSet<int>(M.Req.DailyMaps.Where(m => m.Dailies.Any(today.Contains)).SelectMany(m => m.Maps));
            var tasks = new List<StepTask>();
            foreach (var s in M.Req.DailySteps)
            {
                var daily = DailyName(M, s, today);
                if (daily == null && s.Maps?.Any(maps.Contains) != true) continue;
                var parent = M.Req.Collections.FirstOrDefault(c => c.Id == s.Parent);
                if (parent == null || !Wanted(M, parent)) continue;
                if (!Done(M.Cat, s) && (M.CollectionDone.Contains(parent.DoneKey) || !Possible(M, s))) continue;
                tasks.Add(Task(M, s, parent, daily));
            }
            return tasks.OrderBy(t => Array.IndexOf(Kinds, t.Kind)).ToList();
        }

        /// <summary>True when the account has finished the step: its achievement, or its entry in the achievement's list.</summary>
        public static bool Done(Catalog cat, DailyStep s)
        {
            var p = cat.AchProgress.Get(s.Ach);
            return p != null && (p.Done || (s.Bit is int bit && p.Bits?.Contains(bit) == true));
        }

        /// <summary>False while the step cannot be done: its achievement or collection is not open yet, or the weekly chest with its item is already taken.</summary>
        public static bool Possible(TrackerModel M, DailyStep s) =>
            !(s.Auto?.Type == "raid" && M.Acc.Raids?.Contains(s.Auto.Raid) == true) && Open(M.Cat, s.Ach) && Open(M.Cat, s.Parent);

        /// <summary>
        /// Whether the account can make progress on an achievement. The API leaves out achievements without progress, so one that has to be
        /// opened first counts as closed when it is missing, unless another one opened the same way (same text) is there.
        /// </summary>
        private static bool Open(Catalog cat, int id)
        {
            AchProgress p = cat.AchProgress.Get(id);
            AchDef def = cat.AchDefs.Get(id);
            if (p?.Done == true || def == null) return true;
            if (p?.Unlocked == false) return false;
            if (def.Prerequisites?.Any(q => cat.AchDefs.ContainsKey(q) && cat.AchProgress.Get(q)?.Done != true) == true) return false;
            if (p != null || !def.Flags.Contains("RequiresUnlock")) return true;
            return !string.IsNullOrEmpty(def.LockedText)
                && cat.AchDefs.Values.Any(d => d.LockedText == def.LockedText && cat.AchProgress.Get(d.Id) is AchProgress other && other.Unlocked != false);
        }

        /// <summary>True when a tracked piece that is not made yet takes the collection.</summary>
        private static bool Wanted(TrackerModel M, PieceCollection c) =>
            M.Req.Pieces.Any(p => (c.Slot == p.Slot || (c.Slot != null && c.Slot == p.Group)) && M.Tracks(p) && !M.Crafted.Contains(p.Slot));

        /// <summary>Name of the first daily achievement of today that asks for the step; null when none does.</summary>
        private static string DailyName(TrackerModel M, DailyStep s, ICollection<int> today)
        {
            foreach (var id in s.Dailies ?? new List<int>())
                if (today.Contains(id)) return Names.Achievement(id, M.Cat.AchDefs.Get(id)?.Name) ?? "";
            return null;
        }

        private static StepTask Task(TrackerModel M, DailyStep s, PieceCollection parent, string daily)
        {
            // A step in a list is named by the item it gives; one that is an achievement by that achievement.
            var title = s.Item != 0 ? Names.Item(s.Item, s.Name) : s.Bit == null ? Names.Achievement(s.Ach, s.Name) : s.Name;
            var collection = Names.Achievement(parent.Id, parent.Name);
            var piece = Words.Slot(parent.Slot);
            return new StepTask
            {
                Id = "ds_" + s.Key, Period = daily != null ? Events : MapEvents, Kind = s.Kind, Daily = daily, Done = Done(M.Cat, s), Progress = Progress(M.Cat, s),
                Task = title, Reward = collection == title ? piece : piece + " - " + collection,
                Where = s.Where, How = s.How, Link = s.Link, Wp = s.Wp, WpName = s.WpName, Schedule = s.Schedule, Maps = s.Maps,
            };
        }

        /// <summary>"3 of 15 done" for a step that is an achievement with a count; empty for the others.</summary>
        private static string Progress(Catalog cat, DailyStep s)
        {
            if (s.Bit != null) return "";
            var p = cat.AchProgress.Get(s.Ach);
            var max = p?.Max ?? cat.AchDefs.Get(s.Ach)?.LastTierCount ?? 1;
            return max > 1 ? Loc.F("taskstatus.ofDone", p?.Current ?? 0, max) : "";
        }
    }
}
