// Farm sessions, vendor trade lines, and the export and import of saved data.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Blish_HUD;
using LLLA.Core;
using LLLA.UI;

namespace LLLA
{
    public partial class LLLAModule
    {
        /// <summary>The farm window's sessions, newest first: the running one measured now (Live), then the finished ones.</summary>
        private List<(FarmRun Run, bool Live)> FarmSessions(DateTime now)
        {
            var farm = _session.State.Farm;
            var list = new List<(FarmRun Run, bool Live)>();
            if (farm.Running) list.Add((farm.Measure(AllSets.FarmRows(_model), _model.Acc.Wallet.Get(1), now, farm.Spent(_model)), true));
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
                Text = farm.Running ? Loc.F("farm.line.running", farm.Measure(AllSets.FarmRows(_model), copper, now, farm.Spent(_model)).Summary())
                     : last != null ? Loc.T("farm.line.last")
                     : Loc.T("farm.line.none"),
                Tip = Loc.T("farm.line.tip"),
                Button = farm.Running ? Loc.T("farm.stop") : Loc.T("history.farm"),
                ButtonTip = farm.Running ? Loc.T("farm.stop.tip") : Loc.T("farm.start.tip"),
                Keys = new[] { VendorLine.FarmKey },
            };
        }

        /// <summary>The purchases marked done in the "Efficient trading" window since their reset.</summary>
        private List<ProvisionerShop.DoneDeal> DoneDeals() => _session.State?.DealsFor(DateTime.UtcNow) ?? new List<ProvisionerShop.DoneDeal>();

        /// <summary>"Done" or "Undo" pressed on a purchase of the "Efficient trading" window: save the mark until its reset.</summary>
        private void OnDealDone(bool weekly, ProvisionerShop.Deal deal, bool done)
        {
            lock (_session.Lock)
            {
                if (_session.State == null) return;
                _session.State.MarkDeal(weekly, deal, done, DateTime.UtcNow);
                _session.SaveState();
            }
        }

        private TrackerModel _spareFor;
        private IDictionary<int, long> _spareItems;

        /// <summary>
        /// The items no tracked set needs, as the Today vendor lines spend them; one copy per account read, so the trading
        /// window sees a new read by reference. With the time of the data, which says if a done purchase's units still show.
        /// </summary>
        private (IDictionary<int, long> Items, DateTime Utc) SpareItems()
        {
            var m = _model;
            if (m == null) return (null, _dataUtc);
            if (!ReferenceEquals(m, _spareFor)) { _spareItems = AllSets.Spare(m).Items; _spareFor = m; }
            return (_spareItems, _dataUtc);
        }

        /// <summary>
        /// A vendor line's "Bought" pressed: count one trade under its keys and redraw. The farming button toggles the
        /// session, only on a recent live read: old counts would make the gains wrong. "Efficient trading" only opens its window.
        /// </summary>
        private void OnTrade(string[] keys)
        {
            if (keys.Length == 1 && keys[0] == VendorLine.ShopKey)
            {
                if (_shopWin == null) _shopWin = new ProvisionerWindow(() => Api.ProvisionerReader.ReadAsync(Gw2ApiManager.Gw2ApiClient), DoneDeals, OnDealDone, ShowTokensGuide, SpareItems,
                    () => _loop.Start(true), () => _loop.Running || _loop.PendingModel != null);
                _shopWin.Show();
                return;
            }
            var now = DateTime.UtcNow;
            var toggle = keys.Length == 1 && keys[0] == VendorLine.FarmKey;
            if (toggle && (_model == null || !FarmLog.CanToggle(_model.Saved, _dataUtc, now)))
            {
                Notice.ShowNow(Loc.T("farm.wait"));
                return;
            }
            lock (_session.Lock)
            {
                if (toggle)
                {
                    if (_session.State.Farm.Running) _session.State.Farm.End(AllSets.FarmRows(_model), _model.Acc.Wallet.Get(1), now, _session.State.Farm.Spent(_model));
                    else _session.State.Farm.Begin(_model, _model.Acc.Wallet.Get(1), now);
                }
                else _session.State.Trade(keys, now);
                _session.SaveState();
            }
            TickConv(now);
        }

        /// <summary>Settings tab "Export data": saves the progress, then writes every armor's progress to one dated backup file; returns the line to show.</summary>
        private string ExportData()
        {
            try
            {
                lock (_session.Lock)
                {
                    if (_session.State != null) _session.SaveState();
                    var skipped = new List<string>();
                    var (path, sets) = Backup.Export(_session.Dir, DateTime.UtcNow, Backup.ExportPrefix, skipped);
                    var line = path == null ? Loc.T("options.export.none") : Loc.F("options.export.done", sets.Count, path);
                    if (skipped.Count == 0) return line;
                    // a set whose state.json does not read is not in the file: say which, so the success line does not hide it
                    Logger.Warn("Export left out the unreadable progress of: " + string.Join(", ", skipped) + ".");
                    return line + " " + Loc.F("options.export.skipped", string.Join(", ", skipped.Select(id => Backup.Name(id, SetLabel))));
                }
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "Could not export the progress.");
                return Loc.T("options.export.failed");
            }
        }

        /// <summary>The name of a set in the Export data and Import data lines; its id when the module has no such set.</summary>
        private string SetLabel(string id) => _session.Sets.FirstOrDefault(d => d.Id == id)?.Label ?? id;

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
            var skipped = new List<string>();
            try
            {
                lock (_session.Lock)
                {
                    if (_session.State != null) _session.SaveState();
                    restored = Backup.Restore(_session.Dir, latest, _session.Sets.Select(d => d.Id).ToList(), DateTime.UtcNow, skipped);
                    _session.Reload();
                }
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "Could not import the progress from " + latest + ".");
                return Loc.F("options.import.failed", Path.GetFileName(latest));
            }
            string Labels(IEnumerable<string> ids) => string.Join(", ", ids.Select(id => Backup.Name(id, SetLabel)));
            Rebuild(false, true);
            var line = Loc.F("options.import.done", Labels(restored), Path.GetFileName(latest));
            if (skipped.Count == 0) return line;
            // the "before import" copy lacks a set whose state.json does not read: say which, as Export data does
            Logger.Warn("The copy before the import left out the unreadable progress of: " + string.Join(", ", skipped) + ".");
            return line + " " + Loc.F("options.export.skipped", Labels(skipped));
        }
    }
}
