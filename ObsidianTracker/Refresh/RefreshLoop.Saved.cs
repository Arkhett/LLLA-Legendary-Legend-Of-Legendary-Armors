// Refresh loop: saves the last good read and shows it at start.
using System;
using System.Collections.Generic;
using System.Linq;
using Blish_HUD;
using LLLA.Api;
using LLLA.Core;
using Newtonsoft.Json;

namespace LLLA.Refresh
{
    internal sealed partial class RefreshLoop
    {
        /// <summary>Worker thread, after a good read: keep it for the next start or switch. A failed write only costs that.</summary>
        private void SaveRead(IList<Req> reqs, AccountSnapshot snap)
        {
            var req = reqs[0];
            try
            {
                var saved = new SavedAccount { Set = req.Set.Id, Weight = req.Weight, DataUtc = snap.DataUtc, Account = snap.Account, Catalog = snap.Catalog, Plan = snap.Plans[0],
                    More = reqs.Zip(snap.Plans, (r, p) => new SavedPlan { Set = r.Set.Id, Row = r.Row, Plan = p }).Skip(1).ToList() };
                SafeFile.WriteAtomic(_session.SavedPath(req.Set.Id, req.Weight), saved.ToJson());
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "Could not save the account read.");
            }
        }

        /// <summary>
        /// With no model yet: builds one from the saved read and hands it over, so the tabs fill at once while the API is
        /// read again. It is built on a copy of the progress, so saved numbers never reach the history or the since-reset
        /// baseline; the live model replaces it when the read ends.
        /// </summary>
        public void ShowSaved()
        {
            var req = _session.Req;
            if (req == null || _hasModel()) return;
            try
            {
                var path = _session.SavedPath(_session.Id, req.Weight);
                if (!System.IO.File.Exists(path)) return;
                var saved = SavedAccount.FromJson(System.IO.File.ReadAllText(path), _session.Id, req.Weight);
                if (saved == null) return;
                TrackerModel model;
                lock (_session.Lock)
                {
                    var copies = new Dictionary<string, TrackerState>();
                    var shared = (_session.Shared ?? new SharedState()).Copy();   // one copy for all sets: they share it as the real ones do
                    TrackerState CopyOf(string id)
                    {
                        if (!copies.TryGetValue(id, out var copy))
                        {
                            copies[id] = copy = JsonConvert.DeserializeObject<TrackerState>(JsonConvert.SerializeObject(_session.StateOf(id), Req.JsonSettings), Req.JsonSettings);
                            copy.Shared = shared;
                        }
                        return copy;
                    }
                    model = Tracker.BuildAll(saved.For(req, _session.More), saved.Account, saved.Catalog, CopyOf, DateTime.UtcNow, TimeZoneInfo.Local, _firstPiece(), _omitted);
                }
                foreach (var m in model.All) m.Saved = true;
                PendingTimes = new AccountSnapshot { DataUtc = saved.DataUtc };
                PendingModel = model;
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "Could not show the saved account read.");
            }
        }
    }
}
