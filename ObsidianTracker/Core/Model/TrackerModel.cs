// The result of one refresh: material and achievement rows and the choices they were built with.
using System;
using System.Collections.Generic;
using System.Linq;

namespace LLLA.Core
{
    /// <summary>One material with the player's progress (a row of the Materials tab).</summary>
    public class MaterialRow
    {
        /// <summary>The material definition from the data.</summary>
        public Material Def;
        /// <summary>Key of the material.</summary>
        public string Key => Def.Key;
        /// <summary>Display name of the material: the client language's name when read (<see cref="Shown"/>), else the data's English name.</summary>
        public string Name => Shown ?? Def.Name;
        /// <summary>The name in the client's language (<see cref="Catalog.LocalNames"/>); null in English. Matching always uses <c>Def.Name</c>.</summary>
        [Newtonsoft.Json.JsonIgnore] public string Shown;
        /// <summary>Amount needed (all remaining pieces, or the focused piece), amount held, and amount still missing.</summary>
        public long Need, Have, Left;
        /// <summary>Need of the whole set, also while <see cref="Tracker.Focus"/> narrows <see cref="Need"/> to one piece: "spare" is measured against it.</summary>
        public long SetNeed;
        /// <summary>Amount still inside unopened containers held (see <see cref="Containers"/>); not counted in <see cref="Have"/>.</summary>
        public long Pending;
        /// <summary>
        /// Units of this material already inside made parts held (a Gift of Research held holds its Research Notes), for the counted pieces;
        /// <c>SetCovered</c> for the whole set. Not in <see cref="Have"/> or <see cref="Need"/>: progress adds them to both (<see cref="Got"/>, <see cref="Full"/>).
        /// </summary>
        public long Covered, SetCovered;
        /// <summary>Held for progress: <see cref="Have"/> plus <see cref="Covered"/>. Code that spends real items uses <see cref="Have"/>.</summary>
        [Newtonsoft.Json.JsonIgnore] public long Got => Have + Covered;
        /// <summary>Need for progress: <see cref="Need"/> plus <see cref="Covered"/>, the whole recipe need of the counted pieces.</summary>
        [Newtonsoft.Json.JsonIgnore] public long Full => Need + Covered;
        /// <summary>Share of the need held, made parts held included (<see cref="Got"/> of <see cref="Full"/>), 0 to 1.</summary>
        public double Pct;
        /// <summary>True when the trading post has a price for the item.</summary>
        public bool Tradable;
        /// <summary>Copper per item: <c>Buy</c> is the price of the current <see cref="Prices"/> mode, <c>Order</c> the highest buy order, <c>Sell</c> the lowest sell listing; null when unpriced.</summary>
        public long? Buy, Order, Sell;
        /// <summary>Gold to buy what is left at <see cref="Buy"/> (0 if untradable or done).</summary>
        public double GoldLeft;
        /// <summary>Units in the player's open buy orders, and units waiting for pickup at the trading post. Shown only, in no other number.</summary>
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling = Newtonsoft.Json.DefaultValueHandling.Ignore)] public long OnOrder, ToCollect;
        /// <summary>"+N to collect" and "+N on order", one line each; empty without either.</summary>
        [Newtonsoft.Json.JsonIgnore] public string OrderText => string.Join("\n", new[]
        {
            ToCollect > 0 ? Loc.F("orders.toCollect", Text.N(ToCollect)) : null, OnOrder > 0 ? Loc.F("orders.onOrder", Text.N(OnOrder)) : null,
        }.Where(s => s != null));

        /// <summary>Whether <paramref name="query"/> is part of the shown or the English name, ignoring case; a blank one matches everything.</summary>
        public bool Matches(string query)
        {
            var q = query?.Trim();
            return string.IsNullOrEmpty(q) || Name.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0
                || Def.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
        }
        /// <summary>Warning when the item id in the data does not match the API's name.</summary>
        public string Check = "";
    }

    /// <summary>Progress of one achievement.</summary>
    public class AchRow
    {
        /// <summary>Achievement id.</summary>
        public int Id;
        /// <summary>Display name, kind ("gift", "weekly" or the data type) and achievement category name.</summary>
        public string Name, Type, Category;
        /// <summary>The name in the client's language for the screen; <see cref="Name"/> stays English for matching.</summary>
        [Newtonsoft.Json.JsonIgnore] public string Title => Names.Achievement(Id, Name);
        /// <summary>True when the achievement is complete.</summary>
        public bool Done;
        /// <summary>Progress count and the count that completes it.</summary>
        public long Current, Max;
        /// <summary>Times a repeatable achievement was completed.</summary>
        public int Repeated;
        /// <summary>Progress as text.</summary>
        public string Progress => Done ? Loc.T("views.done") : Current + "/" + Max;
    }

    /// <summary>The computed account picture shared by every tab.</summary>
    public class TrackerModel
    {
        /// <summary>A copy of the requirements this model was built from.</summary>
        public Req Req;
        /// <summary>Account data of the refresh.</summary>
        public AccountData Acc;
        /// <summary>Item details (icon, rarity, chat link), prices and currency icons from the same refresh.</summary>
        public Catalog Cat;
        /// <summary>Time of the refresh (UTC).</summary>
        public DateTime NowUtc;
        /// <summary>Time zone used for times shown to the player.</summary>
        public TimeZoneInfo Tz;
        /// <summary>The UTC reset day of the refresh, "yyyy-MM-dd".</summary>
        public string Day;
        /// <summary>The state kept between refreshes.</summary>
        public TrackerState State;
        /// <summary>Manual Done/Skip ticks of today.</summary>
        public IDictionary<string, string> Ticks;

        /// <summary>One row per material, in data order.</summary>
        public List<MaterialRow> Mats = new List<MaterialRow>();
        /// <summary>The rows of <see cref="Mats"/> by material key.</summary>
        public Dictionary<string, MaterialRow> ByKey = new Dictionary<string, MaterialRow>();
        /// <summary>Mastery achievement rows, open ones first.</summary>
        public List<AchRow> Ach = new List<AchRow>();
        /// <summary>Weekly achievement rows.</summary>
        public List<AchRow> Weekly = new List<AchRow>();
        /// <summary>Gift and collection achievements by lower-case name and by "#id".</summary>
        public Dictionary<string, AchRow> GiftAch = new Dictionary<string, AchRow>();
        /// <summary>Slots of the pieces already crafted (see <see cref="Tracker.Owned"/>).</summary>
        public HashSet<string> Crafted = new HashSet<string>();
        /// <summary>Slots whose Arcanum collection is done, and the <see cref="PieceCollection.DoneKey"/> of each done collection.</summary>
        public HashSet<string> CollectionDone = new HashSet<string>();
        /// <summary>Counts of the items and currencies that "since reset" tasks watch, keyed "item:ID" / "wallet:ID".</summary>
        public Dictionary<string, long> Snapshot = new Dictionary<string, long>();
        /// <summary>Levels trained in the Astral Ward and Heart of the Obscure masteries (0 when none).</summary>
        public int AstralWardTrained, HeartOfObscureTrained;
        /// <summary>Tier 2 (Suffused Obsidian) runes, Runestone and achievement progress.</summary>
        public Suffused.State T2 = new Suffused.State();
        /// <summary>Variant skins of the weight (Glorious Hero's, Mistforged); empty when the set has none.</summary>
        public List<Variants.State> Variants = new List<Variants.State>();
        /// <summary>The "Suffused (tier 2)" / "Variant skins" setting: off hides the tier 2 Today rows and the tier 2 and variant info. Set on the UI thread before the tabs show the model.</summary>
        public bool ShowSuffused = true;
        /// <summary>Built from the saved account read (<see cref="SavedAccount"/>) while the API is read again: the Today tab waits for live data.</summary>
        public bool Saved;
        /// <summary>"Farm more than one legendary set": on the first set's model, the models of the others from the same read, in list order (<see cref="Tracker.BuildAll"/>); else empty.</summary>
        public readonly List<TrackerModel> More = new List<TrackerModel>();
        /// <summary>The models of the sets before this one in the list, in list order (<see cref="Tracker.BuildAll"/>); empty for the first. Not saved.</summary>
        [Newtonsoft.Json.JsonIgnore] public readonly List<TrackerModel> Ahead = new List<TrackerModel>();
        /// <summary>This model, then <see cref="More"/>.</summary>
        public IEnumerable<TrackerModel> All => new[] { this }.Concat(More);
        /// <summary>The first tracked set's model, whose <see cref="All"/> is the whole list; this model for the first set.</summary>
        [Newtonsoft.Json.JsonIgnore] public TrackerModel First => Ahead.Count > 0 ? Ahead[0] : this;
        /// <summary>Place in the list of tracked sets, 0 for the first. Only the first set's pieces get Farm first and Omit ticks.</summary>
        public int Place;
        /// <summary>The sets that take materials before this one ("set/Weight,..."); "" for the first.</summary>
        public string After = "";
        /// <summary>"set/Weight" of this model, or "set/Weight/item", as in <see cref="TrackedSet.Key"/>.</summary>
        public string Key => OmitList.Key(Req.Set.Id, Req.Row);
        /// <summary>Slot of the "farm first" piece: it takes materials before the others. Null or unknown = craft order; ignored with <see cref="SinglePiece"/>. Set like <see cref="ShowSuffused"/>.</summary>
        public string FirstPiece;
        /// <summary>The "Farm a single piece" setting: the Pieces tab shows its "Farm only this piece" tick. Set like <see cref="ShowSuffused"/>.</summary>
        public bool SinglePiece;
        /// <summary>Slot of the "farm only this piece" piece once <see cref="Tracker.Focus"/> applied it; null = the whole set.</summary>
        public string OnlyPiece;
        /// <summary>Slots ticked "Omit this piece": left out of every need, progress, collection and tip, as if crafted. Set like <see cref="ShowSuffused"/>.</summary>
        public HashSet<string> Omitted = new HashSet<string>();
        /// <summary>Recipe materials that no tracked piece uses, set by <see cref="Tracker.Focus"/>: every tab leaves them out. Finished ones of a tracked piece are not in here.</summary>
        public HashSet<string> Unwanted = new HashSet<string>();
        /// <summary>Whether the tabs show material <paramref name="key"/>: a tracked piece uses it, or it belongs to no recipe.</summary>
        public bool Shows(string key) => !Unwanted.Contains(key);
        /// <summary>Whether <paramref name="p"/> is tracked: not omitted, or the "farm only this piece" piece when there is one.</summary>
        public bool Tracks(Piece p) => OnlyPiece != null ? p.Slot == OnlyPiece : !Omitted.Contains(p.Slot);
        /// <summary>The Pieces tab is hidden for this model (<see cref="OmitList.HidesPieces"/>): Materials shows the picked item on top. Set like <see cref="ShowSuffused"/>.</summary>
        public bool PiecesHidden;
        /// <summary>True when every piece is crafted or omitted: this weight has nothing left to farm.</summary>
        public bool NothingToCraft => Req.Pieces.All(p => Crafted.Contains(p.Slot) || Omitted.Contains(p.Slot));
        /// <summary>Why the tabs are empty with <see cref="NothingToCraft"/>: nothing picked yet, or every tracked piece is made.</summary>
        public string NothingText => Req.Pieces.All(p => Omitted.Contains(p.Slot)) ? Loc.T("tabs.nothingPicked") : Loc.T("tabs.allMade");
        /// <summary>This weight's day snapshots, newest first; the first is today's (this update).</summary>
        public List<DaySnapshot> Days = new List<DaySnapshot>();
        /// <summary>
        /// The days before this set's first own snapshot that the shared records hold amounts of this set's materials for, newest first
        /// (<see cref="DaySnapshot.Shared"/>): the History tab lists them, without progress.
        /// </summary>
        [Newtonsoft.Json.JsonIgnore] public List<DaySnapshot> SharedDays = new List<DaySnapshot>();
        /// <summary>Material key -> how many the whole account holds now, as <see cref="AmountDay.V"/> counts it.</summary>
        [Newtonsoft.Json.JsonIgnore] public Dictionary<string, long> Raw = new Dictionary<string, long>();
    }

    /// <summary>
    /// Which tabs of the left menu have something to show, from the same rows the tabs draw. A tab is left out only when it is empty for
    /// every set of <see cref="Listed"/>. While none of those sets has a piece picked, the tabs stay: they say what to pick.
    /// </summary>
    public static class TabContent
    {
        /// <summary>
        /// The sets the menu follows: every tracked set with "Unify all tracked legendary tabs", else the one picked in the dropdown
        /// (<paramref name="pick"/>, a <see cref="TrackerModel.Key"/>; the first when null or gone).
        /// </summary>
        public static List<TrackerModel> Listed(TrackerModel model, string pick, bool unify) => unify && model.More.Count > 0
            ? model.All.ToList()
            : new List<TrackerModel> { model.More.FirstOrDefault(m => m.Key == pick) ?? model };

        private static bool Any(IList<TrackerModel> models, Func<TrackerModel, bool> has) =>
            models.All(m => m.Req.Pieces.All(p => m.Omitted.Contains(p.Slot))) || models.Any(has);

        /// <summary>Timegate Plan: a timegate row.</summary>
        public static bool Timegates(IList<TrackerModel> models) => Any(models, m => Views.TimegateRows(m).Count > 0);

        /// <summary>Requirements: an unlock, an Arcanum collection or an item collection.</summary>
        public static bool Requirements(IList<TrackerModel> models) => Any(models, m =>
        {
            var of = new List<TrackerModel> { m };
            return Unified.Unlocks(of).Count > 0 || Unified.Arcanum(of).Count > 0 || Unified.Collections(of).Count > 0;
        });

        /// <summary>Materials: a material row.</summary>
        public static bool Materials(IList<TrackerModel> models) => Any(models, m => Unified.Mats(new[] { m }).Count > 0);

        /// <summary>Craft &amp; Forge: a recipe under a tracked piece (under any piece when none is tracked).</summary>
        public static bool Craft(IList<TrackerModel> models) => Any(models, m =>
        {
            var tracked = m.Req.Pieces.Where(p => !m.Omitted.Contains(p.Slot)).ToList();
            return (tracked.Count > 0 ? tracked : m.Req.Pieces).Any(p => RecipeTree.Counted(m.Req, p).Parts.Count > 0);
        });

        /// <summary>Pieces: several sets shown at once, or one that has something to compare (<see cref="OmitList.HidesPieces"/>).</summary>
        public static bool Pieces(IList<TrackerModel> models) => models.Count > 1 || !OmitList.HidesPieces(models[0].Req, models[0].Omitted, false);

        /// <summary>The sets the Map Gifts tab counts: those with map gifts that have a gift row; none = no tab.</summary>
        public static List<TrackerModel> MapGifts(IList<TrackerModel> models)
        {
            var gifts = models.Where(m => m.Req.Set.Has("map_gifts")).ToList();
            return gifts.Count > 0 && Views.MapGifts(gifts).Count > 0 ? gifts : new List<TrackerModel>();
        }
    }
}
