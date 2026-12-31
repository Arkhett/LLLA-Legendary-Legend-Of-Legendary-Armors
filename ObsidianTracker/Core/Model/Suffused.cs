// Suffused Obsidian (tier 2): runes, Runestone, skins and the lines and Today statuses built from them.
// Obsidian-specific; used by the tracker and the Pieces and Today tabs.
using System;
using System.Collections.Generic;
using System.Linq;

namespace LLLA.Core
{
    /// <summary>
    /// Suffused Obsidian (tier 2): a skin upgrade of crafted Obsidian pieces, bought from Conri (Wizard's Tower, Outer Ring) for 1 Imbued Rune of
    /// Suffusion each. Runes come 2 at a time from the repeatable achievement "Tier 2 Legendary Armor: Suffused Obsidian", which starts by buying a
    /// Runestone of Suffusion (held one at a time). One objective a day can be skipped with a Tincture from Conri.
    /// Needs Wayfinder Mastery and at least 1 Obsidian piece crafted.
    /// </summary>
    public static class Suffused
    {
        /// <summary>Imbued Runes one achievement round gives; pieces (slots) per weight.</summary>
        public const int RunesPerCompletion = 2, PiecesPerWeight = 6;

        /// <summary>Slot names in the order of the skin arrays of <see cref="SuffusedDef"/>.</summary>
        public static readonly string[] SlotNames = { "Helm", "Shoulders", "Coat", "Gloves", "Leggings", "Boots" };

        /// <summary>The tier 2 picture of one refresh.</summary>
        public class State
        {
            /// <summary>At least one Obsidian piece (any weight) is in the legendary armory, or one of this weight is known to be crafted.</summary>
            public bool Unlocked;
            /// <summary>True when a Runestone of Suffusion is held.</summary>
            public bool RunestoneHeld;
            /// <summary>Imbued Runes held; skin items of the weight held (<see cref="SuffusedDef.SkinItems"/>).</summary>
            public long Runes, SkinItemsHeld;
            /// <summary>Slots (see <see cref="SlotNames"/>) whose Suffused / Slumbering skin is in the wardrobe.</summary>
            public bool[] SuffusedHave = new bool[PiecesPerWeight], SlumberingHave = new bool[PiecesPerWeight];
            /// <summary>Number of Suffused skins unlocked.</summary>
            public int SuffusedCount => SuffusedHave.Count(b => b);
            /// <summary>Number of Slumbering skins unlocked.</summary>
            public int SlumberingCount => SlumberingHave.Count(b => b);
            /// <summary>Achievement objectives done this round, and how many make a round.</summary>
            public long Current, Max;
            /// <summary>Rounds of the achievement already finished.</summary>
            public int Repeated;
            /// <summary>Runestones the held materials pay for; 0 when one is short.</summary>
            public long RunestonesAffordable;
            /// <summary>True when the held materials pay for one Tincture.</summary>
            public bool TinctureAffordable;
            /// <summary>What is short for one Runestone / one Tincture, "" when nothing is.</summary>
            public string RunestoneShort = "", TinctureShort = "";
        }

        /// <summary>
        /// The tier 2 picture for one weight of <paramref name="set"/>; an empty one when the set has no "suffused" data.
        /// The Runestone and Tincture prices are paid from <paramref name="spare"/> (<see cref="Tracker.Spare"/>, default <paramref name="acc"/>).
        /// <paramref name="crafted"/>: a piece of the weight is known to be crafted, also before the armory lists it.
        /// </summary>
        public static State From(AccountData acc, Catalog cat, string weight, SetDef set, AccountData spare = null, bool crafted = false)
        {
            var d = set?.Suffused;
            if (d == null) return new State();
            var pay = spare ?? acc;
            var p = cat.AchProgress.Get(d.Achievement);
            var word = Text.Lower(set.PieceWord);
            var s = new State
            {
                Unlocked = crafted || acc.ArmoryIds.Any(id => Text.Lower(cat.Items.Get(id)?.Name).Contains(word)),
                RunestoneHeld = acc.Items.Get(d.Runestone) > 0,
                Runes = acc.Items.Get(d.ImbuedRune),
                SkinItemsHeld = (d.SkinItems.TryGetValue(weight ?? "", out var ids) ? ids : new int[0]).Sum(id => acc.Items.Get(id)),
                Current = p?.Current ?? 0, Max = p?.Max ?? 0, Repeated = p?.Repeated ?? 0,
                RunestonesAffordable = d.RunestoneCost.Count == 0 ? 0 : d.RunestoneCost.Min(c => pay.Items.Get(c.Id) / c.Qty),
                TinctureAffordable = d.TinctureCost.All(c => pay.Items.Get(c.Id) >= c.Qty),
            };
            if (s.Max == 0) s.Max = cat.AchDefs.Get(d.Achievement)?.LastTierCount ?? 0;
            if (d.SuffusedSkins.TryGetValue(weight ?? "", out var suf) && d.SlumberingSkins.TryGetValue(weight ?? "", out var slu))
                for (var i = 0; i < PiecesPerWeight; i++)
                {
                    s.SuffusedHave[i] = acc.Skins.Contains(suf[i]);
                    s.SlumberingHave[i] = acc.Skins.Contains(slu[i]);
                }
            s.RunestoneShort = Short(pay, d.RunestoneCost);
            s.TinctureShort = Short(pay, d.TinctureCost);
            return s;
        }

