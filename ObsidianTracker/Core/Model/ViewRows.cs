// The rows and totals that Views computes for the tabs: timegates, unlocks, pieces, map gifts and the overview.
using System;
using System.Collections.Generic;
using System.Linq;

namespace LLLA.Core
{
    /// <summary>Colour class of a timegate row.</summary>
    public enum Urgency
    {
        /// <summary>No estimate.</summary>
        None,
        /// <summary>Finished.</summary>
        Done,
        /// <summary>20 days or less.</summary>
        Green,
        /// <summary>Over 20 days.</summary>
        Yellow,
        /// <summary>Over 60 days, or no progress.</summary>
        Red
    }

    /// <summary>A time-gated or slow resource with the player's pace.</summary>
    public class TimegateRow
    {
        /// <summary>The timegate definition.</summary>
        public Timegate Gate;
        /// <summary>The material this row tracks.</summary>
        public MaterialRow Mat;
        /// <summary>Net gain per day from the refresh history; null while there is too little history.</summary>
        public double? Rate;
        /// <summary>Days left at the player's pace / at the hard daily cap.</summary>
        public double? DaysYou, DaysMax;
        /// <summary>Days used for ordering: at the player's pace, else at the daily cap, else 0.</summary>
        public double SortDays => DaysYou ?? DaysMax ?? 0;
        /// <summary>Colour class of the row.</summary>
        public Urgency Urgency;
        /// <summary>The user untracked it: the row sits at the bottom of the list, and counts like any other.</summary>
        public bool Last;

        /// <summary>The pace as text.</summary>
        public string PaceText => Rate.HasValue ? Fmt1(Rate.Value) : (Mat.Left > 0 ? Loc.T("views.collecting") : "-");
        /// <summary>Days at the player's pace as text.</summary>
        public string DaysYouText => Mat.Left <= 0 ? Loc.T("views.done") : (DaysYou.HasValue ? Text.JsRound(DaysYou.Value).ToString() : (Rate.HasValue ? Loc.T("views.noProgress") : "-"));
        /// <summary>Days at the daily cap as text.</summary>
        public string DaysMaxText => DaysMax.HasValue ? Text.JsRound(DaysMax.Value).ToString() : "-";

        private static string Fmt1(double x) => (Text.JsRound(x * 10) / 10).ToString(Loc.Culture);
    }

    /// <summary>The timegate rows, the resource the headline names and the days to the finish.</summary>
    public class TimegatePlan
    {
        /// <summary>Slowest open resources first, then finished ones, then the untracked ones in the same order.</summary>
        public List<TimegateRow> Rows = new List<TimegateRow>();
        /// <summary>The topmost open row of the list, which the headline names; null when it has no estimate.</summary>
        public TimegateRow Bottleneck;
        /// <summary>Days until the slowest resource is done, untracked ones included; null when there is no estimate.</summary>
        public double? FinishDays;
        /// <summary>Sentence about the bottleneck and its finish date, or why there is no estimate.</summary>
        public string BottleneckText;
    }

    /// <summary>One required unlock with its status.</summary>
    public class UnlockRow
    {
        /// <summary>The requirement.</summary>
        public RequiredUnlock Def;
        /// <summary>True / false, or null when it cannot be read from the API.</summary>
        public bool? Done;
        /// <summary>Text describing what the check found.</summary>
        public string Details;
        /// <summary>Status as an upper-case label.</summary>
        public string StatusLabel => Done == true ? Loc.T("status.badge.done") : (Done == false ? Loc.T("status.badge.todo") : Loc.T("status.badge.check"));
    }

    /// <summary>The collection unlock of one piece.</summary>
    public class ArcanumRow
    {
        /// <summary>The armor piece.</summary>
        public Piece Piece;
        /// <summary>The slot data of the unlock.</summary>
        public ArcanumSlot Slot;
        /// <summary>True when the unlock is done.</summary>
        public bool Done;
        /// <summary>The progress text.</summary>
        public string Progress;
    }

