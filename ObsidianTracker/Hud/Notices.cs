// Today tab notices and button handlers, on-screen notices, convergence tracking and the vendor and farm lines.
// Part of the module class.
using System;
using System.Collections.Generic;
using System.Linq;
using Blish_HUD;
using LLLA.Core;
using LLLA.UI;

namespace LLLA
{
    public partial class LLLAModule
    {
        private static readonly Logger Logger = Logger.GetLogger(typeof(LLLAModule));
        // The History tab's "Latest farm session" window; made on first open.
        private FarmWindow _farmWin;
        // The Provisioner line's "Efficient trading" window; made on first open.
        private ProvisionerWindow _shopWin;
        // Today tab notices: the rules from the set's tips.json and the facts of the shown model (null while saved data is shown).
        private List<Tip> _tips = new List<Tip>();
        private TipFacts _modelFacts;
        // The set ids, comma-joined, whose tips are in _tips.
        private string _tipSets;

        /// <summary>Once a second: the Today tab notices from the model's facts plus the reset clock and the reminders switch.</summary>
        private void TickTips(DateTime now)
        {
            _timegates?.Tick();
            _options?.Tick();
            if (_modelFacts == null || _model == null) return;
            if (!_showTips.Value) { _today.SetTips(new List<Tip>()); return; }
            var f = _modelFacts.Copy();
            Tips.AddResets(f, _tasks, now, _weeklyNotices.Value);
            if (!_reminders.Value && _session.States.Any(s => s.Notify?.Count > 0)) f.Set("remindersOff");
            var check = Core.Today.ToTick(_tasks);
            if (check > 0) f.Set("manualTasks", ("manualCount", check.ToString()));
            var until = _session.Shared?.ExtractorUntil(now);
            if (until.HasValue) f.Set("extractorUp", ("until", Time.Local(until.Value, _model.Tz, "HH:mm")));
            _today.SetTips(Tips.Pick(_tips, f, new string[0]));
        }

        /// <summary>Once a second: the on-screen weekly notice, at most once per UTC day, only in game and with "Weekly notices" on.</summary>
        private void TickWeekly(DateTime now)
        {
            if (!_weeklyNotices.Value || _model == null || _weeklyShown.Value == Time.UtcDay(now)) return;
            if (!GameService.GameIntegration.Gw2Instance.IsInGame) return;
            var text = Tips.WeeklyNotice(_tasks, now);
            if (text == null) return;
            _weeklyShown.Value = Time.UtcDay(now);
            Notice.Show(text, 8);
        }

        /// <summary>
        /// A new live model, in game: on-screen notices for pieces that just got every part ("Ready to craft notices") and for needed
        /// materials at least the picked percent under their usual price (one notice listing them all, at most at the picked rate). Out of game nothing is
        /// marked as shown, so the next refresh in game announces it.
        /// </summary>
        private void Announcements(TrackerModel model)
        {
            if (model.Saved || !GameService.GameIntegration.Gw2Instance.IsInGame) return;
            var texts = new List<string>();
            if (_readyNotices.Value)
            {
                lock (_session.Lock)
                {
                    var changed = false;
                    foreach (var m in model.All)
                    {
                        if (m.State == null || m.Req == null) continue;
                        var before = m.State.ReadyShown.Count;
                        var fresh = Announce.NewlyReady(Views.Pieces(m), m.State.ReadyShown, m.Req.Row);
                        changed |= fresh.Count > 0 || m.State.ReadyShown.Count != before;
                        if (fresh.Count > 0) texts.Add(Announce.ReadyText(fresh, model.More.Count == 0 ? null
                            : model.All.Count(x => x.Req.Set.Id == m.Req.Set.Id) > 1 ? Words.WithWeight(Words.SetName(m.Req), m.Req) : Words.SetName(m.Req)));
                    }
                    if (changed) _session.SaveState();
                }
            }
            var now = DateTime.UtcNow;
            if (_priceDip.Value > 0 && Announce.PriceDue(_priceDipShown.Value, now, _priceDipRate.Value))
            {
                var dips = Announce.PriceDipsAll(model, _priceDip.Value);
                if (dips.Count > 0)
                {
                    texts.Add(Announce.PriceText(dips));
                    _priceDipShown.Value = Announce.PriceShown(now);
                }
            }
            foreach (var t in texts) Notice.Show(t, 8);
        }

        /// <summary>The saved progress of each of <paramref name="models"/>, each one once: two weights of a set share it.</summary>
        private List<TrackerState> StatesOf(IEnumerable<TrackerModel> models) => models.Select(m => _session.StateOf(m.Req.Set.Id)).Where(s => s != null).Distinct().ToList();

        /// <summary>The shown models that <paramref name="state"/> belongs to: several when one set is tracked in more than one weight.</summary>
        private IEnumerable<TrackerModel> ModelsOf(TrackerState state) => _model.All.Where(m => _session.StateOf(m.Req.Set.Id) == state);

