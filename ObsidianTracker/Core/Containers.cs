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
            /// <summary>Item id of a made part the container gives (Amalgamated Rift Essence), so it counts for the materials that list it as a further holding (<see cref="Material.Plus"/>); 0 for a plain material.</summary>
            public int Item;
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

        /// <summary>How many of the made part <paramref name="itemId"/> are inside the containers held.</summary>
        public static long Parts(AccountData acc, int itemId) =>
            itemId == 0 ? 0 : All.Where(c => c.Item == itemId).Sum(c => acc.Items.Get(c.Id) * c.Each);

        /// <summary>The containers that give material <paramref name="key"/>, directly or through a made part in <paramref name="plus"/>, with the amount of the material each is worth.</summary>
        private static IEnumerable<Entry> For(string key, IEnumerable<MaterialPlus> plus) =>
            All.Where(c => c.Key == key).Concat((plus ?? Enumerable.Empty<MaterialPlus>()).Where(p => p.Kind == "item" && p.Id != 0)
                .SelectMany(p => All.Where(c => c.Item == p.Id).Select(c => new Entry { Id = c.Id, Name = c.Name, Key = key, Each = c.Each * p.Mult })));

        /// <summary>
        /// One line per place (character, bank, shared slots) holding containers for <paramref name="key"/>, most first:
        /// "  Name: +15 (3 x Container, 1 x Other)". Counts the API gave without a place go under "Elsewhere".
        /// <paramref name="plus"/>: the material's further holdings, for containers that give one of those.
        /// </summary>
        public static string Describe(AccountData acc, string key, IEnumerable<MaterialPlus> plus = null)
        {
            var byPlace = new Dictionary<string, List<(Entry C, long N)>>();
            void Put(string place, Entry c, long n)
            {
                if (n <= 0) return;
                if (!byPlace.TryGetValue(place, out var list)) byPlace[place] = list = new List<(Entry, long)>();
                list.Add((c, n));
            }
            foreach (var c in For(key, plus).Where(c => acc.Items.Get(c.Id) > 0))
            {
                var at = acc.Where.Get(c.Id) ?? new Dictionary<string, long>();
                foreach (var p in at) Put(p.Key, c, p.Value);
                Put(Loc.T("containers.elsewhere"), c, acc.Items.Get(c.Id) - at.Values.Sum());
            }
            return string.Join("\n", byPlace.OrderByDescending(p => p.Value.Sum(x => x.N * x.C.Each)).Select(p =>
                "  " + Loc.F("containers.place", Words.Place(p.Key), p.Value.Sum(x => x.N * x.C.Each).ToString("N0"),
                             string.Join(", ", p.Value.Select(x => Loc.F("containers.count", x.N.ToString("N0"), Names.Item(x.C.Id, x.C.Name)))))));
        }
    }
}