    /// <summary>One collection of a piece and how far it is.</summary>
    public class CollectionRow
    {
        /// <summary>The piece it belongs to.</summary>
        public Piece Piece;
        /// <summary>The collection's data.</summary>
        public PieceCollection Collection;
        /// <summary>True when it is done.</summary>
        public bool Done;
        /// <summary>Steps done and in all, as text.</summary>
        public string Progress;
    }

    /// <summary>One material of a piece: the amount needed and held, and its gold value.</summary>
    public class PiecePart
    {
        /// <summary>Material key, the gift it goes into, display name, and the made part it passes through.</summary>
        public string Key, Gift, Name, Via;
        /// <summary>Amount the piece needs and amount of it assigned from the held stock.</summary>
        public long Need, Have;
        /// <summary>Share of the need held, 0 to 1.</summary>
        public double Pct;
        /// <summary>True when the trading post has a price for the item.</summary>
        public bool Tradable;
        /// <summary>Gold to buy the whole need and what is still missing; null when unpriced.</summary>
        public double? FullGold, LeftGold;
    }

    /// <summary>One line of a piece's part list: a material with everything the piece takes of it, whatever it goes into.</summary>
    public class PieceLine
    {
        /// <summary>The material's parts in the piece, one per use, in recipe order.</summary>
        public List<PiecePart> Uses = new List<PiecePart>();
        /// <summary>Material key.</summary>
        public string Key => Uses[0].Key;
        /// <summary>Display name of the material.</summary>
        public string Name => Uses[0].Name;
        /// <summary>Amount all uses need together.</summary>
        public long Need => Uses.Sum(x => x.Need);
        /// <summary>Amount held for them; the uses share the held stock, so nothing counts twice.</summary>
        public long Have => Uses.Sum(x => x.Have);
        /// <summary>Share of the need held, 0 to 1.</summary>
        public double Pct => Need != 0 ? (double)Have / Need : 1;
        /// <summary>True when the trading post has a price for the item.</summary>
        public bool Tradable => Uses[0].Tradable;
        /// <summary>Gold to buy what is still missing; null when unpriced.</summary>
        public double? LeftGold => Uses.Any(x => x.LeftGold.HasValue) ? Uses.Sum(x => x.LeftGold ?? 0) : (double?)null;
    }

    /// <summary>One line of the shopping list: a tradable material, how many to buy, the price of one (current price mode) and the gold for all.</summary>
    public class ShopRow
    {
        /// <summary>The material row.</summary>
        public MaterialRow Mat;
        /// <summary>Amount still to buy.</summary>
        public long Count;
        /// <summary>Price of one in copper; null when unpriced.</summary>
        public long? Unit;
        /// <summary>Gold to buy them all.</summary>
        public double Gold;
    }

    /// <summary>One piece with its parts and progress.</summary>
    public class PieceRow
    {
        /// <summary>The piece definition.</summary>
        public Piece Piece;
        /// <summary>True when the piece is already crafted (<see cref="TrackerModel.Crafted"/>).</summary>
        public bool Crafted;
        /// <summary>Ticked "Omit this piece": takes materials only after every other piece and counts nowhere.</summary>
        public bool Omitted;
        /// <summary>The materials the piece takes, in recipe order, one entry per use.</summary>
        public List<PiecePart> Parts = new List<PiecePart>();
        /// <summary>The part list as shown: <see cref="Parts"/> with each material once.</summary>
        [Newtonsoft.Json.JsonIgnore] public List<PieceLine> Lines => Parts.GroupBy(x => x.Key).Select(g => new PieceLine { Uses = g.ToList() }).ToList();
        /// <summary>Average share of the parts held (0 to 1); gold to buy every part; gold still missing.</summary>
        public double Pct, FullGold, LeftGold;
        /// <summary>Lines not complete that the trading post does not sell.</summary>
        public int FarmLeft => Lines.Count(x => x.Pct < 1 && !x.Tradable);
        /// <summary>Number of complete lines.</summary>
        public int PartsDone => Lines.Count(x => x.Pct >= 1);
        /// <summary>Status as a label.</summary>
        public string StatusLabel => Crafted ? Loc.T("views.crafted") : (Omitted ? Loc.T("views.omitted") : (Pct >= 1 ? Loc.T("views.ready") : Loc.T("views.inProgress")));
    }

