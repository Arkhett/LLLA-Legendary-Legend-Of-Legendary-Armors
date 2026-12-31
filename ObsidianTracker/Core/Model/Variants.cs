// Variant skins: other skin sets of the same legendary (Glorious Hero's, Mistforged), bought as ascended pieces.
// Data-driven from set.json "variants"; used by the tracker and the Pieces tab.
using System.Collections.Generic;
using System.Linq;

namespace LLLA.Core
{
    /// <summary>
    /// Variant skins of a set: sibling skin sets whose ascended piece unlocks a wardrobe skin that any legendary piece of the slot can wear.
    /// Unlike Suffused there is no achievement loop: each piece is bought once, so the picture is skins owned and the cost of the rest.
    /// </summary>
    public static class Variants
    {
        /// <summary>One variant's picture for one weight.</summary>
        public class State
        {
            /// <summary>The variant's data from set.json.</summary>
            public VariantDef Def;
            /// <summary>Slots (see <see cref="Suffused.SlotNames"/>) whose skin is in the wardrobe.</summary>
            public bool[] Have = new bool[Suffused.PiecesPerWeight];
            /// <summary>True when the extra skin (Slumbering or Sublime coat) is in the wardrobe; null when the variant has none.</summary>
            public bool? ExtraHave;
            /// <summary>Number of the six skins unlocked.</summary>
            public int Count => Have.Count(b => b);
        }

        /// <summary>The variants of <paramref name="set"/> for one weight; empty when it has none.</summary>
        public static List<State> From(AccountData acc, string weight, SetDef set)
        {
            var list = new List<State>();
            foreach (var d in set?.Variants ?? new List<VariantDef>())
            {
                var s = new State { Def = d };
                if (d.Skins.TryGetValue(weight ?? "", out var ids))
                    for (var i = 0; i < Suffused.PiecesPerWeight && i < ids.Length; i++) s.Have[i] = acc.Skins.Contains(ids[i]);
                if (d.ExtraSkins.TryGetValue(weight ?? "", out var extra)) s.ExtraHave = acc.Skins.Contains(extra);
                list.Add(s);
            }
            return list;
        }

        /// <summary>The Pieces tab line of one variant: skins unlocked, the slots missing and what they cost together.</summary>
        public static string Line(State s)
        {
            var head = Loc.F("variants.head", s.Def.Name, s.Count, Suffused.PiecesPerWeight);
            if (s.Count == Suffused.PiecesPerWeight) return head;
            var missing = Enumerable.Range(0, Suffused.PiecesPerWeight).Where(i => !s.Have[i]).ToList();
            var cost = Cost(s.Def, missing);
            return head + Loc.F("variants.missing", string.Join(", ", missing.Select(i => Words.Slot(Suffused.SlotNames[i])))) + (cost != "" ? Loc.F("variants.cost", cost) : "");
        }

        /// <summary>The extra skin's line ("Slumbering coat ...: unlocked"); "" when the variant has none.</summary>
        public static string ExtraLine(State s) =>
            s.ExtraHave == null || string.IsNullOrEmpty(s.Def.ExtraLabel) ? "" : s.Def.ExtraLabel + ": " + (s.ExtraHave.Value ? Loc.T("variants.unlocked") : Loc.T("variants.notYet"));

        /// <summary>The summed price of <paramref name="slots"/>, items in first-seen order ("700 WvW Skirmish Claim Ticket, 1000 Memory of Battle"); "" without cost data.</summary>
        public static string Cost(VariantDef d, IEnumerable<int> slots)
        {
            var sum = new List<KeyValuePair<string, long>>();
            foreach (var i in slots)
            {
                if (i >= d.SlotCosts.Count) continue;
                foreach (var c in d.SlotCosts[i])
                {
                    var k = sum.FindIndex(p => p.Key == c.Name);
                    if (k < 0) sum.Add(new KeyValuePair<string, long>(c.Name, c.Qty));
                    else sum[k] = new KeyValuePair<string, long>(c.Name, sum[k].Value + c.Qty);
                }
            }
            return string.Join(", ", sum.Select(p => Text.N(p.Value) + " " + Names.Of(p.Key)));
        }
    }

    /// <summary>
    /// One variant skin set (set.json "variants" entry): its name, how to get it, the cost of each slot's piece and per weight the six
    /// wardrobe skins in slot order Helm, Shoulders, Coat, Gloves, Leggings, Boots, plus an optional extra coat skin the coat also unlocks.
    /// </summary>
    public class VariantDef
    {
        /// <summary>Shown name ("Mistforged Triumphant Hero's").</summary>
        public string Name = "";
        /// <summary>Where and how the pieces are bought, with any rank needed.</summary>
        public string How = "";
        /// <summary>Price of each slot's piece, in slot order.</summary>
        public List<List<SuffusedDef.Cost>> SlotCosts = new List<List<SuffusedDef.Cost>>();
        /// <summary>Weight ("Heavy") -> the six skin ids.</summary>
        public Dictionary<string, int[]> Skins = new Dictionary<string, int[]>();
        /// <summary>Label of the extra coat skin ("Sublime coat, unlocked with the coat").</summary>
        public string ExtraLabel = "";
        /// <summary>Weight ("Heavy") -> the extra coat skin id.</summary>
        public Dictionary<string, int> ExtraSkins = new Dictionary<string, int>();
    }
}
