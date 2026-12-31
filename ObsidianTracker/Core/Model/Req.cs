// Loads the requirements of one armor weight from a set's req.json.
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
        /// <summary>Armor weight of this data: Light, Medium or Heavy, or <see cref="SetDef.NoWeight"/> for a weightless set.</summary>
        public string Weight = "Light";
        /// <summary>Crafting discipline that makes this weight at rating 500 (light: Tailor).</summary>
        public string Discipline = "Tailor";
        /// <summary>Tracked materials and currencies.</summary>
        public List<Material> Materials = new List<Material>();
        /// <summary>Mastery achievements read from the account and shown as quick wins.</summary>
        public List<MasteryAch> MasteryAchievements = new List<MasteryAch>();
        /// <summary>The pieces of the set in this weight.</summary>
        public List<Piece> Pieces = new List<Piece>();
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
        /// <summary>Collections a piece takes, in order: several per piece, each with its own parts (trinkets and back items).</summary>
        public List<PieceCollection> Collections = new List<PieceCollection>();
        /// <summary>Written only when there are any (Newtonsoft looks this up by name).</summary>
        public bool ShouldSerializeCollections() => Collections.Count > 0;
        /// <summary>The collections of <paramref name="p"/>; copies of one item share them, so only the first copy has any.</summary>
        public IEnumerable<PieceCollection> CollectionsOf(Piece p) => Collections.Where(c => p.Nth <= 1 && (c.Slot == p.Slot || (c.Slot != null && c.Slot == p.Group)));
        /// <summary>Steps of <see cref="Collections"/> that a daily achievement or a map's dailies favour (<see cref="Core.DailySteps"/>).</summary>
        public List<DailyStep> DailySteps = new List<DailyStep>();
        /// <summary>Written only when there are any (Newtonsoft looks this up by name).</summary>
        public bool ShouldSerializeDailySteps() => DailySteps.Count > 0;
        /// <summary>The maps with daily achievements of their own.</summary>
        public List<DailyMap> DailyMaps = new List<DailyMap>();
        /// <summary>Written only when there are any (Newtonsoft looks this up by name).</summary>
        public bool ShouldSerializeDailyMaps() => DailyMaps.Count > 0;
        /// <summary>Achievement category ids that hold the day's achievements for <see cref="DailySteps"/> and <see cref="DailyMaps"/>; read live, a failed read only hides those rows.</summary>
        public List<int> DailyCategories = new List<int>();
        /// <summary>Written only when there are any (Newtonsoft looks this up by name).</summary>
        public bool ShouldSerializeDailyCategories() => DailyCategories.Count > 0;
        /// <summary>One-time unlock requirements checked on the overview.</summary>
        public List<RequiredUnlock> RequiredUnlocks = new List<RequiredUnlock>();
        /// <summary>Slow or time-gated resources for the Timegate Plan.</summary>
        public List<Timegate> Timegates = new List<Timegate>();
        /// <summary>Word in the legendary item name that identifies each slot (light: crown, mantle, ...).</summary>
        public Dictionary<string, string> SlotWords = new Dictionary<string, string>();
        /// <summary>
        /// The parts every piece takes besides its precursor (<see cref="Piece.PrecursorId"/>), as a tree; <see cref="RecipeTree"/>
        /// builds each piece's recipe from it.
        /// </summary>
        public List<ForgeNode> Forge = new List<ForgeNode>();

        /// <summary>True when a Today task shows ranked league pips (type "league"), which needs the optional pvp permission.</summary>
        [JsonIgnore] public bool ReadsPvp => Today.Any(t => t.Auto?.Type == "league");
        /// <summary>True when a Today task is done by a raid kill (type "raid"), or a daily step depends on one.</summary>
        [JsonIgnore] public bool ReadsRaids => Today.Any(t => t.Auto?.Type == "raid") || DailySteps.Any(s => s.Auto?.Type == "raid");
        /// <summary>Achievement categories read live on every update: those of Today tasks of type "category".</summary>
        [JsonIgnore] public IEnumerable<int> LiveCategories => Today.Where(t => t.Auto?.Type == "category").Select(t => t.Auto.Id).Distinct();

        /// <summary>The set this data belongs to; set by the loader, not part of the JSON.</summary>
        [JsonIgnore] public SetDef Set = SetDef.Obsidian();

        /// <summary>The one item this data is tracked for (<see cref="TrackedSet.Piece"/>): the others are left out (<see cref="OmitList.Omitted"/>). Null = the whole set.</summary>
        [JsonIgnore] public string Only { get; private set; }
        /// <summary><see cref="Weight"/>, or "Weight/item" with <see cref="Only"/>: tells the rows of one set apart in the history and the lists.</summary>
        [JsonIgnore] public string Row => Only == null ? Weight : Weight + "/" + Only;
        /// <summary>The same data for the item <paramref name="item"/> alone (null = the whole set); the lists are shared, not copied.</summary>
        public Req For(string item)
        {
            var r = (Req)MemberwiseClone();
            r.Only = item;
            return r;
        }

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
            r.Only = Only;
            return r;
        }
    }
}
