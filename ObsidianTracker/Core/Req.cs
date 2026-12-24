// Requirements data of one armor weight: targets, recipes, tasks and their JSON loading.
// Read from a set's req.json; used by the tracker, the views and the recipe tree.
using System.Collections.Generic;
using System.Linq;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

namespace LLLA.Core
{
    /// <summary>Targets, recipes and task texts for one armor weight (Data/&lt;set&gt;/req.json, see <see cref="Load"/>).</summary>
    public class Req
    {
        /// <summary>Armor weight of this data: Light, Medium or Heavy.</summary>
        public string Weight = "Light";
        /// <summary>Crafting discipline that makes this weight at rating 500 (light: Tailor).</summary>
        public string Discipline = "Tailor";
        /// <summary>Tracked materials and currencies.</summary>
        public List<Material> Materials = new List<Material>();
        /// <summary>Mastery achievements read from the account and shown as quick wins.</summary>
        public List<MasteryAch> MasteryAchievements = new List<MasteryAch>();
        /// <summary>The armor pieces of this weight.</summary>
        public List<Piece> Pieces = new List<Piece>();
        /// <summary>One-time tasks listed on the overview until done.</summary>
        public List<OneTime> OneTime = new List<OneTime>();
        /// <summary>Daily and weekly tasks of the Today tab.</summary>
        public List<TodayTask> Today = new List<TodayTask>();
        /// <summary>Collection unlock parts every slot takes besides its own <see cref="ArcanumSlot.Parts"/>; needed until that slot's collection is done.</summary>
        public List<BomPart> UnlockCommon = new List<BomPart>();
        /// <summary>Achievement category ids whose achievements count as gift and collection achievements.</summary>
        public List<int> MapGiftCategories = new List<int>();
        /// <summary>Map currency gifts with their ways to obtain them.</summary>
        public List<MapGift> MapGifts = new List<MapGift>();
        /// <summary>Collection unlock data by piece slot.</summary>
        public Dictionary<string, ArcanumSlot> ArcanumSlots = new Dictionary<string, ArcanumSlot>();
        /// <summary>One-time unlock requirements checked on the overview.</summary>
        public List<RequiredUnlock> RequiredUnlocks = new List<RequiredUnlock>();
        /// <summary>Slow or time-gated resources for the Timegate Plan.</summary>
        public List<Timegate> Timegates = new List<Timegate>();
        /// <summary>Word in the legendary item name that identifies each slot (light: crown, mantle, ...).</summary>
        public Dictionary<string, string> SlotWords = new Dictionary<string, string>();
        /// <summary>
        /// Sets made in the Mystic Forge from a precursor and gifts (Envoy, PvP, WvW): the parts every piece takes besides its
        /// precursor (<see cref="Piece.PrecursorId"/>), as a tree. Empty for Obsidian, whose tree is built in <see cref="RecipeTree"/>.
        /// </summary>
        public List<ForgeNode> Forge = new List<ForgeNode>();

        /// <summary>True when a Today task shows ranked league pips (type "league"), which needs the optional pvp permission.</summary>
        [JsonIgnore] public bool ReadsPvp => Today.Any(t => t.Auto?.Type == "league");
        /// <summary>Achievement categories read live on every update: those of Today tasks of type "category".</summary>
        [JsonIgnore] public IEnumerable<int> LiveCategories => Today.Where(t => t.Auto?.Type == "category").Select(t => t.Auto.Id).Distinct();

        /// <summary>The set this data belongs to; set by the loader, not part of the JSON.</summary>
        [JsonIgnore] public SetDef Set = SetDef.Obsidian();

        /// <summary>Serializer settings of every data file: snake_case names, unknown members ignored, nulls skipped.</summary>
        public static readonly JsonSerializerSettings JsonSettings = new JsonSerializerSettings
        {
            ContractResolver = new DefaultContractResolver { NamingStrategy = new SnakeCaseNamingStrategy() },
            MissingMemberHandling = MissingMemberHandling.Ignore,
            // The data uses null for "none" (e.g. a material without an item id); keep the field defaults.
            NullValueHandling = NullValueHandling.Ignore,
        };

        /// <summary>Reads a <see cref="Req"/> from JSON text as is; weight markers are not resolved (see <see cref="Load"/>).</summary>
        public static Req Parse(string json) => JsonConvert.DeserializeObject<Req>(json, JsonSettings);

        /// <summary>Marker of a value that differs by weight in req.json: {"$weight": {"light": ..., "medium": ..., "heavy": ...}}.</summary>
        private const string WeightMark = "$weight";

