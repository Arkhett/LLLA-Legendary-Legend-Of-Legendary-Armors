// The Today tab's rows: statuses read from the account, timed runs and the HUD strip text.
using System;
using System.Collections.Generic;
using System.Linq;

namespace LLLA.Core
{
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

        /// <summary>Every label a Today row's status badge can show (<see cref="TodayRow.StatusLabel"/>), for sizing the status column.</summary>
        public static IEnumerable<string> Labels() =>
            new[] { TaskStatus.Pending, TaskStatus.Done, TaskStatus.NotNeeded, TaskStatus.Check }.Select(Label).Concat(new[] { Loc.T("status.badge.untracked") });

        /// <summary>All rows in data order, then those of <see cref="DailySteps"/>; sort with <see cref="Sorted"/> for display.</summary>
        public static List<TodayRow> Rows(TrackerModel M) =>
            M.Req.Today.Where(t => (M.ShowSuffused || !IsSuffused(t)) && Needed(M, t)).Concat(DailySteps.Tasks(M)).Select(t => Row(M, t)).ToList();

        /// <summary>
        /// The tasks of every tracked set for the reminders outside the tab: the rows of <paramref name="first"/>, then the ones only
        /// the sets after it (<see cref="TrackerModel.More"/>) have. A task several have (same id) is one row with the status of the set
        /// that needs it most. Empty without a model and while a saved read is shown.
        /// </summary>
        public static List<TodayRow> Merged(TrackerModel first) => MergedOf(first == null ? new List<TrackerModel>() : first.All.ToList());

        /// <summary>
        /// The Today menu badge: the open tasks of every tracked set (<see cref="Merged"/>, each shared task once), counted like the
        /// pills (<see cref="OpenIn"/>), and how many of those are on right now. Not only the set the tab shows.
        /// </summary>
        public static (int Pending, int Now) Badge(TrackerModel first, DateTime nowUtc)
        {
            var pending = Merged(first).Where(r => (r.Status == TaskStatus.Pending || r.Status == TaskStatus.Check) && !r.Untracked && Counts(r)).ToList();
            return (pending.Count, pending.Count(r => Look.TimingOf(Runs(r.Task, nowUtc)) == Timing.Now));
        }

        /// <summary>
        /// The sets a Today tick of <paramref name="taskId"/> pressed on the row of <paramref name="models"/> is stored for. Done and its undo
        /// also go to every other tracked set (<see cref="TrackerModel.All"/> of <paramref name="first"/>) with the same task, since a task done is
        /// done for the account: Done to those that have not untracked it, the undo to those that have it done. Untrack and track stay with the row's sets.
        /// </summary>
        public static List<TrackerModel> TickTargets(TrackerModel first, IList<TrackerModel> models, string taskId, string value)
        {
            string TickOf(TrackerModel m) => m.Ticks != null && m.Ticks.TryGetValue(taskId, out var t) ? t : null;
            var done = value == TrackerState.TickDone;
            var undo = value == null && models.Any(m => TickOf(m) == TrackerState.TickDone);
            var targets = models.ToList();
            if (first == null || !(done || undo)) return targets;
            foreach (var m in first.All)
                if (!targets.Contains(m) && m.Req.Today.Any(t => t.Id == taskId)
                    && (done ? TickOf(m) != TrackerState.TickSkip : TickOf(m) == TrackerState.TickDone))
                    targets.Add(m);
            return targets;
        }

        /// <summary>The same for some of the tracked sets, in list order.</summary>
        public static List<TodayRow> MergedOf(IList<TrackerModel> models)
        {
            if (models.Count == 0 || models[0].Saved) return new List<TodayRow>();
            return models.Count == 1 ? Rows(models[0]) : models.SelectMany(Rows).GroupBy(r => r.Task.Id).Select(g => g.OrderBy(r => (int)r.Status).First()).ToList();
        }

        /// <summary>Tasks still to do on a map (Mumble map id), in list order; repeatable tasks are never "still to do" (<see cref="HasLimit"/>).</summary>
        public static List<TodayTask> PendingOn(IEnumerable<TodayRow> rows, int mapId) =>
            rows.Where(r => r.Status == TaskStatus.Pending && HasLimit(r) && r.Task.IsOn(mapId)).Select(r => r.Task).ToList();

        /// <summary>The tracked sets (<see cref="TrackerModel.All"/> of <paramref name="first"/>, in list order, each once) that have one of <paramref name="tasks"/>.</summary>
        public static List<SetDef> SetsWith(TrackerModel first, IEnumerable<TodayTask> tasks)
        {
            var ids = new HashSet<string>(tasks.Select(t => t.Id));
            return first == null ? new List<SetDef>() : first.All.Where(m => m.Req.Today.Any(t => ids.Contains(t.Id))).Select(m => m.Req.Set).GroupBy(d => d.Id).Select(g => g.First()).ToList();
        }