    /// <summary>The copies of one item in a set whose pieces are picked: one card per wanted copy on the Pieces tab, one button on Craft &amp; Forge.</summary>
    public class CopyRow
    {
        /// <summary>Every copy, first one first.</summary>
        public List<PieceRow> Copies = new List<PieceRow>();
        /// <summary>The copies' shared <see cref="Piece.Group"/>.</summary>
        public string Group => Copies[0].Piece.Group ?? Copies[0].Piece.Slot;
        /// <summary>Copies owned.</summary>
        public int Have => Copies.Count(p => p.Crafted);
        /// <summary>Copies owned or picked.</summary>
        public int Want => Copies.Count(p => p.Crafted || !p.Omitted);
        /// <summary>The copies still to make that are picked.</summary>
        public IEnumerable<PieceRow> Open => Copies.Where(p => !p.Crafted && !p.Omitted);
        /// <summary>The copy to make next: the first one picked, else the first one missing, else the last one.</summary>
        public PieceRow Next => Open.FirstOrDefault() ?? Copies.FirstOrDefault(p => !p.Crafted) ?? Copies.Last();
        /// <summary>Share of the picked copies that is done (0 to 1): 1 per copy owned, its progress for one still to make.</summary>
        public double Pct => Want == 0 ? 0 : (Have + Open.Sum(p => Math.Min(1, p.Pct))) / Want;
        /// <summary>Gold still missing for the picked copies.</summary>
        public double LeftGold => Open.Sum(p => p.LeftGold);
        /// <summary>The copies with a card on the Pieces tab: those owned or picked, none when no copy is picked.</summary>
        public IEnumerable<PieceRow> Cards() => Copies.Any(p => !p.Omitted) ? Copies.Where(p => p.Crafted || !p.Omitted) : Enumerable.Empty<PieceRow>();
        /// <summary>The name on the card of <paramref name="copy"/>: with one wanted copy the item's ("Rune"), else with its number ("Rune 2").</summary>
        public string Title(PieceRow copy) => Words.Slot(Want == 1 ? Group : copy.Piece.Slot);
    }

    /// <summary>A way to obtain a map gift with its status text.</summary>
    public class MapGiftMethodRow
    {
        /// <summary>The method definition.</summary>
        public MapGiftMethod Def;
        /// <summary>The status text.</summary>
        public string Status;
        /// <summary>True when the gift was received this way, or the vendor is open.</summary>
        [Newtonsoft.Json.JsonIgnore] public bool Ok;
    }

    /// <summary>One map gift with its progress, vendor state and methods.</summary>
    public class MapGiftRow
    {
        /// <summary>The map gift definition.</summary>
        public MapGift Def;
        /// <summary>The material of the gift.</summary>
        public MaterialRow Mat;
        /// <summary>Texts for the lantern progress, the vendor state, the spare currency and the next step.</summary>
        public string Lanterns, Vendor, Spare, Next;
        /// <summary>True when the vendor sells the gift to this account.</summary>
        [Newtonsoft.Json.JsonIgnore] public bool VendorOpen;
        /// <summary>Gifts the spare currency can buy from the vendor.</summary>
        public int Affordable;
        /// <summary>The ways to obtain the gift.</summary>
        public List<MapGiftMethodRow> Methods = new List<MapGiftMethodRow>();
    }

    /// <summary>Summary numbers of the overview.</summary>
    public class Overview
    {
        /// <summary>Pieces already crafted.</summary>
        public int Crafted;
        /// <summary>Average share of the materials held (0 to 1); gold to buy what is left; gold in the wallet.</summary>
        public double MaterialsPct, GoldNeeded, WalletGold;
        /// <summary>Unspent mastery points of the region whose name contains "obscure" (or is "Sky"); null when none matches.</summary>
        public int? SotoUnspent;
        /// <summary>Best rating in the discipline the set's crafting unlock counts (see <see cref="Views.Craft"/>).</summary>
        public int CraftLevel;
        /// <summary>The first open mastery achievements.</summary>
        public List<AchRow> QuickWins = new List<AchRow>();
    }
}
