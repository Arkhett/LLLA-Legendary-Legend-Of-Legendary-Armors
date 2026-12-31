// Disk persistence for TrackerState and SharedState: load, save and recovery from a broken or locked file.
// Used by the module and the set session.
using System;
using System.IO;
using System.Threading;
using Newtonsoft.Json;
using LLLA.Core;

namespace LLLA
{
    /// <summary>
    /// Loads and saves <see cref="TrackerState"/> as state.json in each set's folder and <see cref="SharedState"/> as shared.json in the
    /// module's directory, each with the previous save next to it (.bak).
    /// </summary>
    internal static class StateStore
    {
        private const int Tries = 4, RetryMs = 50;

        /// <summary>
        /// Reads the state file at <paramref name="path"/>; an empty state when it is missing. A locked file is tried again a few times,
        /// then gives a state marked <see cref="TrackerState.Unreadable"/>. A broken or blank file is moved to a dated .bad file and the
        /// previous save is used, or an empty state when that is not valid either.
        /// </summary>
        public static TrackerState Load(string path) => Load(path, () => new TrackerState(), () => new TrackerState { Unreadable = true });

        /// <summary>Reads shared.json at <paramref name="path"/> as <see cref="Load(string)"/> reads a state file; <see cref="SharedState.Unreadable"/> when locked.</summary>
        public static SharedState LoadShared(string path) => Load(path, () => new SharedState(), () => new SharedState { Unreadable = true });

        private static T Load<T>(string path, Func<T> empty, Func<T> locked) where T : class
        {
            try
            {
                var text = Read(path);
                if (text == null) return empty();
                var state = Parse<T>(text);
                if (state != null) return state;
                var backup = Read(BackupOf(path));
                File.Move(path, BadName(path));
                return (backup == null ? null : Parse<T>(backup)) ?? empty();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return locked();
            }
        }

        /// <summary>
        /// Writes the state as indented JSON to <paramref name="path"/> through <see cref="SafeFile.WriteAtomic"/>. False, with nothing
        /// written, for an <see cref="TrackerState.Unreadable"/> state: the file still holds the real progress.
        /// </summary>
        public static bool Save(string path, TrackerState state) => !state.Unreadable && Write(path, state);

        /// <summary>Writes shared.json as <see cref="Save(string, TrackerState)"/> writes a state file; false for an <see cref="SharedState.Unreadable"/> one.</summary>
        public static bool SaveShared(string path, SharedState shared) => !shared.Unreadable && Write(path, shared);

        private static bool Write(string path, object value)
        {
            SafeFile.WriteAtomic(path, JsonConvert.SerializeObject(value, Formatting.Indented, Req.JsonSettings), BackupOf(path));
            return true;
        }

        private static string BackupOf(string path) => path + ".bak";

        /// <summary>The file's text; null when there is no file. Throws when it stays locked.</summary>
        private static string Read(string path)
        {
            for (var i = 1; ; i++)
            {
                if (!File.Exists(path)) return null;
                try { return File.ReadAllText(path); }
                catch (Exception ex) when (i < Tries && (ex is IOException || ex is UnauthorizedAccessException)) { Thread.Sleep(RetryMs); }
            }
        }

        /// <summary>The state in <paramref name="text"/>; null when it is blank or not a valid state.</summary>
        private static T Parse<T>(string text) where T : class
        {
            try { return JsonConvert.DeserializeObject<T>(text, Req.JsonSettings); }
            catch (Exception) { return null; }
        }

        /// <summary>A free name for the broken file: state.json.&lt;date and time&gt;.bad.</summary>
        private static string BadName(string path)
        {
            var name = path + "." + DateTime.UtcNow.ToString("yyyy-MM-dd-HHmmss");
            var bad = name + ".bad";
            for (var i = 2; File.Exists(bad); i++) bad = name + "-" + i + ".bad";
            return bad;
        }
    }
}