        /// <summary>What is missing of <paramref name="cost"/> as "amount name" items; empty when nothing is.</summary>
        private static string Short(AccountData acc, List<SuffusedDef.Cost> cost) =>
            string.Join(", ", cost.Where(c => acc.Items.Get(c.Id) < c.Qty).Select(c => (c.Qty - acc.Items.Get(c.Id)) + " " + Names.Item(c.Id, c.Name)));

        /// <summary>Achievement rounds still to run for one weight, after the skins unlocked and the runes and skin items held.</summary>
        public static long RoundsLeft(State s, int crafted)
        {
            var runesNeeded = Math.Max(0, Math.Min(crafted, PiecesPerWeight) - s.SuffusedCount - s.SkinItemsHeld - s.Runes);
            return (runesNeeded + RunesPerCompletion - 1) / RunesPerCompletion;
        }

        /// <summary>The Pieces tab line for tier 2.</summary>
        public static string Line(State s, int crafted)
        {
            if (!s.Unlocked) return Loc.T("suffused.locked");
            var head = s.Runes == 1 ? Loc.F("suffused.head.one", s.SuffusedCount, s.Runes) : Loc.F("suffused.head", s.SuffusedCount, s.Runes);
            var ach = s.RunestoneHeld ? Loc.F("suffused.held", s.Current, s.Max > 0 ? s.Max.ToString() : "?", s.Repeated + 1)
                : s.RunestoneShort == "" ? Loc.T("suffused.buy") : Loc.F("suffused.short", s.RunestoneShort);
            var left = RoundsLeft(s, crafted);
            if (left <= 0) return head + ach;
            var pieces = Math.Min(crafted, PiecesPerWeight); // one piece never needs more than one round
            return head + ach + (pieces == 1 ? Loc.T("suffused.left.piece") : left == 1 ? Loc.F("suffused.left.one", pieces) : Loc.F("suffused.left", left, pieces));
        }

        /// <summary>The Pieces tab line for the Slumbering look: unlocked count and the slots still missing.</summary>
        public static string SlumberingLine(State s)
        {
            var n = s.SlumberingCount;
            if (n == PiecesPerWeight) return Loc.T("suffused.slumber.all");
            var missing = string.Join(", ", SlotNames.Where((_, i) => !s.SlumberingHave[i]).Select(Words.Slot));
            return Loc.F("suffused.slumber", n, missing);
        }

        /// <summary>Today status of the "runestone" task: done while one is held, pending when affordable.</summary>
        public static (TaskStatus, string) RunestoneStatus(State s)
        {
            if (!s.Unlocked) return (TaskStatus.NotNeeded, Loc.T("suffused.craftFirst"));
            if (s.RunestoneHeld) return (TaskStatus.Done, Loc.F("suffused.status.held", s.Current, s.Max > 0 ? s.Max.ToString() : "?"));
            return s.RunestoneShort == "" ? (TaskStatus.Pending, Loc.T("suffused.status.buy")) : (TaskStatus.Pending, Loc.F("suffused.status.short", s.RunestoneShort));
        }

        /// <summary>Today status of the "tincture" task (the purchase is not in the API: tick it by hand once bought).</summary>
        public static (TaskStatus, string) TinctureStatus(State s)
        {
            if (!s.Unlocked) return (TaskStatus.NotNeeded, Loc.T("suffused.craftFirst"));
            if (!s.RunestoneHeld) return (TaskStatus.NotNeeded, Loc.T("suffused.status.none"));
            return s.TinctureShort == "" ? (TaskStatus.Pending, Loc.T("suffused.status.skips")) : (TaskStatus.NotNeeded, Loc.F("suffused.status.short", s.TinctureShort));
        }
    }

    /// <summary>
    /// A set's tier 2 data (set.json "suffused"): the repeatable achievement, the Runestone and Imbued Rune items, what the
    /// Runestone and the Tincture cost, and per weight the skin items and the two wardrobe skins each one unlocks, in slot order
    /// Helm, Shoulders, Coat, Gloves, Leggings, Boots.
    /// </summary>
    public class SuffusedDef
    {
        /// <summary>One item of a price: id, name, count.</summary>
        public class Cost
        {
            /// <summary>Item id.</summary>
            public int Id;
            /// <summary>Item name.</summary>
            public string Name = "";
            /// <summary>Amount of the item.</summary>
            public long Qty;
        }

        /// <summary>Id of the repeatable achievement; item ids of the Runestone and the Imbued Rune.</summary>
        public int Achievement, Runestone, ImbuedRune;
        /// <summary>Items one Runestone and one Tincture cost.</summary>
        public List<Cost> RunestoneCost = new List<Cost>(), TinctureCost = new List<Cost>();
        /// <summary>Weight ("Heavy") -> the six skin items, then the Suffused skins and the "Slumbering Suffused" skins (no combat effects) they unlock.</summary>
        public Dictionary<string, int[]> SkinItems = new Dictionary<string, int[]>(),
            SuffusedSkins = new Dictionary<string, int[]>(), SlumberingSkins = new Dictionary<string, int[]>();
    }
}
