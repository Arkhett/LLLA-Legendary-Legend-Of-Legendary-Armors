// Unopened containers with a fixed yield of a tracked material, loaded from embedded data.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace LLLA.Core
{
    /// <summary>
    /// Unopened containers with a fixed yield of a tracked material, for the Materials tab's Pending column (embedded
    /// Data/shared/containers.json). Only fixed amounts: random bags and choice chests are left out.
    /// </summary>
    public static class Containers
    {
        /// <summary>One container: item id, name, the material key it gives and how many each.</summary>
        public class Entry
        {
            /// <summary>Item id of the container.</summary>
            public int Id;
            /// <summary>Item name of the container.</summary>
            public string Name = "";
            /// <summary>Material key the container gives.</summary>
            public string Key = "";
            /// <summary>Amount of the material per container.</summary>
            public long Each;
        }

        /// <summary>Every container, read once; empty when the file is missing or broken.</summary>
        public static IReadOnlyList<Entry> All => _all.Value;

        private static readonly Lazy<IReadOnlyList<Entry>> _all = new Lazy<IReadOnlyList<Entry>>(Load);

        private static IReadOnlyList<Entry> Load()
        {
            try
            {
                using (var s = typeof(Containers).Assembly.GetManifestResourceStream(ModuleIds.DataResource + "shared.containers.json"))
                using (var r = s == null ? null : new StreamReader(s))
                    return r == null ? new List<Entry>() : JsonConvert.DeserializeObject<List<Entry>>(r.ReadToEnd(), Req.JsonSettings) ?? new List<Entry>();
            }
            catch (JsonException)
            {
                return new List<Entry>();
            }
        }

        /// <summary>Total of material <paramref name="key"/> inside the containers held.</summary>
        public static long Pending(AccountData acc, string key) =>
            All.Where(c => c.Key == key).Sum(c => acc.Items.Get(c.Id) * c.Each);

        /// <summary>One line per container held for <paramref name="key"/>: "3 x Name (+15)".</summary>
        public static string Describe(AccountData acc, string key) =>
            string.Join("\n", All.Where(c => c.Key == key && acc.Items.Get(c.Id) > 0)
                .Select(c => Loc.F("containers.line", acc.Items.Get(c.Id), c.Name, (acc.Items.Get(c.Id) * c.Each).ToString("N0"))));
    }
}
