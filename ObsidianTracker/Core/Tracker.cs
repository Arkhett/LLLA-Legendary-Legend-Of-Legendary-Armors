// Builds the account model (TrackerModel) of one refresh: materials, achievements, pieces and needs.
// The model feeds the Views and every tab.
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
        /// <summary>Share held of the need, 0 to 1.</summary>
        public double Pct;
        /// <summary>True when the trading post has a price for the item.</summary>
        public bool Tradable;
        /// <summary>Copper per item: <c>Buy</c> is the price of the current <see cref="Prices"/> mode, <c>Order</c> the highest buy order, <c>Sell</c> the lowest sell listing; null when unpriced.</summary>
        public long? Buy, Order, Sell;
        /// <summary>Gold to buy what is left at <see cref="Buy"/> (0 if untradable or done).</summary>
        public double GoldLeft;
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
        /// <summary>True when the achievement is complete.</summary>
        public bool Done;
        /// <summary>Progress count and the count that completes it.</summary>
        public long Current, Max;
        /// <summary>Times a repeatable achievement was completed.</summary>
        public int Repeated;
        /// <summary>Progress as text.</summary>
        public string Progress => Done ? "done" : Current + "/" + Max;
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
        /// <summary>Slots of the pieces already in the legendary armory.</summary>
        public HashSet<string> Crafted = new HashSet<string>();
        /// <summary>Slots whose collection achievement is done.</summary>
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
        /// <summary>"Farm more than one legendary armor": the second armor's model from the same read, built from what this one leaves; null otherwise.</summary>
        public TrackerModel Second;
        /// <summary>This is the second armor's model (another model's <see cref="Second"/>): its pieces get no Farm first or Omit ticks.</summary>
        public bool IsSecond;
        /// <summary>Slot of the "farm first" piece: it takes materials before the others. Null or unknown = craft order; ignored with <see cref="SinglePiece"/>. Set like <see cref="ShowSuffused"/>.</summary>
        public string FirstPiece;
        /// <summary>The "Farm a single piece" setting: the Pieces tab shows its "Farm only this piece" tick. Set like <see cref="ShowSuffused"/>.</summary>
        public bool SinglePiece;
        /// <summary>Slot of the "farm only this piece" piece once <see cref="Tracker.Focus"/> applied it; null = the whole set.</summary>
        public string OnlyPiece;
        /// <summary>Slots ticked "Omit this piece": left out of every need, progress, collection and tip, as if crafted. Set like <see cref="ShowSuffused"/>.</summary>
        public HashSet<string> Omitted = new HashSet<string>();
        /// <summary>True when every piece is crafted or omitted: this weight has nothing left to farm.</summary>
        public bool NothingToCraft => Req.Pieces.All(p => Crafted.Contains(p.Slot) || Omitted.Contains(p.Slot));
        /// <summary>This weight's day snapshots, newest first; the first is today's (this update).</summary>
        public List<DaySnapshot> Days = new List<DaySnapshot>();
    }

    /// <summary>Computes the <see cref="TrackerModel"/> of a refresh and the helpers it uses.</summary>
    public static class Tracker
    {
        /// <summary>
        /// Computes the model from one refresh's data and records the refresh in <paramref name="state"/>.
        /// <paramref name="plan"/> must already have had <see cref="AchievementPlan.ResolveWeeklies"/> called.
        /// </summary>
        public static TrackerModel Build(Req loaded, AccountData acc, Catalog cat, AchievementPlan plan, TrackerState state,
            DateTime nowUtc, TimeZoneInfo tz, string firstPiece = null, ICollection<string> omitted = null)
        {
            var req = loaded.Clone();
            var M = new TrackerModel { Req = req, Acc = acc, Cat = cat, NowUtc = nowUtc, Tz = tz, Day = Time.UtcDay(nowUtc), State = state, FirstPiece = firstPiece };
            if (omitted != null) M.Omitted.UnionWith(omitted);

            // achievements
            AchRow Row(int aid, string name, string type)
            {
                var p = cat.AchProgress.Get(aid);
                var d = cat.AchDefs.Get(aid) ?? new AchDef();
                var mx = d.LastTierCount ?? 1;
                if (mx == 0) mx = 1;
                return new AchRow
                {
                    Id = aid, Name = name ?? d.Name ?? aid.ToString(), Type = type, Done = p != null && p.Done,
                    Current = p?.Current ?? 0, Max = p?.Max is long pm && pm != 0 ? pm : mx, Repeated = p?.Repeated ?? 0
                };
            }
            M.Ach = req.MasteryAchievements.Select(a => Row(a.Id, a.Name, a.Type)).OrderBy(a => a.Done ? 1 : 0).ToList();
            foreach (var aid in plan.GiftIds)
            {
                var r = Row(aid, null, "gift");
                M.GiftAch[Text.Lower(r.Name)] = r;
                M.GiftAch["#" + aid] = r;
            }
            M.Weekly = plan.WeeklyCategory.Select(kv => { var w = Row(kv.Key, null, "weekly"); w.Category = kv.Value; return w; }).ToList();

            // crafted pieces, from the legendary armory
            // Only the tracked weight counts: pieces of the other two weights are ignored.
            var armoryNames = acc.ArmoryIds.Select(id => cat.Items.Get(id)).Where(i => i != null)
                .Where(i => Text.Lower(i.Name).Contains(Text.Lower(req.Set.PieceWord)) && i.WeightClass == req.Weight).Select(i => Text.Lower(i.Name)).ToList();
            foreach (var p in req.Pieces)
                if ((p.ItemId != 0 && acc.ArmoryIds.Contains(p.ItemId)) ||
                    (req.SlotWords.TryGetValue(p.Slot, out var word) && armoryNames.Any(a => a.Contains(word)))) M.Crafted.Add(p.Slot);
            foreach (var s in req.ArcanumSlots)
            {
                var a = M.GiftAch.Get(Text.Lower(s.Value.Collection));
                if (a != null && a.Done) M.CollectionDone.Add(s.Key);
            }

            // material needs from the per-piece recipe (the whole set less omitted pieces: state and history record that)
            var need = Needs(req, M.Crafted, M.Omitted, M.CollectionDone, null, out var bomKeys);
            foreach (var m in req.Materials) if (bomKeys.Contains(m.Key)) m.Need = need.Get(m.Key);

            // materials: have, left, prices
            foreach (var m in req.Materials)
            {
                var h = HaveOf(acc, m.Kind, m.Id, m.Name, cat.Items);
                foreach (var p in m.Plus ?? new List<MaterialPlus>()) h += HaveOf(acc, p.Kind, p.Id, null, null) * p.Mult;
                var row = new MaterialRow { Def = m, Need = m.Need, SetNeed = m.Need, Have = h, Left = Math.Max(0, m.Need - h), Pending = Containers.Pending(acc, m.Key),
                                            Shown = cat.LocalNames?.Get(m.Kind + ":" + m.Id) };
                var pr = m.Kind == "item" ? cat.Prices.Get(m.Id) : null;
                row.Tradable = pr != null;
                row.Order = pr?.Buy;
                row.Sell = pr?.Sell;
                row.Buy = Prices.Pick(row.Order, row.Sell);
                row.Pct = m.Need != 0 ? Math.Min(1, (double)h / m.Need) : 1;
                row.GoldLeft = row.Buy.HasValue && row.Buy != 0 && row.Left != 0 ? Text.Gold(row.Left * row.Buy.Value) : 0;
                if (m.Kind == "item")
                {
                    var info = cat.Items.Get(m.Id);
                    if (info?.Name == null) row.Check = "ID check: unknown id";
                    else if (Text.Lower(info.Name) != Text.Lower(m.Name)) row.Check = "ID check: API says '" + info.Name + "'";
                }
                M.Mats.Add(row);
                M.ByKey[m.Key] = row;
            }
            // every piece crafted or omitted: the set-wide materials drop to 0 as well
            if (M.NothingToCraft) Focus(M, null);

            // since-reset baseline and history
            M.Snapshot = Snapshot(acc, req);
            state.Record(M.Day, M.Snapshot, M.Mats, Text.Gold(acc.Wallet.Get(1)), nowUtc);
            PriceHistory.Record(state.Prices, M.Day, M.Mats);
            M.Ticks = state.TicksFor(M.Day);
            M.AstralWardTrained = acc.Masteries.TryGetValue(37, out var aw) ? aw + 1 : 0;
            M.HeartOfObscureTrained = acc.Masteries.TryGetValue(38, out var hoo) ? hoo + 1 : 0;
            M.T2 = req.Set.Has("suffused") ? Suffused.From(acc, cat, req.Weight, req.Set) : new Suffused.State();
            M.Variants = req.Set.Has("variants") ? Core.Variants.From(acc, req.Weight, req.Set) : new List<Variants.State>();

            // day snapshot for the History tab; the model keeps its own list, so the UI never reads the state while an update writes it
            state.RecordDay(History.Snapshot(M));
            M.Days = History.Days(state.Daily, req.Weight);
            return M;
        }

        /// <summary>
        /// Material needs of the pieces still to craft and not omitted, or of <paramref name="only"/> alone; <paramref name="bomKeys"/> gets every key
        /// any piece's recipe uses, so a material the focus leaves out drops to 0 instead of keeping its set need.
        /// </summary>
        private static Dictionary<string, long> Needs(Req req, ICollection<string> crafted, ICollection<string> omitted, ICollection<string> collectionDone, Piece only, out HashSet<string> bomKeys)
        {
            bomKeys = new HashSet<string>();
            var need = new Dictionary<string, long>();
            foreach (var p in req.Pieces)
            {
                foreach (var x in PieceParts(req, p, new HashSet<string>())) bomKeys.Add(x.Key);
                if (crafted.Contains(p.Slot) || omitted.Contains(p.Slot) || (only != null && p != only)) continue;
                foreach (var x in PieceParts(req, p, collectionDone)) need[x.Key] = need.Get(x.Key) + x.Qty;
            }
            return need;
        }

        /// <summary>
        /// "Farm a single piece": every recipe material's need, left, % and gold become those of piece <paramref name="slot"/> alone,
        /// so all tabs and the HUD strip follow that piece. Null, unknown, crafted or omitted = the whole set again.
        /// Also applies <see cref="TrackerModel.Omitted"/> to the set need, and drops the set-wide materials to 0 once nothing is left to craft. Safe to call again on the same model (UI thread).
        /// </summary>
        public static void Focus(TrackerModel M, string slot)
        {
            var only = string.IsNullOrEmpty(slot) ? null : M.Req.Pieces.FirstOrDefault(p => p.Slot == slot && !M.Crafted.Contains(p.Slot) && !M.Omitted.Contains(p.Slot));
            M.OnlyPiece = only?.Slot;
            var setNeed = Needs(M.Req, M.Crafted, M.Omitted, M.CollectionDone, null, out var bomKeys);
            var need = only == null ? setNeed : Needs(M.Req, M.Crafted, M.Omitted, M.CollectionDone, only, out _);
            var none = M.NothingToCraft;
            foreach (var row in M.Mats)
            {
                if (bomKeys.Contains(row.Def.Key))
                {
                    row.SetNeed = setNeed.Get(row.Def.Key);
                    row.Need = row.Def.Need = need.Get(row.Def.Key);
                }
                else if (row.Def.Need == 0) continue;
                // A set-wide material (outside the piece recipes) keeps its data amount until no piece is left to craft.
                else row.Need = row.SetNeed = none ? 0 : row.Def.Need;
                row.Left = Math.Max(0, row.Need - row.Have);
                row.Pct = row.Need != 0 ? Math.Min(1, (double)row.Have / row.Need) : 1;
                row.GoldLeft = row.Buy.HasValue && row.Buy != 0 && row.Left != 0 ? Text.Gold(row.Left * row.Buy.Value) : 0;
            }
        }

        /// <summary>Parts of one piece, in recipe order; the Arcanum unlock parts are dropped once that slot's collection is done.</summary>
        public static List<BomPart> PieceParts(Req req, Piece p, ICollection<string> collectionDone)
        {
            var tracked = new HashSet<string>(req.Materials.Where(m => !m.InfoOnly).Select(m => m.Key));
            var parts = new List<BomPart>();
            // Each tracked leaf, labelled with the top part it goes into and the made part right above it ("12 Amalgamated ...").
            void Walk(RecipeNode gift, RecipeNode parent, RecipeNode n, long mult)
            {
                var made = n.Made.ToList();
                if (made.Count > 0) { foreach (var x in made) Walk(gift, n, x, mult * x.Qty); return; }
                if (n.Key == null || !tracked.Contains(n.Key)) return;
                var via = parent == gift ? null : (parent.Qty > 1 ? parent.Qty + " " : "") + parent.Name;
                var row = parts.FirstOrDefault(x => x.Gift == gift.Name && x.Key == n.Key && x.Via == via);
                if (row != null) row.Qty += mult;
                else parts.Add(new BomPart { Gift = gift.Name, Key = n.Key, Qty = mult, Via = via });
            }
            foreach (var gift in RecipeTree.For(req, p).Parts) Walk(gift, gift, gift, gift.Qty);
            if (!collectionDone.Contains(p.Slot))
                parts.AddRange(req.UnlockCommon.Concat(req.ArcanumSlots.TryGetValue(p.Slot ?? "", out var s) ? s.Parts : new List<BomPart>()));
            return parts;
        }

        /// <summary>
        /// Two armors farmed at once: a copy of <paramref name="acc"/> without what the first armor's model <paramref name="first"/> takes
        /// (for each material, the held amount up to its need). The second armor is built from this copy, so materials go to the first
        /// armor first. The main item or currency gives first, then the further holdings (<see cref="Material.Plus"/>) in their order.
        /// </summary>
        public static AccountData Reserve(AccountData acc, TrackerModel first)
        {
            var left = new AccountData
            {
                Wallet = new Dictionary<int, long>(acc.Wallet), Items = new Dictionary<int, long>(acc.Items), Where = acc.Where, Crafting = acc.Crafting,
                Masteries = acc.Masteries, MasteryTotals = acc.MasteryTotals, ArmoryIds = acc.ArmoryIds, MapChests = acc.MapChests, Skins = acc.Skins, Pvp = acc.Pvp,
            };
            // Takes up to "want" units from one holding worth "mult" units each; returns the units still wanted.
            long Take(Dictionary<int, long> from, int id, long mult, long want)
            {
                if (want <= 0 || !from.TryGetValue(id, out var held) || held <= 0) return want;
                var n = Math.Min(held, (want + mult - 1) / mult);
                from[id] = held - n;
                return Math.Max(0, want - n * mult);
            }
            Dictionary<int, long> Of(string kind) => kind == "wallet" ? left.Wallet : left.Items;
            foreach (var row in first.Mats)
            {
                var want = Math.Min(row.Have, row.Need);
                var m = row.Def;
                if (m.Kind == "name")
                    foreach (var id in left.Items.Keys.ToList().Where(id => first.Cat.Items.TryGetValue(id, out var i) && Text.Lower(i.Name) == Text.Lower(m.Name)))
                        want = Take(left.Items, id, 1, want);
                else if (m.Kind == "wallet" || m.Kind == "item") want = Take(Of(m.Kind), m.Id, 1, want);
                foreach (var p in m.Plus ?? new List<MaterialPlus>()) want = Take(Of(p.Kind), p.Id, Math.Max(1, p.Mult), want);
            }
            return left;
        }

        /// <summary>How many the account has: a currency, an item id, or (kind "name") every item with that name.</summary>
        public static long HaveOf(AccountData acc, string kind, int id, string name, IDictionary<int, ItemInfo> names)
        {
            if (kind == "wallet") return acc.Wallet.Get(id);
            if (kind == "item") return acc.Items.Get(id);
            if (kind == "name" && names != null)
                return acc.Items.Where(kv => names.TryGetValue(kv.Key, out var i) && Text.Lower(i.Name) == Text.Lower(name)).Sum(kv => kv.Value);
            return 0;
        }

        /// <summary>Counts of everything a "gain since reset" task watches.</summary>
        public static Dictionary<string, long> Snapshot(AccountData acc, Req req)
        {
            var s = new Dictionary<string, long>();
            foreach (var t in req.Today)
            {
                var a = t.Auto;
                if (a?.Type == "gain") s[a.Kind + ":" + a.Id] = a.Kind == "wallet" ? acc.Wallet.Get(a.Id) : acc.Items.Get(a.Id);
            }
            return s;
        }

        /// <summary>Item ids whose names/weights a refresh needs: armory entries and material items (all account items when a material is matched by name).</summary>
        public static IEnumerable<int> ItemIdsToFetch(Req req, AccountData acc)
        {
            var ids = req.Materials.Where(m => m.Kind == "item" && m.Id != 0).Select(m => m.Id);
            if (req.Materials.Any(m => m.Kind == "name")) ids = ids.Concat(acc.Items.Keys);
            return acc.ArmoryIds.Concat(ids).Concat(RecipeTree.ItemIds(req)).Distinct();
        }

        /// <summary>Item ids that need trading post prices.</summary>
        public static IEnumerable<int> PriceIds(Req req) =>
            req.Materials.Where(m => m.Kind == "item" && m.Id != 0).Select(m => m.Id).Concat(RecipeTree.PricedIds()).Distinct();
    }
}
