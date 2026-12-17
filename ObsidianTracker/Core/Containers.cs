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

        /// <summary>
        /// One line per place (character, bank, shared slots) holding containers for <paramref name="key"/>, most first:
        /// "  Name: +15 (3 x Container, 1 x Other)". Counts the API gave without a place go under "Elsewhere".
        /// </summary>
        public static string Describe(AccountData acc, string key)
        {
            var byPlace = new Dictionary<string, List<(Entry C, long N)>>();
            void Put(string place, Entry c, long n)
            {
                if (n <= 0) return;
                if (!byPlace.TryGetValue(place, out var list)) byPlace[place] = list = new List<(Entry, long)>();
                list.Add((c, n));
            }
            foreach (var c in All.Where(c => c.Key == key && acc.Items.Get(c.Id) > 0))
            {
                var at = acc.Where.Get(c.Id) ?? new Dictionary<string, long>();
                foreach (var p in at) Put(p.Key, c, p.Value);
                Put(Loc.T("containers.elsewhere"), c, acc.Items.Get(c.Id) - at.Values.Sum());
            }
            return string.Join("\n", byPlace.OrderByDescending(p => p.Value.Sum(x => x.N * x.C.Each)).Select(p =>
                "  " + Loc.F("containers.place", p.Key, p.Value.Sum(x => x.N * x.C.Each).ToString("N0"),
                             string.Join(", ", p.Value.Select(x => Loc.F("containers.count", x.N.ToString("N0"), x.C.Name))))));
        }
    }
}
