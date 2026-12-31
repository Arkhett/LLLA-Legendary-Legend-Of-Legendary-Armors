// The sets being tracked: their data, their saved progress, the records they share and where all of it lives on disk.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Blish_HUD;
using LLLA.Core;

namespace LLLA.Sets
{
    /// <summary>
    /// The tracked sets and their state: the data of the first (<see cref="Req"/>) and of the others (<see cref="More"/>), the progress files and the
    /// lock that guards them. Refreshes read it on a worker thread; the UI thread switches it.
    /// </summary>
    internal sealed class SetSession
    {
        private static readonly Logger Logger = Logger.GetLogger(typeof(SetSession));

        /// <summary>Every set with data in the module, in menu order.</summary>
        public List<SetDef> Sets = new List<SetDef>();
        /// <summary>The module's save folder; each set has a subfolder.</summary>
        public string Dir;

        private volatile string _id = SetData.SetOrder[0];
        /// <summary>The first tracked set (a folder under Data/); written on the UI thread, read by the loaders and refreshes.</summary>
        public string Id => _id;

        private volatile Req _req;
        /// <summary>The first set's data in the picked weight; null when that weight has no data yet. Set on the UI thread, read by refreshes.</summary>
        public Req Req => _req;

        private volatile IReadOnlyList<Req> _more = new Req[0];
        /// <summary>"Farm more than one legendary set": the data of the sets after the first, in list order; empty with one set. Set on the UI thread, read by refreshes.</summary>
        public IReadOnlyList<Req> More => _more;

        // Saved progress per tracked set id. Replaced, never changed: the UI thread reads it without the lock.
        private volatile Dictionary<string, TrackerState> _states = new Dictionary<string, TrackerState>();
        /// <summary>The progress of the first set; its content is guarded by <see cref="Lock"/>.</summary>
        public TrackerState State => StateOf(_id);
        /// <summary>The progress of a tracked set, shared by its weights; null when the set is not tracked. Its content is guarded by <see cref="Lock"/>.</summary>
        public TrackerState StateOf(string set) => _states.TryGetValue(set, out var s) ? s : null;
        /// <summary>The progress of every tracked set, once each.</summary>
        public IEnumerable<TrackerState> States => _states.Values;

        // Blish's blocked-saving notice was shown.
        private bool _saveNoticeShown;

        private volatile SharedState _shared;
        /// <summary>The records every set shares (shared.json), loaded with the first tracked set; null before. Its content is guarded by <see cref="Lock"/>.</summary>
        public SharedState Shared => _shared;
        /// <summary>shared.json in the save folder.</summary>
        private string SharedFile => Path.Combine(Dir, SharedState.FileName);
        /// <summary>Guards the progress: refreshes write it on a worker thread, ticks on the UI thread.</summary>
        public readonly object Lock = new object();
        /// <summary>Bumped on every change of the tracked sets and on a reload: a refresh that started before the change drops its model.</summary>
        public int WeightGen;

        /// <summary>
        /// Tracks the set <paramref name="id"/> with the data <paramref name="req"/> (null when the picked weight has none), then
        /// <paramref name="more"/>. Saves the progress so far, keeps that of the sets still tracked and loads the others'.
        /// </summary>
        public void Track(string id, Req req, IReadOnlyList<Req> more)
        {
            lock (Lock)
            {
                SaveState();
                if (_shared == null) _shared = LoadShared();
                var states = new Dictionary<string, TrackerState>();
                foreach (var set in new[] { id }.Concat(more.Select(r => r.Set.Id)).Distinct())
                    states[set] = StateOf(set) ?? Adopted(set, LoadState(StateFileOf(set)));
                _states = states;
                _id = id;
                _req = req;
                _more = more;
                // bumped last: a refresh that sees the new number also sees the new data
                System.Threading.Interlocked.Increment(ref WeightGen);
            }
        }

        /// <summary>The text shown when the picked weight of the current set has no data in the module.</summary>
        public string MissingText(ArmorWeight w) =>
            Loc.F("settings.missing", Words.Weight(w.ToString()), SetData.LoadSet(Id).Label);