        /// <summary>Whether a task can be finished for its period: every one but the repeatable tasks, which have no limit.</summary>
        public static bool HasLimit(TodayRow r) => r.Task.Period != "Repeatable";

        /// <summary>
        /// Open rows of one period, for the Today pills, counted like the strip's <see cref="WeeklyLine"/>: still to do or waiting
        /// for a tick by hand, not untracked, with a limit.
        /// </summary>
        public static int OpenIn(IEnumerable<TodayRow> rows, string period) =>
            rows.Count(r => r.Task.Period == period && (r.Status == TaskStatus.Pending || r.Status == TaskStatus.Check) && !r.Untracked && Counts(r));

        /// <summary>
        /// Whether a period has a row the counts keep (<see cref="Counts"/>), not "not needed": without one its Today pill is hidden,
        /// as "all done" would name tasks the set does not have.
        /// </summary>
        public static bool HasIn(IEnumerable<TodayRow> rows, string period) =>
            rows.Any(r => r.Task.Period == period && r.Status != TaskStatus.NotNeeded && Counts(r));

        /// <summary>How many rows wait for a tick by hand (the "manualTasks" notice); repeatable tasks never do.</summary>
        public static int ToTick(IEnumerable<TodayRow> rows) => rows.Count(r => r.Status == TaskStatus.Check && HasLimit(r));

        /// <summary>Whether a tracked piece uses what the task gives (<see cref="TrackerModel.Shows"/>); a task that feeds no material always counts.</summary>
        public static bool Needed(TrackerModel M, TodayTask t) => Needed(M.Req, t, M.Shows);

        /// <summary>The same with the materials shown given by <paramref name="shows"/>.</summary>
        public static bool Needed(Req req, TodayTask t, Func<string, bool> shows)
        {
            if (t.Auto?.Type == "gifts") return req.MapGifts.Any(q => shows(q.Key));
            return string.IsNullOrEmpty(t.Mat) || shows(t.Mat) || (t.Also != null && t.Also.Any(shows));
        }

        /// <summary>Whether a task of the pieces not in <paramref name="omitted"/> shows ranked league pips, which needs the optional pvp permission.</summary>
        public static bool ReadsPvp(Req req, ICollection<string> omitted)
        {
            if (req == null || !req.ReadsPvp) return false;
            var unwanted = Tracker.Unwanted(req, omitted);
            return req.Today.Any(t => t.Auto?.Type == "league" && Needed(req, t, k => !unwanted.Contains(k)));
        }

        /// <summary>The tier 2 rows (Runestone, Tincture), hidden when the Suffused setting is off.</summary>
        public static bool IsSuffused(TodayTask t) => t.Auto?.Type == "runestone" || t.Auto?.Type == "tincture";

        /// <summary>Whether a row counts in the open and done counts (HUD strip, menu badge): not the optional daily steps, not repeatable tasks, which have no limit.</summary>
        public static bool Counts(TodayRow r) => !DailySteps.Is(r.Task) && HasLimit(r);

