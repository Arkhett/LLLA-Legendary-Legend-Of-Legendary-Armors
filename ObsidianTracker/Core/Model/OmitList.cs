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

        /// <summary>
        /// Slots of <paramref name="req"/> left out: the saved ticks, or for a set whose pieces are picked (<see cref="SetDef.PickPieces"/>)
        /// every slot without a tick. With <see cref="Req.Only"/> also every other item; its first copy is wanted when none has a tick.
        /// </summary>
        public static HashSet<string> Omitted(string value, Req req)
        {
            var saved = For(value, Key(req.Set.Id, req.Weight));
            if (req.Only != null)
            {
                var copies = CopiesOf(req, req.Only).Select(p => p.Slot).ToList();
                var on = copies.Where(saved.Contains).DefaultIfEmpty(copies.FirstOrDefault()).ToList();
                return new HashSet<string>(req.Pieces.Select(p => p.Slot).Where(s => !on.Contains(s)));
            }
            return req.Set.PickPieces ? new HashSet<string>(req.Pieces.Select(p => p.Slot).Where(s => !saved.Contains(s))) : saved;
        }

        /// <summary><paramref name="value"/> with the piece <paramref name="slot"/> of <paramref name="req"/> left out or not.</summary>
        public static string Omit(string value, Req req, string slot, bool on) => Set(value, Key(req.Set.Id, req.Weight), slot, on != req.Set.PickPieces);

        /// <summary>
        /// <paramref name="value"/> with the first <paramref name="want"/> copies of the item <paramref name="group"/> (<see cref="Piece.Group"/>)
        /// wanted and the others left out.
        /// </summary>
        public static string Want(string value, Req req, string group, int want)
        {
            foreach (var p in CopiesOf(req, group)) value = Omit(value, req, p.Slot, Math.Max(1, p.Nth) > want);
            return value;
        }

        /// <summary>The copies of the item <paramref name="group"/>, first one first; a piece with no group is its own item, under its slot.</summary>
        public static List<Piece> CopiesOf(Req req, string group) => req.Pieces.Where(p => (p.Group ?? p.Slot) == group).OrderBy(p => p.Nth).ToList();

        /// <summary>The items of a set whose pieces are picked, by group, in the set's order.</summary>
        public static List<string> Items(Req req) => req.Pieces.OrderBy(p => p.Order).Select(p => p.Group ?? p.Slot).Distinct().ToList();

        /// <summary>How many copies of the item <paramref name="group"/> are picked; 0 = not picked.</summary>
        public static int Wanted(string value, Req req, string group)
        {
            var omitted = Omitted(value, req);
            return CopiesOf(req, group).Count(p => !omitted.Contains(p.Slot));
        }

        /// <summary>The items of <paramref name="req"/> with a tick, in the set's order.</summary>
        public static List<string> Ticked(string value, Req req) => Items(req).Where(i => Wanted(value, req, i) > 0).ToList();

        /// <summary>
        /// <paramref name="value"/> with the ticks of <paramref name="req"/> (the whole set) in step with its rows: an item in <paramref name="rows"/>
        /// without a tick gets one copy more than <paramref name="owned"/> gives, an item without a row loses its ticks.
        /// </summary>
        public static string InStep(string value, Req req, ICollection<string> rows, Func<Piece, int> owned)
        {
            foreach (var i in Items(req))
            {
                var copies = CopiesOf(req, i);
                if (!rows.Contains(i)) value = Want(value, req, i, 0);
                else if (Wanted(value, req, i) == 0) value = Want(value, req, i, Math.Min(copies.Count, owned(copies[0]) + 1));
            }
            return value;
        }

        /// <summary>
        /// Whether the Pieces tab has nothing to compare: a set whose pieces are picked, with one piece picked or none (each wanted copy
        /// counts, so "Want 3" of one rune keeps the tab for its three copy cards), and no other set tracked (<paramref name="more"/>).
        /// </summary>
        public static bool HidesPieces(Req req, ICollection<string> omitted, bool more) =>
            req.Set.PickPieces && !more && req.Pieces.Count(p => !omitted.Contains(p.Slot)) <= 1;

        /// <summary>
        /// Whether "Farm a single piece" is offered and counts: not for one set whose pieces are picked (<paramref name="multi"/> off), as
        /// one pick is that piece alone and several are shown like "Farm more than one".
        /// </summary>
        public static bool OffersSingle(SetDef set, bool multi) => multi || !set.PickPieces;

        /// <summary><see cref="OnOnlyTick(string, string, string)"/> for a piece of <paramref name="req"/>.</summary>
        public static string OnOnlyTick(string value, Req req, string slot) =>
            string.IsNullOrEmpty(slot) || !Omitted(value, req).Contains(slot) ? value ?? "" : Omit(value, req, slot, false);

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
