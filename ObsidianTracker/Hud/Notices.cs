// Today tab notices, convergence tracking, farm sessions and vendor trade lines.
// Part of the module class.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Blish_HUD;
using Blish_HUD.Content;
using Blish_HUD.Controls;
using Blish_HUD.Input;
using Blish_HUD.Modules;
using Blish_HUD.Modules.Managers;
using Blish_HUD.Settings;
using Gw2Sharp.WebApi.V2.Models;
using Microsoft.Xna.Framework;
using Newtonsoft.Json;
using LLLA.Api;
using LLLA.Core;
using LLLA.UI;
using Rectangle = Microsoft.Xna.Framework.Rectangle;

namespace LLLA
{
    public partial class LLLAModule
    {
        // The History tab's "Latest farm session" window; made on first open.
        private FarmWindow _farmWin;
        // Today tab notices: the rules from the set's tips.json and the facts of the shown model (null while saved data is shown).
        private List<Tip> _tips = new List<Tip>();
        private TipFacts _modelFacts;

        /// <summary>Once a second: the Today tab notices from the model's facts plus the reset clock and the reminders switch.</summary>
        private void TickTips(DateTime now)
        {
            _timegates?.Tick();
            if (_modelFacts == null || _model == null) return;
            if (!_showTips.Value) { _today.SetTips(new List<Tip>()); return; }
            var f = _modelFacts.Copy();
            Tips.AddResets(f, _today.Rows, now, _weeklyNotices.Value);
            if (!_reminders.Value && _session.State?.Notify != null && _session.State.Notify.Count > 0) f.Set("remindersOff");
            var check = _today.Rows.Count(r => r.Status == Core.TaskStatus.Check);
            if (check > 0) f.Set("manualTasks", ("manualCount", check.ToString()));
            var until = _session.State?.ExtractorUntil(now);
            if (until.HasValue) f.Set("extractorUp", ("until", Time.Local(until.Value, _model.Tz, "HH:mm")));
            _today.SetTips(Tips.Pick(_tips, f, new string[0]));
        }

        /// <summary>Once a second: the on-screen weekly notice, at most once per UTC day, only in game and with "Weekly notices" on.</summary>
        private void TickWeekly(DateTime now)
        {
            if (!_weeklyNotices.Value || _model == null || _weeklyShown.Value == Time.UtcDay(now)) return;
            if (!GameService.GameIntegration.Gw2Instance.IsInGame) return;
            var text = Tips.WeeklyNotice(_today.Rows, now);
            if (text == null) return;
            _weeklyShown.Value = Time.UtcDay(now);
            ScreenNotification.ShowNotification(text, ScreenNotification.NotificationType.Info, null, 8);
        }

        /// <summary>Done/Skip pressed: store the tick and redraw from the current model, no API call.</summary>
        private void OnTick(string taskId, string value)
        {
            if (_model == null) return;
            lock (_session.Lock)
            {
                _session.State.SetTick(_model.Day, taskId, value);
                _model.Ticks = _session.State.TicksFor(_model.Day);
                _session.SaveState();
            }
            _today.Show(_model, Today.Rows(_model));
        }

        /// <summary>"Reset timegate progress" confirmed: the current set's pace counts from now; redraw the tab and the finish date, no API call.</summary>
        private void OnResetTimegates()
        {
            if (_model == null || _session.State == null) return;
            lock (_session.Lock)
            {
                _session.State.TimegateSince = Time.ToUnixMs(DateTime.UtcNow);
                if (_model.State != null) _model.State.TimegateSince = _session.State.TimegateSince;
                _session.SaveState();
            }
            _timegates.Show(_model);
            if (!_model.Saved) _modelFacts = Tips.Facts(_model);
            var days = Views.Timegates(_model).BottleneckDays;
            _finishUtc = days.HasValue ? _model.NowUtc.AddDays(days.Value) : (DateTime?)null;
        }

        /// <summary>A new model: a convergence count that went up this week starts the 6 h Extractor clock (see <see cref="TrackerState.SeeConv"/>).</summary>
        private void SeeConvergences(TrackerModel model)
        {
            if (_session.State == null) return;
            var rows = Convergences.FromWeekly(model.Weekly);
            var now = DateTime.UtcNow;
            lock (_session.Lock)
            {
                var changed = false;
                for (var i = 0; i < rows.Length; i++)
                    if (rows[i] != null) changed |= _session.State.SeeConv(Convergences.All[i].Id, Convergences.Count(rows[i]), now);
                if (changed) _session.SaveState();
            }
        }