        /// <summary>Rows of one period ("Daily" / "Weekly" / "Repeatable" / those of <see cref="DailySteps"/>), open tasks first.</summary>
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
                foreach (var w in M.Weekly.Where(w => Matches(w, a))) row.Subs.Add(new SubRow { Title = Convergences.Title(w), Progress = w.Progress, Done = w.Done });
            row.Subs = row.Subs.OrderBy(s => s.Done ? 1 : 0).ToList();
            return row;
        }

        /// <summary>True when the category of weekly achievement <paramref name="w"/> contains a match text of <paramref name="a"/>.</summary>
        private static bool Matches(AchRow w, TaskAuto a) => a.Match.Any(s => Text.Lower(w.Category).Contains(s));

        /// <summary>The detail of a task whose chest is claimed but whose pick has not shown up.</summary>
        public static string NotPicked(TaskAuto a) => Loc.F("taskstatus.notPicked", Names.Of(a?.Pick) ?? Loc.T("taskstatus.notPicked.item"));

        /// <summary>Whether the tracked pieces need nothing more the task gives: no material (<see cref="TodayTask.Also"/> too) and no collection (<see cref="TodayTask.Collections"/>).</summary>
        private static bool GoalReached(TrackerModel M, TodayTask t, MaterialRow m) =>
            m.Left <= 0
            && !(t.Also ?? new List<string>()).Any(k => M.ByKey.Get(k)?.Left > 0)
            && !(t.Collections != null && Views.Collections(M).Any(c => !c.Done && c.Collection.Slot == t.Collections));

        /// <summary>Order: manual tick, daily steps (done or open), tier 2 rows, nothing left to craft, goal reached, then what the API shows for the task type.</summary>
        public static (TaskStatus, string) StatusOf(TrackerModel M, TodayTask t, MaterialRow m)
        {
            var a = t.Auto ?? new TaskAuto();
            var manual = M.Ticks.Get(t.Id);
            if (!string.IsNullOrEmpty(manual)) return manual == TrackerState.TickDone ? (TaskStatus.Done, Loc.T("taskstatus.marked")) : (TaskStatus.NotNeeded, "");
            if (t is StepTask step) return step.Done ? (TaskStatus.Done, "") : (TaskStatus.Pending, step.Progress);
            if (a.Type == "runestone") return Suffused.RunestoneStatus(M.T2);
            if (a.Type == "tincture") return Suffused.TinctureStatus(M.T2);
            if (M.NothingToCraft) return (TaskStatus.NotNeeded, Loc.T("taskstatus.nothing"));
            if (m != null && t.Period == "Daily" && t.Id != "d_conv" && GoalReached(M, t, m)) return (TaskStatus.NotNeeded, Loc.T("taskstatus.goal"));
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
            if (a.Type == "raid")
            {
                if (M.Acc.Raids == null) return (TaskStatus.Check, Loc.T("taskstatus.noData"));
                return M.Acc.Raids.Contains(a.Raid) ? (TaskStatus.Done, Loc.T("taskstatus.killed")) : (TaskStatus.Pending, "");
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

        /// <summary>
        /// The timed tasks of one set for the on-screen event reminders, each with its runs at <paramref name="nowUtc"/>. With a live model of
        /// today only the rows still open (to do or to tick by hand) remind, and a run named after a convergence whose weekly is full is left out
        /// (<see cref="Convergences.WeeklyDone"/>). Without a model every task of <paramref name="req"/> does; with a saved or stale model (day before
        /// the reset) every task the tracked pieces need, since its statuses are not today's.
        /// </summary>
        public static List<(TodayTask Task, List<Run> Runs)> Reminders(TrackerModel M, Req req, DateTime nowUtc)
        {
            bool Timed(TodayTask t) => t.Schedule != null && t.Schedule.Count > 0;
            if (M == null) return (req?.Today ?? new List<TodayTask>()).Where(Timed).Select(t => (t, Runs(t, nowUtc))).ToList();
            if (M.Saved || M.Day != Time.UtcDay(nowUtc))
                return M.Req.Today.Where(t => Needed(M, t)).Concat(DailySteps.Tasks(M)).Where(Timed).Select(t => (t, Runs(t, nowUtc))).ToList();
            return Rows(M).Where(r => Timed(r.Task) && !r.Untracked && (r.Status == TaskStatus.Pending || r.Status == TaskStatus.Check))
                .Select(r => (r.Task, Runs(r.Task, nowUtc).Where(run => !(r.Task.Auto?.Type == "weekly" && Convergences.WeeklyDone(M.Weekly, run.Name))).ToList()))
                .Where(x => x.Item2.Count > 0).ToList();
        }

        /// <summary>The pending timed task to do next: one running now first, else the soonest start; null when none is left.</summary>
        public static (TodayTask Task, Run Run)? NextTimed(IEnumerable<TodayRow> rows, DateTime nowUtc)
        {
            var list = NextTimedList(rows, nowUtc, 1);
            return list.Count == 0 ? ((TodayTask, Run)?)null : list[0];
        }

        /// <summary>Up to <paramref name="count"/> pending timed tasks, each once at its soonest run: running now first, then by start. Repeatable tasks are left out: they never get done.</summary>
        public static List<(TodayTask Task, Run Run)> NextTimedList(IEnumerable<TodayRow> rows, DateTime nowUtc, int count) =>
            rows.Where(r => r.Status == TaskStatus.Pending && HasLimit(r))
                .Select(r => (r.Task, Run: Runs(r.Task, nowUtc).OrderBy(x => x.IsNow ? 0 : 1).ThenBy(x => x.MinutesToNext).FirstOrDefault()))
                .Where(x => x.Run != null)
                .OrderBy(x => x.Run.IsNow ? 0 : 1).ThenBy(x => x.Run.MinutesToNext)
                .Take(count).ToList();

        /// <summary>
        /// The HUD strip's lines: up to <paramref name="count"/> next timed tasks, then (unless <paramref name="today"/> is false)
        /// today's done count (without the optional <see cref="DailySteps"/>; no line when none counts) and the timegate finish date; with <paramref name="weekly"/>, the weekly line while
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
            var counted = rows.Where(r => r.Status != TaskStatus.NotNeeded && Counts(r)).ToList();
            // no task to count (nothing picked, or no task needed): no "0/0" line
            if (counted.Count == 0) return string.Join("\n", lines);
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
