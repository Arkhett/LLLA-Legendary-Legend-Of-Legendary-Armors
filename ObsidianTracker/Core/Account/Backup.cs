// Settings tab "Export data" / "Import data": every set's progress (state.json) and the shared records (shared.json) in one dated file, and back.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LLLA.Core
{
    /// <summary>
    /// Backups of the progress that cannot be read again from the API (day baselines, history, prices, ticks, farm sessions): one
    /// JSON file holding each set's state.json and shared.json (<see cref="SharedState"/>), in the save folder's "backups" subfolder.
    /// Account reads and settings are not in it.
    /// </summary>
    public static class Backup
    {
        /// <summary>Subfolder of the save folder holding the backups.</summary>
        public const string Folder = "backups";
        /// <summary>File name start of an export, and of the copy made just before an import.</summary>
        public const string ExportPrefix = "llla-backup-", BeforeImportPrefix = "llla-before-import-";
        private const string Format = "llla-backup";
        /// <summary>Member of a backup holding shared.json; backups made before 1.2.0 have none.</summary>
        public const string SharedKey = "shared";

        /// <summary>
        /// Writes every set folder's state.json under <paramref name="dir"/>, and shared.json, into one new file in <see cref="Folder"/>, named after
        /// <paramref name="nowUtc"/>; unreadable files are left out, their set ids added to <paramref name="skipped"/> when given. Returns the file's path
        /// and the sets in it; null path when there was nothing to save.
        /// </summary>
        public static (string Path, List<string> Sets) Export(string dir, DateTime nowUtc, string prefix = ExportPrefix, List<string> skipped = null)
        {
            var sets = new JObject();
            foreach (var sub in Directory.GetDirectories(dir).OrderBy(d => d, StringComparer.Ordinal))
            {
                var id = System.IO.Path.GetFileName(sub);
                var file = System.IO.Path.Combine(sub, "state.json");
                if (id == Folder || !SafeId(id) || !File.Exists(file)) continue;
                try { sets[id] = JToken.Parse(File.ReadAllText(file)); }
                catch (Exception) { skipped?.Add(id); }
            }
            if (!sets.HasValues) return (null, new List<string>());
            var root = new JObject
            {
                ["format"] = Format, ["version"] = 1,
                ["made"] = nowUtc.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture), ["sets"] = sets,
            };
            var shared = System.IO.Path.Combine(dir, SharedState.FileName);
            if (File.Exists(shared))
            {
                try { root[SharedKey] = JToken.Parse(File.ReadAllText(shared)); }
                catch (Exception) { skipped?.Add(SharedKey); }
            }
            var folder = System.IO.Path.Combine(dir, Folder);
            Directory.CreateDirectory(folder);
            var path = System.IO.Path.Combine(folder, prefix + nowUtc.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture) + ".json");
            SafeFile.WriteAtomic(path, root.ToString(Formatting.Indented));
            return (path, sets.Properties().Select(p => p.Name).ToList());
        }

        /// <summary>The newest export in <see cref="Folder"/> (the copies made before an import are not counted); null when there is none.</summary>
        public static string Latest(string dir)
        {
            var folder = System.IO.Path.Combine(dir, Folder);
            if (!Directory.Exists(folder)) return null;
            return Directory.GetFiles(folder, ExportPrefix + "*.json").OrderByDescending(f => System.IO.Path.GetFileName(f), StringComparer.Ordinal).FirstOrDefault();
        }

        /// <summary>
        /// Reads a backup file: set id -> its state.json text. Throws <see cref="InvalidDataException"/> when the file is not a
        /// backup or a set's progress does not read as progress, so nothing is written from a broken file.
        /// </summary>
        public static Dictionary<string, string> Read(string path)
        {
            JObject root;
            try { root = JObject.Parse(File.ReadAllText(path)); }
            catch (Exception ex) { throw new InvalidDataException("Not a backup file.", ex); }
            if ((string)root["format"] != Format || !(root["sets"] is JObject sets)) throw new InvalidDataException("Not a backup file.");
            var result = new Dictionary<string, string>();
            foreach (var p in sets.Properties())
            {
                if (!SafeId(p.Name)) continue;
                var text = p.Value.ToString(Formatting.Indented);
                try { if (JsonConvert.DeserializeObject<TrackerState>(text, Req.JsonSettings) == null) throw new InvalidDataException(); }
                catch (Exception ex) { throw new InvalidDataException("The progress of " + p.Name + " does not read.", ex); }
                result[p.Name] = text;
            }
            if (result.Count == 0) throw new InvalidDataException("The backup holds no progress.");
            return result;
        }

        /// <summary>The shared.json text a backup holds; null in a backup without it. Throws <see cref="InvalidDataException"/> when it does not read.</summary>
        public static string ReadShared(string path)
        {
            JObject root;
            try { root = JObject.Parse(File.ReadAllText(path)); }
            catch (Exception ex) { throw new InvalidDataException("Not a backup file.", ex); }
            if (!(root[SharedKey] is JObject shared)) return null;
            var text = shared.ToString(Formatting.Indented);
            try { if (JsonConvert.DeserializeObject<SharedState>(text, Req.JsonSettings) == null) throw new InvalidDataException(); }
            catch (Exception ex) { throw new InvalidDataException("The shared records do not read.", ex); }
            return text;
        }

        /// <summary>
        /// Puts the progress of <paramref name="path"/> back: first every set's current progress goes to a "before import" copy, then
        /// shared.json and each set in the backup that the module knows (<paramref name="known"/>) get replaced. Sets not in the backup
        /// keep theirs. shared.json is replaced by the backup's; a backup without one keeps it, but the sets restored are taken out of its
        /// merged list, so what their older state.json holds is merged in again (<see cref="SharedState.Adopt"/>). A shared.json that is
        /// locked stops the restore before anything is written; one that does not read is left as it is (the next load moves it away).
        /// Returns the sets restored; the caller then loads the progress again without saving over it. Sets whose state.json does not read
        /// are not in the copy: their ids go to <paramref name="skipped"/> when given.
        /// </summary>
        public static List<string> Restore(string dir, string path, ICollection<string> known, DateTime nowUtc, List<string> skipped = null)
        {
            var sets = Read(path).Where(kv => known.Contains(kv.Key)).ToList();
            if (sets.Count == 0) throw new InvalidDataException("The backup holds no progress of the module's armors.");
            var file = System.IO.Path.Combine(dir, SharedState.FileName);
            var shared = ReadShared(path) ?? Unmerged(file, sets.Select(kv => kv.Key));
            Export(dir, nowUtc, BeforeImportPrefix, skipped);
            if (shared != null) SafeFile.WriteAtomic(file, shared);
            foreach (var kv in sets)
            {
                var folder = System.IO.Path.Combine(dir, kv.Key);
                Directory.CreateDirectory(folder);
                SafeFile.WriteAtomic(System.IO.Path.Combine(folder, "state.json"), kv.Value);
            }
            return sets.Select(kv => kv.Key).ToList();
        }

        /// <summary>
        /// The text of shared.json at <paramref name="file"/> without <paramref name="sets"/> in its merged list; null when there is no file or
        /// it does not read. Throws when it is locked.
        /// </summary>
        private static string Unmerged(string file, IEnumerable<string> sets)
        {
            if (!File.Exists(file)) return null;
            var text = File.ReadAllText(file);
            SharedState now;
            try { now = JsonConvert.DeserializeObject<SharedState>(text, Req.JsonSettings); }
            catch (JsonException) { return null; }
            if (now == null) return null;
            now.Merged.ExceptWith(sets);
            return JsonConvert.SerializeObject(now, Formatting.Indented, Req.JsonSettings);
        }

        /// <summary>
        /// The name a line shows for an id of the skipped list of <see cref="Export"/> or <see cref="Restore"/>: the set's name from
        /// <paramref name="label"/>, or the shared records' for <see cref="SharedKey"/>.
        /// </summary>
        public static string Name(string id, Func<string, string> label) => id == SharedKey ? Loc.T("options.export.shared") : label(id);

        /// <summary>A set id that is a plain folder name (letters, digits, '-' and '_'), so a backup cannot write outside the save folder.</summary>
        public static bool SafeId(string id) => !string.IsNullOrEmpty(id) && id.All(c => char.IsLetterOrDigit(c) || c == '-' || c == '_');
    }
}
