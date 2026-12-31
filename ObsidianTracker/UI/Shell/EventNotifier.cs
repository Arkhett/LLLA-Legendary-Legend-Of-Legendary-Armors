// On-screen notices for timed Today tasks.
// Driven once a second by the module's Update.
using System;
using System.Collections.Generic;
using Blish_HUD;
using LLLA.Core;

namespace LLLA.UI
{
    /// <summary>
    /// On-screen notices for Today tasks with Notification ON: one 5 minutes before each start, one when it starts.
    /// Runs once a second from the module's Update, whether the window is open or not; each notice is shown once.
    /// </summary>
    internal sealed class EventNotifier
    {
        private static readonly TimeSpan Ahead = TimeSpan.FromMinutes(5);
        private static readonly TimeSpan StartGrace = TimeSpan.FromMinutes(1);
        private const int ShowSeconds = 6;

        // "task|run|start time|kind" of notices already shown (or due while not in game).
        private readonly HashSet<string> _shown = new HashSet<string>();

        /// <summary>
        /// Shows the notices due at <paramref name="nowUtc"/> for the runs of the tasks whose id <paramref name="isOn"/> accepts; the tasks and runs
        /// come from <see cref="Today.Reminders"/>, so nothing already done reminds.
        /// </summary>
        public void Tick(IEnumerable<(TodayTask Task, List<Run> Runs)> tasks, Func<string, bool> isOn, DateTime nowUtc)
        {
            if (_shown.Count > 1000) _shown.Clear();
            foreach (var (t, runs) in tasks)
            {
                if (!isOn(t.Id)) continue;
                foreach (var r in runs)
                {
                    var name = ItemUi.Short(t.Task + (r.Name != "" && r.Name != t.Task ? " - " + r.Name : ""));
                    if (nowUtc - r.LastStartUtc < StartGrace)
                        Show(t.Id + "|" + r.Name + "|" + r.LastStartUtc.Ticks + "|now", Loc.F("notice.starting", name));
                    var left = r.NextStartUtc - nowUtc;
                    if (left > TimeSpan.Zero && left <= Ahead)
                        Show(t.Id + "|" + r.Name + "|" + r.NextStartUtc.Ticks + "|soon", Loc.F("notice.soon", name, (int)Math.Ceiling(left.TotalMinutes)));
                }
            }
        }

        private void Show(string key, string text)
        {
            if (!_shown.Add(key)) return;
            // Only while playing; a notice due on the character select or loading screen is dropped, not queued.
            if (!GameService.GameIntegration.Gw2Instance.IsInGame) return;
            Notice.Show(text, ShowSeconds);
        }
    }
}