        /// <summary>State file of one set: llla/&lt;set&gt;/state.json.</summary>
        public string StateFileOf(string set)
        {
            var d = Path.Combine(Dir, set);
            Directory.CreateDirectory(d);
            return Path.Combine(d, "state.json");
        }

        /// <summary>The saved read of a set and weight: account.&lt;weight&gt;.json next to that set's state.json.</summary>
        public string SavedPath(string set, string weight) => Path.Combine(Path.GetDirectoryName(StateFileOf(set)), "account." + weight.ToLowerInvariant() + ".json");

        /// <summary>
        /// Loads the progress of every tracked set and the shared records from disk again without saving first (after "Import data"
        /// wrote new files); a refresh still running drops its result. Call under <see cref="Lock"/>.
        /// </summary>
        public void Reload()
        {
            _shared = LoadShared();
            _states = _states.Keys.ToDictionary(id => id, id => Adopted(id, LoadState(StateFileOf(id))));
            System.Threading.Interlocked.Increment(ref WeightGen);
        }

        /// <summary>
        /// Tries again to load the files that were locked before. A set's progress takes the shared records as they are now; shared.json
        /// read at last takes what was recorded meanwhile. Call under <see cref="Lock"/>.
        /// </summary>
        public void ReloadUnreadable()
        {
            if (_shared != null && _shared.Unreadable)
            {
                var again = ReadShared();
                if (!again.Unreadable)
                {
                    again.Take(_shared);
                    again.Merged.UnionWith(_shared.Merged);
                    again.Held.UnionWith(_shared.Held);
                    foreach (var s in _states.Values) s.Shared = again;
                    _shared = again;
                }
            }
            if (_states.Values.Any(s => s.Unreadable))
                _states = _states.ToDictionary(kv => kv.Key, kv => kv.Value.Unreadable ? Again(kv.Key, kv.Value) : kv.Value);
        }

        private TrackerState Again(string set, TrackerState old)
        {
            var state = LoadState(StateFileOf(set));
            return state.Unreadable ? old : Adopted(set, state);
        }

        /// <summary>
        /// The progress of <paramref name="set"/> on the shared records. A locked file is not merged: what it holds is not known yet,
        /// <see cref="ReloadUnreadable"/> merges it once it reads.
        /// </summary>
        private TrackerState Adopted(string set, TrackerState state)
        {
            if (state.Unreadable) state.Shared = _shared;
            else _shared.Adopt(set, state, IdOf(set));
            return state;
        }

        /// <summary>
        /// Reads shared.json. When there is none yet (the first start of 1.2.0), what every set folder's state.json kept of the shared
        /// records is merged in, tracked or not, so no price or amount history is lost.
        /// </summary>
        private SharedState LoadShared()
        {
            var existed = File.Exists(SharedFile);
            var shared = ReadShared();
            if (existed) return shared;
            foreach (var set in SetData.SetOrder)
            {
                var file = Path.Combine(Dir, set, "state.json");
                if (!File.Exists(file)) continue;
                var state = LoadState(file);
                if (!state.Unreadable) shared.Adopt(set, state, IdOf(set));
            }
            return shared;
        }

        /// <summary>shared.json as <see cref="StateStore.LoadShared"/> reads it, its amounts keyed by kind and id (<see cref="SharedState.Rekey"/>).</summary>
        private SharedState ReadShared()
        {
            var shared = StateStore.LoadShared(SharedFile);
            if (!shared.Unreadable) shared.Rekey(IdOfAny);
            return shared;
        }

        /// <summary>
        /// A state file as <see cref="StateStore.Load"/> reads it. A broken one goes to a .bad file and its previous save is read: that save
        /// is put back as state.json, so the next load (of a set not tracked now, or after a crash) still finds it.
        /// </summary>
        private TrackerState LoadState(string file)
        {
            var existed = File.Exists(file);
            var state = StateStore.Load(file);
            var bak = file + ".bak";
            try { if (existed && !File.Exists(file) && File.Exists(bak)) File.Copy(bak, file); }
            catch (Exception ex) { Logger.Warn(ex, "Could not put back " + Path.GetFileName(bak) + "."); }
            return state;
        }

