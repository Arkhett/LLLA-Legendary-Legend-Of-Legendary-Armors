// The saved "Omit this piece" ticks: one setting string for every armor and weight.
using System;
using System.Collections.Generic;
using System.Linq;

namespace LLLA.Core
{
    /// <summary>
    /// The omitted-pieces setting, "set/Weight:Slot,Slot;...": read, changed for one piece, and the rule that a
    /// "Farm only this piece" tick on an omitted piece puts it back in.
    /// </summary>
    public static class OmitList
    {
        /// <summary>The key of one armor and weight ("obsidian/Light").</summary>
        public static string Key(string setId, string weight) => setId + "/" + weight;

        /// <summary>Reads <paramref name="value"/> into slots per "set/Weight" key.</summary>
        public static Dictionary<string, HashSet<string>> Parse(string value)
        {
            var all = new Dictionary<string, HashSet<string>>();
            foreach (var entry in (value ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var i = entry.IndexOf(':');
                if (i <= 0) continue;
                all[entry.Substring(0, i)] = new HashSet<string>(entry.Substring(i + 1).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
            }
            return all;
        }

        /// <summary>Omitted slots of one armor and weight.</summary>
        public static HashSet<string> For(string value, string key) =>
            Parse(value).TryGetValue(key, out var x) ? x : new HashSet<string>();

        /// <summary><paramref name="value"/> with <paramref name="slot"/> of armor and weight <paramref name="key"/> omitted or not; keys left empty are dropped.</summary>
        public static string Set(string value, string key, string slot, bool on)
        {
            var all = Parse(value);
            var mine = all.TryGetValue(key, out var x) ? x : new HashSet<string>();
            if (on) mine.Add(slot); else mine.Remove(slot);
            all[key] = mine;
            return string.Join(";", all.Where(kv => kv.Value.Count > 0).Select(kv => kv.Key + ":" + string.Join(",", kv.Value.OrderBy(s => s))));
        }

        /// <summary>
        /// "Farm only this piece" ticked on <paramref name="slot"/> (empty = unticked): an omitted piece comes back in, since
        /// farming it alone and leaving it out cannot both hold. Returns the new setting value.
        /// </summary>
        public static string OnOnlyTick(string value, string key, string slot) =>
            string.IsNullOrEmpty(slot) || !For(value, key).Contains(slot) ? value ?? "" : Set(value, key, slot, false);

        /// <summary>Whether a Pieces card gets the "Farm only this piece" tick: every piece not yet crafted, omitted ones too.</summary>
        public static bool HasOnlyTick(PieceRow p) => !p.Crafted;
    }
}