        /// <summary>
        /// The requirements of one weight from a set's req.json. The file holds the three weights once: every value that
        /// differs between them (weight name, discipline, slot words, piece ids, a few texts) sits under a <see cref="WeightMark"/>.
        /// </summary>
        public static Req Load(Stream stream, string weight)
        {
            JToken root;
            using (var reader = new StreamReader(stream))
            using (var json = new JsonTextReader(reader) { DateParseHandling = DateParseHandling.None })
                root = JToken.ReadFrom(json);
            return Resolve(root, weight.ToLowerInvariant()).ToObject<Req>(JsonSerializer.Create(JsonSettings));
        }

        /// <summary>A copy of <paramref name="node"/> with every weight marker replaced by the value for <paramref name="weight"/>.</summary>
        public static JToken Resolve(JToken node, string weight)
        {
            switch (node)
            {
                case JObject o when o.Count == 1 && o[WeightMark] is JObject byWeight:
                    return Resolve(byWeight[weight] ?? JValue.CreateNull(), weight);
                case JObject o:
                    var copy = new JObject();
                    foreach (var p in o.Properties()) copy[p.Name] = Resolve(p.Value, weight);
                    return copy;
                case JArray a:
                    return new JArray(a.Select(v => Resolve(v, weight)));
                default:
                    return node.DeepClone();
            }
        }

        /// <summary>Deep copy, so per-refresh changes (material needs) never touch the loaded targets.</summary>
        public Req Clone()
        {
            var r = Parse(JsonConvert.SerializeObject(this, JsonSettings));
            r.Set = Set;
            return r;
        }
    }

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
    /// <summary>One armor piece of a weight.</summary>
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
    }
    /// <summary>A one-time task.</summary>
    public class OneTime
    {
        /// <summary>Text of the task.</summary>
        public string Task;
        /// <summary>Key of its automatic check ("astral", "craft"); null when there is none.</summary>
        public string Auto;
    }

    /// <summary>One daily or weekly task of the Today tab.</summary>
    public class TodayTask
    {
        /// <summary>Task id; Period ("Daily" or "Weekly"); title; key of the material it feeds; texts of the row and its tooltip; wiki link; and up to three waypoint codes with their names.</summary>
        public string Id, Period, Task, Mat, Get, NeedAll, Where, How, Link, Takes, TimeNote, Wp, WpName, Wp2, Wp2Name, Wp3, Wp3Name;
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
        /// <summary>Type selects the rule ("runestone", "tincture", "mapchest", "gain", "league", "gifts", "weekly", "category", "achievements"); Kind and <see cref="Id"/> name the watched wallet or item of "gain"; Mapchest is the prefix of the map chest id; Pick names what the chest gives.</summary>
        public string Type, Kind, Mapchest, Pick;
        /// <summary>Wallet or item id of "gain"; achievement category id of "category".</summary>
        public int Id;
        /// <summary>Smallest gain, or number of achievements, that completes the task; null or 0 uses the default.</summary>
        public long? Min;
        /// <summary>Lower-case fragments of an achievement category name that select the achievements of a "weekly" task.</summary>
        public List<string> Match;
        /// <summary>
        /// Type "category": <see cref="Id"/> is an achievement category read live, whose current achievements count
        /// (a category that lists only the achievements of the day). Type "achievements": the achievement ids that count (read from the account); <see cref="Min"/> of them, or all, must be done.</summary>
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
    /// One step of a forge set's recipe tree: a tracked material (<see cref="Key"/>, a leaf) or a made part with its own
    /// <see cref="Parts"/>. <see cref="Where"/> and <see cref="Note"/> are shown in the Craft &amp; Forge tab as for Obsidian.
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
        /// <summary>When set, the node is used only for pieces of this <see cref="Piece.Type"/> ("magic", "might") or <see cref="Piece.Slot"/>.</summary>
        public string Type, Slot;
        /// <summary>Placeholder for the piece slot's collection unlock (<see cref="Req.ArcanumSlots"/>); nothing when the slot has none.</summary>
        public bool Unlock;
        /// <summary>The parts this one is made from.</summary>
        public List<ForgeNode> Parts = new List<ForgeNode>();

        /// <summary>True when the node applies to <paramref name="piece"/> (its slot and type filters match).</summary>
        public bool Fits(Piece piece) =>
            (Slot == null || Slot == piece.Slot) && (Type == null || (Type == "might") == (piece.Type == "might"));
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
    }
}