        // Material key -> kind and id (Unified.IdOf), per set and over every set; read from the set data the first time one is asked.
        private readonly Dictionary<string, Func<string, string>> _ids = new Dictionary<string, Func<string, string>>();

        /// <summary>The material key -> kind and id of <paramref name="set"/>, over its weights; null for a key it does not have.</summary>
        private Func<string, string> IdOf(string set) => key => Ids(set, () => MaterialsOf(set))(key);

        /// <summary>The material key -> kind and id over every set; null for a key two sets give to different materials ("tickets").</summary>
        private string IdOfAny(string key) => Ids("", () => SetData.SetOrder.SelectMany(MaterialsOf))(key);

        private Func<string, string> Ids(string set, Func<IEnumerable<Material>> mats)
        {
            if (!_ids.TryGetValue(set, out var ids)) _ids[set] = ids = SharedState.IdsOf(mats());
            return ids;
        }

        private static IEnumerable<Material> MaterialsOf(string set) =>
            ((ArmorWeight[])Enum.GetValues(typeof(ArmorWeight))).Select(w => SetData.LoadReq(set, w)).Where(r => r != null).SelectMany(r => r.Materials).ToList();

        /// <summary>
        /// Saves shared.json, then the state.json of every tracked set; call under <see cref="Lock"/>. A set whose state.json still holds
        /// records only the shared store has now (<see cref="SharedState.Held"/>) is saved only after shared.json was, so they are never lost.
        /// </summary>
        public void SaveState()
        {
            var shared = _shared == null || Save(SharedFile, () => StateStore.SaveShared(SharedFile, _shared));
            foreach (var kv in _states)
                if (shared || !_shared.Held.Contains(kv.Key)) Save(StateFileOf(kv.Key), () => StateStore.Save(StateFileOf(kv.Key), kv.Value));
            if (shared) _shared?.Held.Clear();
        }

        /// <summary>Runs one save; false when it wrote nothing (the file could not be read, or the save failed).</summary>
        private bool Save(string file, Func<bool> save)
        {
            try
            {
                if (save()) return true;
                Logger.Warn("Progress not saved: " + file + " could not be read.");
            }
            catch (UnauthorizedAccessException ex)
            {
                Logger.Warn(ex, "Could not save " + Path.GetFileName(file) + ".");
                // once per session, not on every save (each read and tick)
                if (!_saveNoticeShown) Blish_HUD.Debug.Contingency.NotifyFileSaveAccessDenied(file, Loc.T("refresh.blish.saving"));
                _saveNoticeShown = true;
            }
            catch (Exception ex) { Logger.Warn(ex, "Could not save " + Path.GetFileName(file) + "."); }
            return false;
        }

        /// <summary>
        /// Moves the Obsidian progress into obsidian/state.json when that file is missing. It comes from the Obsidian Armor Tracker's folder
        /// (obsidian-tracker, next to this module's), else from this module's own state.json; that file is kept as state.pre-sets.json.
        /// True when the Obsidian Armor Tracker's progress was imported.
        /// </summary>
        public static bool ImportObsidian(string dir)
        {
            try
            {
                var target = Path.Combine(dir, "obsidian", "state.json");
                if (File.Exists(target)) return false;
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                var own = Path.Combine(dir, "state.json");
                var old = Path.Combine(Path.GetDirectoryName(dir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)), "obsidian-tracker", "state.json");
                var imported = false;
                if (File.Exists(old)) { File.Copy(old, target); imported = true; }
                else if (File.Exists(own)) File.Copy(own, target);
                if (File.Exists(own)) File.Move(own, Path.Combine(dir, "state.pre-sets.json"));
                return imported;
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "Could not import the Obsidian progress.");
                return false;
            }
        }
    }
}
