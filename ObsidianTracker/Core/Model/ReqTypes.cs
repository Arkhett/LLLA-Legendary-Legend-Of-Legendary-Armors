// The entries of req.json: materials, pieces, tasks, forge tree, map gifts, unlocks and timegates.
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;

namespace LLLA.Core
{
    /// <summary>One tracked material or currency: its key, name, how it is counted and how much of it the set needs.</summary>
    public class Material
    {
        /// <summary>Key used across the data; display name; Kind ("item", "wallet" or "name"; see <see cref="Tracker.HaveOf"/>); tab group; and texts shown in tooltips (what it is used for, how to get it).</summary>
        public string Key, Name, Kind, Group, UsedFor, How;
        /// <summary>Item id or wallet currency id, by <see cref="Kind"/>.</summary>
        public int Id;
        /// <summary>Amount the set needs; set from the recipes on each refresh for materials a recipe uses.</summary>
        public long Need;
        /// <summary>True for a row shown for information only: not counted in needs, sums or surplus.</summary>
        public bool InfoOnly;
        /// <summary>Further holdings that count toward this material, each worth <see cref="MaterialPlus.Mult"/> of it; null when none.</summary>
        public List<MaterialPlus> Plus;

        /// <summary>A copy of this material with another <see cref="UsedFor"/>; the copy shares <see cref="Plus"/>.</summary>
        public Material WithUsedFor(string usedFor)
        {
            var c = (Material)MemberwiseClone();
            c.UsedFor = usedFor;
            return c;
        }
    }

    /// <summary>A further holding that counts toward a material.</summary>
    public class MaterialPlus
    {
        /// <summary>Kind of holding.</summary>
        public string Kind;
        /// <summary>Id of the holding.</summary>
        public int Id;
        /// <summary>Units of the material one of the holding is worth.</summary>
        public long Mult;
    }

    /// <summary>A tracked mastery achievement.</summary>
    public class MasteryAch
    {
        /// <summary>Achievement id.</summary>
        public int Id;
        /// <summary>Display name.</summary>
        public string Name;
        /// <summary>Mastery type.</summary>
        public string Type;
    }

