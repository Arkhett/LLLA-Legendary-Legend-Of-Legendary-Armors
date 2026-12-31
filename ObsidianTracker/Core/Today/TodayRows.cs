// The rows of the Today tab: task status, timed runs and sub-rows.
using System;
using System.Collections.Generic;

namespace LLLA.Core
{
    /// <summary>Status of a Today task; the values order the open tasks first.</summary>
    public enum TaskStatus
    {
        /// <summary>Open.</summary>
        Pending = 0,
        /// <summary>Not readable, so verify by hand.</summary>
        Check = 1,
        /// <summary>Finished.</summary>
        Done = 3,
        /// <summary>Not needed now.</summary>
        NotNeeded = 4
    }

    /// <summary>One start of a scheduled event: either running now, or the next start.</summary>
    public class Run
    {
        /// <summary>Name of the schedule entry; empty when it has none.</summary>
        public string Name;
        /// <summary>Start of the latest run and of the next one (UTC).</summary>
        public DateTime LastStartUtc, NextStartUtc;
        /// <summary>True while the latest run is still within its window.</summary>
        public bool IsNow;
        /// <summary>Minutes since the latest start, and until the next start (rounded up).</summary>
        public long MinutesSinceStart, MinutesToNext;
    }

    /// <summary>A weekly achievement shown under a Today row.</summary>
    public class SubRow
    {
        /// <summary>Achievement title.</summary>
        public string Title;
        /// <summary>Progress text.</summary>
        public string Progress;
        /// <summary>True when finished.</summary>
        public bool Done;
    }

    /// <summary>A row of the Today tab.</summary>
    public class TodayRow
    {
        /// <summary>The task this row shows.</summary>
        public TodayTask Task;
        /// <summary>Status of the task.</summary>
        public TaskStatus Status;
        /// <summary>Short text beside the status; empty when there is none.</summary>
        public string Detail = "";
        /// <summary>The material the task feeds; null when it has none.</summary>
        public MaterialRow Mat;
        /// <summary>Weekly achievements under the task, open ones first.</summary>
        public List<SubRow> Subs = new List<SubRow>();

        /// <summary>True when the player untracked the task (counted as not needed).</summary>
        public bool Untracked;

        /// <summary>Upper-case label of <see cref="Status"/>; "NOT TRACKED" for an untracked task.</summary>
        public string StatusLabel => Untracked ? Loc.T("status.badge.untracked") : Today.Label(Status);
    }
}
