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
        private static readonly Logger Logger = Logger.GetLogger(typeof(LLLAModule));
        // The History tab's "Latest farm session" window; made on first open.
        private FarmWindow _farmWin;
        // Today tab notices: the rules from the set's tips.json and the facts of the shown model (null while saved data is shown).
        private List<Tip> _tips = new List<Tip>();
        private TipFacts _modelFacts;

        /// <summary>Once a second: the Today tab notices from the model's facts plus the reset clock and the reminders switch.</summary>
        private void TickTips(DateTime now)
        {
            _timegates?.Tick();
            _options?.Tick();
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
                    foreach (var m in new[] { model, model.Second })
                    {
                        if (m?.State == null || m.Req == null) continue;
                        var before = m.State.ReadyShown.Count;
                        var fresh = Announce.NewlyReady(Views.Pieces(m), m.State.ReadyShown, m.Req.Weight);
                        changed |= fresh.Count > 0 || m.State.ReadyShown.Count != before;
                        if (fresh.Count > 0) texts.Add(Announce.ReadyText(fresh, model.Second != null ? m.Req.Set.Label : null));
                    }
                    if (changed) _session.SaveState();
                }
            }
            var now = DateTime.UtcNow;
            if (_priceDip.Value > 0 && Announce.PriceDue(_priceDipShown.Value, now, _priceDipRate.Value))
            {
                var none = new HashSet<string>();
                var dips = Announce.PriceDips(model, _priceDip.Value, none);
                if (model.Second != null)
                    dips = dips.Concat(Announce.PriceDips(model.Second, _priceDip.Value, none).Where(d => dips.All(x => x.Mat.Key != d.Mat.Key)))
                               .OrderByDescending(d => d.Pct).ToList();
                if (dips.Count > 0)
                {
                    texts.Add(Announce.PriceText(dips));
                    _priceDipShown.Value = Announce.PriceShown(now);
                }
            }
            foreach (var t in texts) ScreenNotification.ShowNotification(t, ScreenNotification.NotificationType.Info, null, 8);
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
            // vendors spend only what the armor does not need
            var spare = Tracker.Spare(_model.Acc, _model.Mats);
            // Provisioner Tokens only for sets that need them (Obsidian, Envoy); every set needs Mystic Clovers.
            if (_model.Req.Materials.Any(m => m.Key == "tokens"))
                vendors.Add(Provisioner.Vendor(_model.Acc.Wallet.Get(Provisioner.Currency), spare.Items, traded));
            vendors.Add(Clovers.Vendor(_model.Acc, traded, now, spare));
            _today.SetVendors(vendors);
            _history.SetFarm(FarmLine(now));
            if (_farmWin != null && _farmWin.Visible) _farmWin.Refresh(FarmSessions(now), _model);
        }

        /// <summary>The farm window's sessions, newest first: the running one measured now (Live), then the finished ones.</summary>
        private List<(FarmRun Run, bool Live)> FarmSessions(DateTime now)
        {
            var farm = _session.State.Farm;
            var list = new List<(FarmRun Run, bool Live)>();
            if (farm.Running) list.Add((farm.Measure(_model.Mats, _model.Acc.Wallet.Get(1), now, farm.Spent(_model)), true));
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
                Text = farm.Running ? Loc.F("farm.line.running", farm.Measure(_model.Mats, copper, now, farm.Spent(_model)).Summary())
                     : last != null ? Loc.T("farm.line.last")
                     : Loc.T("farm.line.none"),
                Tip = Loc.T("farm.line.tip"),
                Button = farm.Running ? Loc.T("farm.stop") : Loc.T("history.farm"),
                ButtonTip = farm.Running ? Loc.T("farm.stop.tip") : Loc.T("farm.start.tip"),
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
                        if (_session.State.Farm.Running) _session.State.Farm.End(_model.Mats, _model.Acc.Wallet.Get(1), now, _session.State.Farm.Spent(_model));
                        else _session.State.Farm.Begin(_model.Mats, _model.Acc.Wallet.Get(1), now, _model.Req.Weight, _model.Crafted);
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

        /// <summary>Settings tab "Export data": saves the progress, then writes every armor's progress to one dated backup file; returns the line to show.</summary>
        private string ExportData()
        {
            try
            {
                lock (_session.Lock)
                {
                    if (_session.State != null) _session.SaveState();
                    var (path, sets) = Backup.Export(_session.Dir, DateTime.UtcNow);
                    return path == null ? Loc.T("options.export.none") : Loc.F("options.export.done", sets.Count, path);
                }
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "Could not export the progress.");
                return Loc.T("options.export.failed");
            }
        }

        /// <summary>File name of the backup "Import data" would restore (the newest export); null when there is none.</summary>
        private string ImportSource()
        {
            var latest = Backup.Latest(_session.Dir);
            return latest == null ? null : Path.GetFileName(latest);
        }

        /// <summary>
        /// Settings tab "Import data", confirmed: the newest export replaces the progress of the armors it holds (the current progress
        /// is copied to a "before import" file first), the progress is loaded again and the account read again. Returns the line to show.
        /// </summary>
        private string ImportData()
        {
            var latest = Backup.Latest(_session.Dir);
            if (latest == null) return Loc.T("options.import.none");
            List<string> restored;
            try
            {
                lock (_session.Lock)
                {
                    if (_session.State != null) _session.SaveState();
                    restored = Backup.Restore(_session.Dir, latest, _session.Sets.Select(d => d.Id).ToList(), DateTime.UtcNow);
                    _session.Reload();
                }
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "Could not import the progress from " + latest + ".");
                return Loc.F("options.import.failed", Path.GetFileName(latest));
            }
            var names = restored.Select(id => _session.Sets.FirstOrDefault(d => d.Id == id)?.Label ?? id);
            Rebuild(false, Loc.F("settings.loading", _session.Req?.Set.Label));
            return Loc.F("options.import.done", string.Join(", ", names), Path.GetFileName(latest));
        }

        // Read on the UI thread without the lock: only the UI thread changes Notify.
        private bool NotifyOn(string taskId) => _session.State?.Notify != null && _session.State.Notify.Contains(taskId);
    }
}
