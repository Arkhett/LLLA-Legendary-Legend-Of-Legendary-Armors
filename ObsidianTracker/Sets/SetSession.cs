// The armor set being tracked: its data, its saved progress and where both live on disk.
using System;
using System.Collections.Generic;
using System.IO;
using Blish_HUD;
using LLLA.Core;

namespace LLLA.Sets
{
    /// <summary>
    /// The current set and its per-set state: the picked weight's data (<see cref="Req"/>), the progress file and the
    /// lock that guards it. Refreshes read it on a worker thread; the UI thread switches it.
    /// </summary>
    internal sealed class SetSession
    {
        private static readonly Logger Logger = Logger.GetLogger(typeof(SetSession));

        /// <summary>Every set with data in the module, in menu order.</summary>
        public List<SetDef> Sets = new List<SetDef>();
        /// <summary>The module's save folder; each set has a subfolder.</summary>
        public string Dir;

        private volatile string _id = SetData.SetOrder[0];
        /// <summary>The set being tracked (a folder under Data/); written on the UI thread, read by the loaders and refreshes.</summary>
        public string Id { get => _id; set => _id = value; }

        private volatile Req _req;
        /// <summary>The picked weight's data; null when that weight has no data yet. Set on the UI thread, read by refreshes.</summary>
        public Req Req { get => _req; set => _req = value; }

        /// <summary>Path of the current set's state.json; guarded by <see cref="Lock"/>.</summary>
        public string StateFile;
        /// <summary>The progress of the current set; guarded by <see cref="Lock"/>.</summary>
        public TrackerState State;
        /// <summary>Guards <see cref="State"/>: refreshes write it on a worker thread, ticks on the UI thread.</summary>
        public readonly object Lock = new object();
        /// <summary>Bumped on every weight or set change: a refresh that started before the change drops its model.</summary>
        public int WeightGen;

        private volatile Req _secondReq;
        /// <summary>
        /// "Farm more than one legendary armor": the second armor's data (any set, or the current one in another weight); null when
        /// only one is farmed. Set on the UI thread through <see cref="SetSecond"/>, read by refreshes.
        /// </summary>
        public Req SecondReq { get => _secondReq; private set => _secondReq = value; }
        /// <summary>Path of the second armor's state.json and its progress; the current set's own when both are the same set. Guarded by <see cref="Lock"/>.</summary>
        public string SecondStateFile;
        public TrackerState SecondState;
        /// <summary>True when the second armor is the current set in another weight: both share one state.json.</summary>
        public bool SecondShared => SecondReq != null && SecondReq.Set.Id == Id;

        /// <summary>
        /// Sets the second armor (null <paramref name="req"/> = farm one armor only): saves the old second progress, loads the one of
        /// <paramref name="req"/>'s set, or shares the current set's when it is the same set. Call again after <see cref="Switch"/>.
        /// </summary>
        public void SetSecond(Req req)
        {
            lock (Lock)
            {
                System.Threading.Interlocked.Increment(ref WeightGen);
                if (SecondState != null && SecondState != State)
                {
                    try { StateStore.Save(SecondStateFile, SecondState); }
                    catch (Exception ex) { Logger.Warn(ex, "Could not save the second armor's state.json."); }
                }
                SecondReq = req;
                if (req == null) { SecondState = null; SecondStateFile = null; }
                else if (req.Set.Id == Id) { SecondState = State; SecondStateFile = StateFile; }
                else { SecondStateFile = StateFileOf(req.Set.Id); SecondState = StateStore.Load(SecondStateFile); }
                // The second set's recipes join the book, so its model and its Craft & Forge trees have them.
                if (req != null && req.Set.Id != Id) RecipeTree.Book.Merge(SetData.LoadRecipes(req.Set.Id));
            }
        }

        /// <summary>The text shown when the picked weight of the current set has no data in the module.</summary>
        public string MissingText(ArmorWeight w) =>
            w + " " + SetData.LoadSet(Id).Name + " is not in the module yet. Pick another weight or armor in the Settings tab.";

        /// <summary>State file of one set: llla/&lt;set&gt;/state.json.</summary>
        public string StateFileOf(string set)
        {
            var d = Path.Combine(Dir, set);
            Directory.CreateDirectory(d);
            return Path.Combine(d, "state.json");
        }

        /// <summary>The saved read of a set and weight: account.&lt;weight&gt;.json next to that set's state.json.</summary>
        public string SavedPath(string set, string weight) => Path.Combine(Path.GetDirectoryName(StateFileOf(set)), "account." + weight.ToLowerInvariant() + ".json");

        /// <summary>Saves the progress of the current set and loads the one of set <paramref name="id"/>; the caller then loads that set's data.</summary>
        public void Switch(string id)
        {
            lock (Lock)
            {
                System.Threading.Interlocked.Increment(ref WeightGen);
                try { if (State != null) StateStore.Save(StateFile, State); }
                catch (Exception ex) { Logger.Warn(ex, "Could not save state.json before the set switch."); }
                var old = State;
                Id = id;
                StateFile = StateFileOf(id);
                State = StateStore.Load(StateFile);
                if (old != null && State != null) State.TakeTrades(old);
            }
        }

        /// <summary>
        /// Loads the progress of the current set and of the second armor from disk again without saving first (after "Import data"
        /// wrote new files); a refresh still running drops its result. Call under <see cref="Lock"/>.
        /// </summary>
        public void Reload()
        {
            System.Threading.Interlocked.Increment(ref WeightGen);
            State = StateStore.Load(StateFile);
            if (SecondReq == null) return;
            if (SecondShared) SecondState = State;
            else SecondState = StateStore.Load(SecondStateFile);
        }

        /// <summary>Saves state.json, and the second armor's when it has its own; call under <see cref="Lock"/>.</summary>
        public void SaveState()
        {
            Save(StateFile, State);
            if (SecondState != null && SecondState != State) Save(SecondStateFile, SecondState);
        }

        private void Save(string file, TrackerState state)
        {
            try { StateStore.Save(file, state); }
            catch (UnauthorizedAccessException ex)
            {
                Logger.Warn(ex, "Could not save state.json.");
                Blish_HUD.Debug.Contingency.NotifyFileSaveAccessDenied(file, "saving the tracker's progress");
            }
            catch (Exception ex) { Logger.Warn(ex, "Could not save state.json."); }
        }

        /// <summary>
        /// First run with sets: Obsidian progress moves into obsidian/state.json. It comes from the Obsidian Armor Tracker's folder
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