        /// <summary>Once a second: the vendor lines on Today and the farming line on History (hidden until there is a model); state read without the lock like Notify.</summary>
        private void TickConv(DateTime now)
        {
            if (_model == null || _session.State == null)
            {
                _today.SetVendors(null);
                _history.SetFarm(null);
                return;
            }
            var traded = _session.State.TradesFor(now);
            var vendors = new List<VendorLine>();
            // Provisioner Tokens only for sets that need them (Obsidian, Envoy); every set needs Mystic Clovers.
            if (_model.Req.Materials.Any(m => m.Key == "tokens"))
                vendors.Add(Provisioner.Vendor(_model.Acc.Wallet.Get(Provisioner.Currency), _model.Acc.Items, traded));
            vendors.Add(Clovers.Vendor(_model.Acc, traded, now));
            _today.SetVendors(vendors);
            _history.SetFarm(FarmLine(now));
            if (_farmWin != null && _farmWin.Visible) _farmWin.Refresh(FarmSessions(now), _model);
        }

        /// <summary>The farm window's sessions, newest first: the running one measured now (Live), then the finished ones.</summary>
        private List<(FarmRun Run, bool Live)> FarmSessions(DateTime now)
        {
            var farm = _session.State.Farm;
            var list = new List<(FarmRun Run, bool Live)>();
            if (farm.Running) list.Add((farm.Measure(_model.Mats, _model.Acc.Wallet.Get(1), now), true));
            list.AddRange(Enumerable.Reverse(farm.Runs).Select(r => (r, false)));
            return list;
        }

        /// <summary>"Latest farm session" pressed on History: opens the window on the newest session (once there is a model).</summary>
        private void ShowLatestFarm()
        {
            if (_model == null || _session.State == null) return;
            if (_farmWin == null) _farmWin = new FarmWindow();
            _farmWin.Show(FarmSessions(DateTime.UtcNow), _model);
        }

        /// <summary>The farming session line: running gains and gold per hour, else a note pointing to "Latest farm session"; Start / Stop button.</summary>
        private VendorLine FarmLine(DateTime now)
        {
            var farm = _session.State.Farm;
            var copper = _model.Acc.Wallet.Get(1);
            var last = farm.Runs.LastOrDefault();
            return new VendorLine
            {
                Text = farm.Running ? "Farming " + farm.Measure(_model.Mats, copper, now).Summary()
                     : last != null ? "The farming session only lists armor related materials, and can be seen on \"Latest farm session\"."
                     : "Farming session: press Start, farm, then Stop to see what it gave.",
                Tip = "Gains since Start as the API shows them (it lags a few minutes), unopened containers counted. "
                    + "Value: wallet gold change plus the materials gained at buy-order prices.",
                Button = farm.Running ? "Stop farming" : "Start farming",
                ButtonTip = farm.Running ? "End the session and keep its summary." : "Start a session from the counts of the last refresh.",
                Keys = new[] { VendorLine.FarmKey },
            };
        }

        /// <summary>A vendor line's "Traded" / "Bought" pressed: count one trade under its keys and redraw. The farming button toggles the session.</summary>
        private void OnTrade(string[] keys)
        {
            var now = DateTime.UtcNow;
            lock (_session.Lock)
            {
                if (keys.Length == 1 && keys[0] == VendorLine.FarmKey)
                {
                    if (_model != null)
                    {
                        if (_session.State.Farm.Running) _session.State.Farm.End(_model.Mats, _model.Acc.Wallet.Get(1), now);
                        else _session.State.Farm.Begin(_model.Mats, _model.Acc.Wallet.Get(1), now);
                    }
                }
                else _session.State.Trade(keys, now);
                _session.SaveState();
            }
            TickConv(now);
        }

        /// <summary>Notification ON/OFF pressed: store it and redraw; <see cref="EventNotifier"/> reads it on the next second.</summary>
        private void OnNotify(string taskId, bool on)
        {
            lock (_session.Lock)
            {
                _session.State.SetNotify(taskId, on);
                _session.SaveState();
            }
            if (_model != null && !_model.Saved) _today.Show(_model, Today.Rows(_model));
        }

        // Read on the UI thread without the lock: only the UI thread changes Notify.
        private bool NotifyOn(string taskId) => _session.State?.Notify != null && _session.State.Notify.Contains(taskId);
    }
}
