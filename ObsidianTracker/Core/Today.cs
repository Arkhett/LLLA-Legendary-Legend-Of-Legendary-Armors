// The Today tab model: task rows, statuses read from the account, timed runs and the HUD strip text.
using System;
using System.Collections.Generic;
using System.Linq;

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

    /// <summary>The Today tab: daily and weekly tasks with status and next start.</summary>
    public static class Today
    {
        /// <summary>Upper-case label of a status.</summary>
        public static string Label(TaskStatus s)
        {
            switch (s)
            {
                case TaskStatus.Pending: return Loc.T("status.badge.pending");
                case TaskStatus.Done: return Loc.T("status.badge.done");
                case TaskStatus.NotNeeded: return Loc.T("status.badge.notNeeded");
                default: return Loc.T("status.badge.check");
            }
        }

        /// <summary>All rows in data order; sort with <see cref="Sorted"/> for display.</summary>
        public static List<TodayRow> Rows(TrackerModel M) =>
            M.Req.Today.Where(t => M.ShowSuffused || !IsSuffused(t)).Select(t => Row(M, t)).ToList();

        /// <summary>The tier 2 rows (Runestone, Tincture), hidden when the Suffused setting is off.</summary>
        public static bool IsSuffused(TodayTask t) => t.Auto?.Type == "runestone" || t.Auto?.Type == "tincture";

        /// <summary>Rows of one period ("Daily" / "Weekly"), open tasks first.</summary>
        public static IEnumerable<TodayRow> Sorted(IEnumerable<TodayRow> rows, string period) =>
            rows.Where(r => r.Task.Period == period).OrderBy(r => (int)r.Status);

        /// <summary>The row of one task: status, detail and, for weekly tasks, the sub rows with open ones first.</summary>
        public static TodayRow Row(TrackerModel M, TodayTask t)
        {
            var row = new TodayRow { Task = t, Mat = M.ByKey.Get(t.Mat ?? "") };
            (row.Status, row.Detail) = StatusOf(M, t, row.Mat);
            row.Untracked = M.Ticks.Get(t.Id) == TrackerState.TickSkip;
            var a = t.Auto;
            if (a?.Type == "weekly")
                foreach (var w in M.Weekly.Where(w => Matches(w, a))) row.Subs.Add(new SubRow { Title = w.Title, Progress = w.Progress, Done = w.Done });
            row.Subs = row.Subs.OrderBy(s => s.Done ? 1 : 0).ToList();
            return row;
        }

        /// <summary>True when the category of weekly achievement <paramref name="w"/> contains a match text of <paramref name="a"/>.</summary>
        private static bool Matches(AchRow w, TaskAuto a) => a.Match.Any(s => Text.Lower(w.Category).Contains(s));

        /// <summary>The detail of a task whose chest is claimed but whose pick has not shown up.</summary>
        public static string NotPicked(TaskAuto a) => Loc.F("taskstatus.notPicked", Names.Of(a?.Pick) ?? Loc.T("taskstatus.notPicked.item"));

        /// <summary>Order: manual tick, tier 2 rows, nothing left to craft, goal reached, then what the API shows for the task type.</summary>
        public static (TaskStatus, string) StatusOf(TrackerModel M, TodayTask t, MaterialRow m)
        {
            var a = t.Auto ?? new TaskAuto();
            var manual = M.Ticks.Get(t.Id);
            if (!string.IsNullOrEmpty(manual)) return manual == TrackerState.TickDone ? (TaskStatus.Done, Loc.T("taskstatus.marked")) : (TaskStatus.NotNeeded, "");
            if (a.Type == "runestone") return Suffused.RunestoneStatus(M.T2);
            if (a.Type == "tincture") return Suffused.TinctureStatus(M.T2);
            if (M.NothingToCraft) return (TaskStatus.NotNeeded, Loc.T("taskstatus.nothing"));
            if (m != null && m.Left <= 0 && t.Period == "Daily" && t.Id != "d_conv") return (TaskStatus.NotNeeded, Loc.T("taskstatus.goal"));
            bool? chest = null;
            if (!string.IsNullOrEmpty(a.Mapchest)) chest = M.Acc.MapChests.Any(c => c.StartsWith(a.Mapchest, StringComparison.Ordinal));
            if (a.Type == "mapchest") return chest == true ? (TaskStatus.Done, Loc.T("taskstatus.chest")) : (TaskStatus.Pending, "");
            if (a.Type == "gain")
            {
                var k = a.Kind + ":" + a.Id;
                var cur = M.Snapshot.Get(k);
                var baseline = M.State.BaselineFor(M.Day);
                var gn = cur - (baseline.TryGetValue(k, out var b) ? b : cur);
                var min = a.Min is long mn && mn != 0 ? mn : 1;
                if (chest == true && gn < min)
                    return (TaskStatus.Done, NotPicked(a));
                if (chest == true) return (TaskStatus.Done, Loc.F("taskstatus.chestGain", gn, Names.Of(a.Pick) ?? ""));
                if (gn >= min) return (TaskStatus.Done, Loc.F("taskstatus.since", gn));
                return (TaskStatus.Pending, gn > 0 ? Loc.F("taskstatus.since", gn) : "");
            }
            if (a.Type == "league")
            {
                var l = M.Acc.Pvp;
                if (l == null) return (TaskStatus.Check, Loc.T("taskstatus.pips.perm"));
                if (l.Failed) return (TaskStatus.Check, Loc.T("taskstatus.pips.failed"));
                if (l.NoGames) return (TaskStatus.Pending, Loc.T("taskstatus.pips.none"));
                var detail = Loc.F("taskstatus.pips", l.TotalPoints, l.Repeats > 0 ? Loc.F("taskstatus.pips.repeat", l.Repeats) : "");
                return (TaskStatus.Pending, l.TotalPoints >= 670 ? detail + Loc.T("taskstatus.pips.all") : detail);
            }
            if (a.Type == "gifts")
            {
                long left = 0, need = 0;
                foreach (var q in M.Req.MapGifts) { left += M.ByKey[q.Key].Left; need += M.ByKey[q.Key].Full; }
                return left <= 0 ? (TaskStatus.Done, Loc.T("taskstatus.gifts.all")) : (TaskStatus.Pending, Loc.F("taskstatus.gifts", need - left, need));
            }
            if (a.Type == "weekly")
            {
                var rows = M.Weekly.Where(w => Matches(w, a)).ToList();
                if (rows.Count == 0) return (TaskStatus.Check, Loc.T("taskstatus.noData"));
                var open = rows.Count(w => !w.Done);
                return (open > 0 ? TaskStatus.Pending : TaskStatus.Done, Loc.F("taskstatus.ofDone", rows.Count - open, rows.Count));
            }
            var ids = a.Type == "category" ? M.Cat.Categories.FirstOrDefault(c => c.Id == a.Id)?.AchievementIds : a.Type == "achievements" ? a.Ids : null;
            if (a.Type == "category" && (ids == null || ids.Count == 0)) return (TaskStatus.Check, Loc.T("taskstatus.noData"));
            if (ids != null && ids.Count > 0)
            {
                var done = ids.Count(id => M.Cat.AchProgress.TryGetValue(id, out var p) && p.Done);
                var need = a.Min is long mn2 && mn2 > 0 ? (int)Math.Min(mn2, ids.Count) : ids.Count;
                return (done >= need ? TaskStatus.Done : TaskStatus.Pending, Loc.F("taskstatus.ofDone", done, need));
            }
            // No auto type: the module reads nothing for this task, so only a manual mark changes it.
            return (TaskStatus.Check, t.Auto == null ? Loc.T("taskstatus.manual") : "");
        }

        /// <summary>Current or next start of each scheduled event of a task; empty for "any time" tasks.</summary>
        public static List<Run> Runs(TodayTask t, DateTime nowUtc)
        {
            var output = new List<Run>();
            var nowMs = Time.ToUnixMs(nowUtc);
            var dayStart = Time.ToUnixMs(Time.DayStart(nowUtc));
            foreach (var s in t.Schedule ?? new List<ScheduleEntry>())
            {
                var hm = s.Start.Split(':');
                long first = dayStart - 86400000L + long.Parse(hm[0]) * 3600000L + long.Parse(hm[1]) * 60000L, step = s.Every * 60000L;
                var k = (long)Math.Floor((double)(nowMs - first) / step);
                long last = first + k * step, nxt = last + step;
                var since = (long)Math.Floor((nowMs - last) / 60000.0);
                output.Add(new Run
                {
                    Name = s.Name ?? "", LastStartUtc = Time.FromUnixMs(last), NextStartUtc = Time.FromUnixMs(nxt),
                    IsNow = since < s.Window, MinutesSinceStart = since,
                    MinutesToNext = (long)Math.Floor((nxt - nowMs) / 60000.0) + 1
                });
            }
            return output;
        }

        /// <summary>The pending timed task to do next: one running now first, else the soonest start; null when none is left.</summary>
        public static (TodayTask Task, Run Run)? NextTimed(IEnumerable<TodayRow> rows, DateTime nowUtc)
        {
            var list = NextTimedList(rows, nowUtc, 1);
            return list.Count == 0 ? ((TodayTask, Run)?)null : list[0];
        }

        /// <summary>Up to <paramref name="count"/> pending timed tasks, each once at its soonest run: running now first, then by start.</summary>
        public static List<(TodayTask Task, Run Run)> NextTimedList(IEnumerable<TodayRow> rows, DateTime nowUtc, int count) =>
            rows.Where(r => r.Status == TaskStatus.Pending)
                .Select(r => (r.Task, Run: Runs(r.Task, nowUtc).OrderBy(x => x.IsNow ? 0 : 1).ThenBy(x => x.MinutesToNext).FirstOrDefault()))
                .Where(x => x.Run != null)
                .OrderBy(x => x.Run.IsNow ? 0 : 1).ThenBy(x => x.Run.MinutesToNext)
                .Take(count).ToList();

        /// <summary>
        /// The HUD strip's lines: up to <paramref name="count"/> next timed tasks, then (unless <paramref name="today"/> is false)
        /// today's done count and the timegate finish date; with <paramref name="weekly"/>, the weekly line while
        /// <see cref="WeeklyLine"/> gives one.
        /// </summary>
        public static string StripText(IList<TodayRow> rows, DateTime nowUtc, DateTime? finishUtc, TimeZoneInfo tz, int count = 1, bool today = true, bool weekly = false)
        {
            var next = NextTimedList(rows, nowUtc, Math.Max(1, count));
            var lines = next.Count == 0 ? new List<string> { Loc.T("today.strip.none") }
                : next.Select(n => n.Task.Task + (n.Run.Name != "" ? " (" + n.Run.Name + ")" : "")
                    + (n.Run.IsNow ? Loc.T("today.strip.now") : Loc.F("today.strip.in", Text.InMinutes(n.Run.MinutesToNext)))).ToList();
            var week = weekly ? WeeklyLine(rows, nowUtc) : null;
            if (week != null) lines.Add(week);
            if (!today) return string.Join("\n", lines);
            var counted = rows.Where(r => r.Status != TaskStatus.NotNeeded).ToList();
            lines.Add(Loc.F("today.strip.today", counted.Count(r => r.Status == TaskStatus.Done), counted.Count)
                + (finishUtc.HasValue ? Loc.F("today.strip.finish", Time.Local(finishUtc.Value, tz, "dd MMM yyyy")) : ""));
            return string.Join("\n", lines);
        }

        /// <summary>
        /// Timing of each task line at the top of <see cref="StripText"/>, in the same order (one per line); empty when it shows
        /// no task. Lines past these are not task lines.
        /// </summary>
        public static List<Timing> StripTimings(IList<TodayRow> rows, DateTime nowUtc, int count = 1) =>
            NextTimedList(rows, nowUtc, Math.Max(1, count)).Select(n => Look.TimingOf(new[] { n.Run })).ToList();

        /// <summary>"Weekly x/y done, reset in ..." while weekly tasks are open in the last <see cref="Tips.WeeklyHours"/> before the weekly reset; else null.</summary>
        public static string WeeklyLine(IList<TodayRow> rows, DateTime nowUtc)
        {
            if (Tips.WeeklyOpen(rows).Count == 0 || !Tips.WeeklyWindow(nowUtc)) return null;
            var counted = rows.Where(r => r.Task.Period == "Weekly" && r.Status != TaskStatus.NotNeeded && !r.Untracked).ToList();
            return Loc.F("today.strip.weekly", counted.Count(r => r.Status == TaskStatus.Done), counted.Count, Text.Until((Time.NextWeeklyReset(nowUtc) - nowUtc).TotalMilliseconds));
        }
    }
}