    /// <summary>One piece of a set in one weight.</summary>
    public class Piece
    {
        /// <summary>Craft order, lowest first.</summary>
        public int Order;
        /// <summary>Slot name, gift name and type (for example "might" or "magic", see <see cref="ForgeNode.Fits"/>).</summary>
        public string Slot, Gift, Type;
        /// <summary>The legendary piece item id of this weight; 0 when unknown (then the armory is matched by slot word).</summary>
        public int ItemId;
        /// <summary>Forge sets: name of the precursor this piece is made from (ascended or refined piece).</summary>
        public string Precursor;
        /// <summary>Forge sets: item id of the precursor.</summary>
        public int PrecursorId;
        /// <summary>Recipe group shared by several pieces, matched by <see cref="ForgeNode.Slot"/> like the slot itself; null when the piece has none.</summary>
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)] public string Group;
        /// <summary>Which copy of <see cref="ItemId"/> this piece is, from 1: it is made when the account has that many. 0 counts as 1.</summary>
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)] public int Nth;
        /// <summary>Item name, the place it is made and the note about it; null uses the names, place and note of the set.</summary>
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)] public string Name, Where, Note;
    }

    /// <summary>One daily or weekly task of the Today tab.</summary>
    public class TodayTask
    {
        /// <summary>Task id; Period ("Daily", "Weekly" or "Repeatable": no limit, never counted as open); title; key of the material it feeds; texts of the row and its tooltip; wiki link; and up to three waypoint codes with their names.</summary>
        public string Id, Period, Task, Mat, Get, NeedAll, Where, How, Link, Takes, TimeNote, Wp, WpName, Wp2, Wp2Name, Wp3, Wp3Name;
        /// <summary>Keys of further materials the task feeds besides <see cref="Mat"/>; null when none.</summary>
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)] public List<string> Also;
        /// <summary>The slot whose collections the task also advances: it stays open until they are done; null when none.</summary>
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)] public string Collections;
        /// <summary>Short reward line for the Today tab; <see cref="Get"/> is the long form shown in the tooltip.</summary>
        public string Reward;
        /// <summary>How the task is read from the account; null when it is marked by hand.</summary>
        public TaskAuto Auto;
        /// <summary>Start times of the timed events of the task; null for "any time" tasks.</summary>
        public List<ScheduleEntry> Schedule;
        /// <summary>GW2 map ids where the task is done; the Today tab marks the task when the player is on one of them.</summary>
        public List<int> Maps;

        /// <summary>True when <paramref name="mapId"/> is one of <see cref="Maps"/>.</summary>
        public bool IsOn(int mapId) => Maps != null && Maps.Contains(mapId);
    }

    /// <summary>How a Today task is read from the account.</summary>
    public class TaskAuto
    {
        /// <summary>Type selects the rule ("runestone", "tincture", "mapchest", "gain", "league", "gifts", "weekly", "category", "achievements", "raid"); Kind and <see cref="Id"/> name the watched wallet or item of "gain"; Mapchest is the prefix of the map chest id; Pick names what the chest gives.</summary>
        public string Type, Kind, Mapchest, Pick;
        /// <summary>The /v2/raids encounter id of "raid"; null for the other types.</summary>
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)] public string Raid;
        /// <summary>Wallet or item id of "gain"; for "category", the id of an achievement category read live, whose current achievements count (it lists only those of the day).</summary>
        public int Id;
        /// <summary>Smallest gain, or number of achievements, that completes the task; null or 0 uses the default.</summary>
        public long? Min;
        /// <summary>Lower-case fragments of an achievement category name that select the achievements of a "weekly" task.</summary>
        public List<string> Match;
        /// <summary>Type "achievements": the achievement ids that count (read from the account); <see cref="Min"/> of them, or all, must be done.</summary>
        public List<int> Ids;
    }

    /// <summary>One repeating event of a timed task.</summary>
    public class ScheduleEntry
    {
        /// <summary>Event name.</summary>
        public string Name;
        /// <summary>First start, "HH:mm" UTC.</summary>
        public string Start;
        /// <summary>Minutes between starts.</summary>
        public int Every;
        /// <summary>Minutes the event stays running.</summary>
        public int Window;
    }

    /// <summary>One open-world, raid or fractal step of a collection, with the daily achievements that ask for the same thing.</summary>
    public class DailyStep
    {
        /// <summary>Unique key of the step ("5786", "3500_2").</summary>
        public string Key;
        /// <summary>Id of the achievement the step belongs to, or is itself when <see cref="Bit"/> is null.</summary>
        public int Ach;
        /// <summary>Index of the step in the achievement's list; null when the whole achievement is the step.</summary>
        public int? Bit;
        /// <summary>Id of the item the step gives, which names it; 0 when none.</summary>
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)] public int Item;
        /// <summary>Id of the collection (<see cref="PieceCollection.Id"/>) the step counts for.</summary>
        public int Parent;
        /// <summary>Heading it is listed under ("meta", "event", "raid", "fractal", "solo"); English name; what to do; map name; wiki link; waypoint code and name.</summary>
        public string Kind, Name, How, Where, Link, Wp, WpName;
        /// <summary>Daily achievements that ask for it, the best match first; null when none does.</summary>
        public List<int> Dailies;
        /// <summary>GW2 map ids where it is done; null for raids and fractals.</summary>
        public List<int> Maps;
        /// <summary>Start times; null when it is not on a timer.</summary>
        public List<ScheduleEntry> Schedule;
        /// <summary>Type "raid": the item is in the weekly bonus chest of that encounter, so a kill closes the step until the weekly reset; null for the others.</summary>
        public TaskAuto Auto;
    }

    /// <summary>The daily achievements of one map: the map counts as current while one of them is today's.</summary>
    public class DailyMap
    {
        /// <summary>GW2 map ids; daily achievement ids.</summary>
        public List<int> Maps = new List<int>(), Dailies = new List<int>();
    }

    /// <summary>One line of a piece's materials list.</summary>
    public class BomPart
    {
        /// <summary>The gift it goes into.</summary>
        public string Gift;
        /// <summary>The material key.</summary>
        public string Key;
        /// <summary>The made part it passes through ("2 Purified Rift Essence": how many, then the name); null when direct.</summary>
        public string Via;
        /// <summary>Item id of <see cref="Via"/> when it can be held ("via_id"): each one held covers its share of the parts. 0 = none ("Gift of ..." parts find theirs in the forge tree).</summary>
        public int ViaId;
        /// <summary>The amount.</summary>
        public long Qty;
    }

    /// <summary>
    /// One step of a set's recipe tree: a tracked material (<see cref="Key"/>, a leaf) or a made part with its own
    /// <see cref="Parts"/>. <see cref="Where"/> and <see cref="Note"/> are shown in the Craft &amp; Forge tab.
    /// </summary>
    public class ForgeNode
    {
        /// <summary>Name of a made part; key of a tracked material (leaf); where it is made or bought; note text.</summary>
        public string Name, Key, Where, Note;
        /// <summary>Item id for icon and name; 0 when none.</summary>
        public int ItemId;
        /// <summary>How many the parent takes.</summary>
        public long Qty = 1;
        /// <summary>Another way to get the parent (a vendor): shown, never counted in the parent's cost.</summary>
        public bool Alt;
        /// <summary>When set, the node is used only for pieces of this <see cref="Piece.Type"/> ("magic", "might"), or this <see cref="Piece.Slot"/> or <see cref="Piece.Group"/>.</summary>
        public string Type, Slot;
        /// <summary>Placeholder for the piece slot's collection unlock (<see cref="Req.ArcanumSlots"/>); nothing when the slot has none.</summary>
        public bool Unlock;
        /// <summary>The parts this one is made from.</summary>
        public List<ForgeNode> Parts = new List<ForgeNode>();

        /// <summary>True when the node applies to <paramref name="piece"/> (its slot and type filters match).</summary>
        public bool Fits(Piece piece) =>
            (Slot == null || Slot == piece.Slot || Slot == piece.Group) && (Type == null || (Type == "might") == (piece.Type == "might"));
    }

    /// <summary>One map currency gift: its material, the map and currency that pay for it, waypoints and ways to obtain it.</summary>
    public class MapGift
    {
        /// <summary>Material key of the gift; map name; material keys of the item and wallet currency that pay for it; waypoint codes and names.</summary>
        public string Key, Map, CurrencyItem, CurrencyWallet, Wp, WpName, Wp2, Wp2Name;
        /// <summary>The ways to obtain the gift (achievements, vendor, loops).</summary>
        public List<MapGiftMethod> Methods = new List<MapGiftMethod>();
    }

    /// <summary>One way to obtain a map gift.</summary>
    public class MapGiftMethod
    {
        /// <summary>Method name; lantern achievement name (Ach) or one-time achievement name (AchName); price item; texts shown in its tooltip; wiki link.</summary>
        public string Name, Ach, AchName, PriceItem, Cost, Repeat, Rec, How, Link;
        /// <summary>Achievement id; lantern count; vendor price in currency items; each null when not used.</summary>
        public int? AchId, Lanterns, Price;
        /// <summary>True for the vendor method.</summary>
        public bool Vendor;
    }

    /// <summary>Collection unlock of one slot.</summary>
    public class ArcanumSlot
    {
        /// <summary>Collection achievement name.</summary>
        public string Collection;
        /// <summary>Boss of the unlock.</summary>
        public string Boss;
        /// <summary>Where it is done.</summary>
        public string Where;
        /// <summary>Parts the unlock takes.</summary>
        public List<BomPart> Parts = new List<BomPart>();
    }

    /// <summary>One collection achievement on the way to a piece.</summary>
    public class PieceCollection
    {
        /// <summary>Achievement id.</summary>
        public int Id;
        /// <summary>English name, the slot or group (<see cref="Piece.Group"/>) it belongs to, where it is started, and the guide topic that covers it.</summary>
        public string Name, Slot, Where, Topic;
        /// <summary>Tracked materials the collection takes; needed until it is done.</summary>
        public List<BomPart> Parts = new List<BomPart>();
        /// <summary>Its entry in <see cref="TrackerModel.CollectionDone"/>, next to the slot names there.</summary>
        [JsonIgnore] public string DoneKey => "#" + Id;
    }

    /// <summary>A one-time requirement.</summary>
    public class RequiredUnlock
    {
        /// <summary>Text of the requirement.</summary>
        public string What;
        /// <summary>Key of the check that reads it; "none" marks a note with no status.</summary>
        public string Check;
        /// <summary>Wiki search text for the row's Wiki button; null: taken from <see cref="What"/>; "" hides the button.</summary>
        public string Wiki;
        /// <summary>"recommended" for an unlock that only saves time or materials; null or anything else: required.</summary>
        public string Tier;
        /// <summary>Slots or groups (<see cref="Piece.Group"/>) of the items it is for; null: the whole set.</summary>
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)] public List<string> Pieces;
        /// <summary>True for a note: the API reads nothing and nobody ticks it, so the row shows no status.</summary>
        [JsonIgnore] public bool Info => Check == "none";
        /// <summary>True when the set can be finished without it: the row goes under "Recommended unlocks".</summary>
        [JsonIgnore] public bool Recommended => Tier == "recommended";
    }

    /// <summary>A time-gated resource.</summary>
    public class Timegate
    {
        /// <summary>Material key.</summary>
        public string Key;
        /// <summary>Text about the limit.</summary>
        public string Gate;
        /// <summary>Further text about the limit.</summary>
        public string Extra;
        /// <summary>Text about what else competes for the resource.</summary>
        public string Competes;
        /// <summary>Hard daily cap; null when none.</summary>
        public double? PerDay;
        /// <summary>
        /// A weekly vendor cap on part of the need, in units of the material: <see cref="PerWeek"/> units a week go through it, for at most
        /// <see cref="WeeklyPart"/> units (Orrax: 20 Shards of Mistburned Barrens a week at 3 Ruin Shards each = 60 a week, for 300 of them). Null when none.
        /// </summary>
        public double? PerWeek, WeeklyPart;
    }
}