        /// <summary>Done/Skip pressed: store the tick for each set of the row (Done also for the other sets with the task: <see cref="Today.TickTargets"/>) and redraw from the current model, no API call.</summary>
        private void OnTick(IList<TrackerModel> models, string taskId, string value)
        {
            if (_model == null) return;
            var states = StatesOf(Today.TickTargets(_model, models, taskId, value));
            if (states.Count == 0) return;
            lock (_session.Lock)
            {
                foreach (var state in states)
                {
                    state.SetTick(_model.Day, taskId, value);
                    foreach (var m in ModelsOf(state)) m.Ticks = state.TicksFor(_model.Day);
                }
                _session.SaveState();
            }
            _tasks = Today.Merged(_model);
            FillStripTasks();
            _todaySwap.Show(_model);
        }

        /// <summary>"Reset timegate progress" confirmed: the pace of the sets the tab shows counts from now; redraw the tab and the finish date, no API call.</summary>
        private void OnResetTimegates(IList<TrackerModel> models)
        {
            var states = StatesOf(models);
            if (_model == null || states.Count == 0) return;
            lock (_session.Lock)
            {
                var now = Time.ToUnixMs(DateTime.UtcNow);
                foreach (var state in states)
                {
                    state.TimegateSince = now;
                    // A model can hold a copy of the progress (saved read, same set in another weight).
                    foreach (var m in ModelsOf(state))
                        if (m.State != null) m.State.TimegateSince = now;
                }
                _session.SaveState();
            }
            _timegateSwap.Show(_model);
            if (!_model.Saved) _modelFacts = Tips.Facts(_model);
            _finishUtc = FinishOf(StripTrack.OnStripModels(_model, _stripCfg.Hidden.Value));
        }

        /// <summary>The strip's finish date: that of the first of <paramref name="shown"/>, or of all of them while the tabs are unified, as on the Timegate tab; null when unknown.</summary>
        private DateTime? FinishOf(IList<TrackerModel> shown)
        {
            if (shown.Count == 0) return null;
            var days = (UnifyAll && shown.Count > 1 ? Unified.Timegates(shown).Plan : Views.Timegates(shown[0])).FinishDays;
            return days.HasValue ? shown[0].NowUtc.AddDays(days.Value) : (DateTime?)null;
        }

        /// <summary>Track/Untrack pressed on a Timegate Plan row: store it for each set of the row and redraw. Only the row order and the headline change.</summary>
        private void OnTimegateLast(IList<(TrackerModel M, string Key)> sets, bool last)
        {
            if (_model == null) return;
            lock (_session.Lock)
            {
                foreach (var (set, key) in sets)
                {
                    var state = _session.StateOf(set.Req.Set.Id);
                    if (state == null) continue;
                    state.SetTimegateLast(key, last);
                    foreach (var m in ModelsOf(state))
                        if (m.State != null) m.State.TimegateLast = state.TimegateLast;   // it can hold a copy, as above
                }
                _session.SaveState();
            }
            _timegateSwap.Show(_model);
        }

        /// <summary>A new model: a convergence count that went up this week starts the 6 h Extractor clock of every set (see <see cref="SharedState.SeeConv"/>).</summary>
        private void SeeConvergences(TrackerModel model)
        {
            if (_session.Shared == null) return;
            var rows = Convergences.FromWeekly(model.Weekly);
            var now = DateTime.UtcNow;
            lock (_session.Lock)
            {
                var changed = false;
                for (var i = 0; i < rows.Length; i++)
                    if (rows[i] != null) changed |= _session.Shared.SeeConv(Convergences.All[i].Id, Convergences.Count(rows[i]), now);
                if (changed) _session.SaveState();
            }
        }

        /// <summary>Once a second: the vendor lines on Today and the farming line on History (hidden until there is a model); state read without the lock like Notify.</summary>
        private void TickConv(DateTime now)
        {
            _shopWin?.Tick(now);
            if (_model == null || _session.State == null)
            {
                _today.SetVendors(null);
                _history.SetFarm(null);
                return;
            }
            // every tracked set: each line when one of them needs what it gives, paid with what none of them needs
            _today.SetVendors(AllSets.Vendors(_model, _session.State.TradesFor(now), now));
            _history.SetFarm(FarmLine(now));
            if (_farmWin != null && _farmWin.Visible) _farmWin.Refresh(FarmSessions(now), _model);
        }

        /// <summary>Notification ON/OFF pressed: store it for each set of the row and redraw; <see cref="EventNotifier"/> reads it on the next second.</summary>
        private void OnNotify(IList<TrackerModel> models, string taskId, bool on)
        {
            var states = StatesOf(models);
            if (states.Count == 0) return;
            lock (_session.Lock)
            {
                foreach (var state in states) state.SetNotify(taskId, on);
                _session.SaveState();
            }
            if (_model != null && !_model.Saved) _todaySwap.Show(_model);
        }

        // Read on the UI thread without the lock: only the UI thread changes Notify.
        private static bool NotifyOn(TrackerState state, string taskId) => state?.Notify != null && state.Notify.Contains(taskId);
    }
}
