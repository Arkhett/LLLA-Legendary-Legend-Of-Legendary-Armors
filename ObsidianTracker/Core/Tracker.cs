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
            Names.Use(cat, req);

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

            // crafted pieces: in the legendary armory, or seen elsewhere while the armory answer is old
            // Only the tracked weight counts: pieces of the other two weights are ignored.
            var armoryNames = acc.ArmoryIds.Select(id => cat.Items.Get(id)).Where(i => i != null)
                .Where(i => Text.Lower(i.Name).Contains(Text.Lower(req.Set.PieceWord)) && i.WeightClass == req.Weight).Select(i => Text.Lower(i.Name)).ToList();
            foreach (var p in req.Pieces)
                if ((p.ItemId != 0 && acc.ArmoryIds.Contains(p.ItemId)) ||
                    (req.SlotWords.TryGetValue(p.Slot, out var word) && armoryNames.Any(a => a.Contains(word))) ||
                    state.SeePiece(req.Weight, p.Slot, Owned(acc, p), nowUtc)) M.Crafted.Add(p.Slot);
            foreach (var s in req.ArcanumSlots)
            {
                var a = M.GiftAch.Get(Text.Lower(s.Value.Collection));
                // the slot's Arcanum is sold only after its collection, so one held (or a piece of that slot crafted) means it is done
                var arcanum = s.Value.Collection == null ? 0 : req.Forge.Where(f => f.Slot == s.Key && f.ItemId != 0 && f.Name != null && f.Name.EndsWith(s.Value.Collection)).Select(f => f.ItemId).FirstOrDefault();
                if ((a != null && a.Done) || (arcanum != 0 && acc.Items.Get(arcanum) > 0) || M.Crafted.Contains(s.Key)) M.CollectionDone.Add(s.Key);
            }

            // material needs from the per-piece recipe (the whole set less omitted pieces: state and history record that)
            var need = Needs(req, M.Crafted, M.Omitted, M.CollectionDone, null, Held(acc), out var bomKeys);
            var whole = Needs(req, M.Crafted, M.Omitted, M.CollectionDone, null, null, out _);
            foreach (var m in req.Materials) if (bomKeys.Contains(m.Key)) m.Need = need.Get(m.Key);

            // materials: have, left, prices
            foreach (var m in req.Materials)
            {
                var h = HaveOf(acc, m.Kind, m.Id, m.Name, cat.Items);
                var pending = Containers.Pending(acc, m.Key);
                foreach (var p in m.Plus ?? new List<MaterialPlus>())
                {
                    var units = PlusUnits(req, M, acc, p);
                    h += units * p.Mult;
                    var boxed = p.Kind == "item" ? Containers.Parts(acc, p.Id) : 0;
                    if (boxed > 0) pending += (PlusUnits(req, M, acc, p, boxed) - units) * p.Mult;
                }
                var covered = bomKeys.Contains(m.Key) ? whole.Get(m.Key) - need.Get(m.Key) : 0;
                var row = new MaterialRow { Def = m, Need = m.Need, SetNeed = m.Need, Have = h, Left = Math.Max(0, m.Need - h), Pending = pending,
                                            Covered = covered, SetCovered = covered, Shown = cat.LocalNames?.Get(m.Kind + ":" + m.Id) ?? (m.Kind == "name" ? Names.Find(m.Name) : null) };
                var pr = m.Kind == "item" ? cat.Prices.Get(m.Id) : null;
                row.Tradable = pr != null;
                row.Order = pr?.Buy;
                row.Sell = pr?.Sell;
                row.Buy = Prices.Pick(row.Order, row.Sell);
                row.Pct = PctOf(row);
                row.GoldLeft = row.Buy.HasValue && row.Buy != 0 && row.Left != 0 ? Text.Gold(row.Left * row.Buy.Value) : 0;
                if (m.Kind == "item")
                {
                    var info = cat.Items.Get(m.Id);
                    if (info?.Name == null) row.Check = Loc.T("item.check.unknown");
                    else if (Text.Lower(info.Name) != Text.Lower(m.Name)) row.Check = Loc.F("item.check.name", info.Name);
                }
                M.Mats.Add(row);
                M.ByKey[m.Key] = row;
            }
            // every piece crafted or omitted: the set-wide materials drop to 0 as well
            if (M.NothingToCraft) Focus(M, null);

            // since-reset baseline and history
            M.Snapshot = Snapshot(acc, req);
            state.Record(M.Day, M.Snapshot, M.Mats, Text.Gold(acc.Wallet.Get(1)), nowUtc, req.Weight, M.Crafted);
            PriceHistory.Record(state.Prices, M.Day, M.Mats);
            M.Ticks = state.TicksFor(M.Day);
            M.AstralWardTrained = acc.Masteries.TryGetValue(37, out var aw) ? aw + 1 : 0;
            M.HeartOfObscureTrained = acc.Masteries.TryGetValue(38, out var hoo) ? hoo + 1 : 0;
            M.T2 = req.Set.Has("suffused") ? Suffused.From(acc, cat, req.Weight, req.Set, Spare(acc, M.Mats), M.Crafted.Count > 0) : new Suffused.State();
            M.Variants = req.Set.Has("variants") ? Core.Variants.From(acc, req.Weight, req.Set) : new List<Variants.State>();

            // day snapshot for the History tab; the model keeps its own list, so the UI never reads the state while an update writes it
            History.LookBack(M, state);
            state.RecordDay(History.Snapshot(M));
            M.Days = History.Days(state.Daily, req.Weight);
            return M;
        }

        /// <summary>
        /// True when the account shows <paramref name="p"/> outside the legendary armory, whose answer the API renews only once an hour:
        /// worn by a character, or in bags, bank or shared slots.
        /// </summary>
        public static bool Owned(AccountData acc, Piece p) =>
            p.ItemId != 0 && (acc.Equipped.Contains(p.ItemId) || acc.Items.Get(p.ItemId) > 0);

        /// <summary>
        /// The account as the vendors see it (Suffused Runestone and Tincture, Mystic Clovers, Provisioner Tokens): each item and wallet count of a
        /// material row lowered by what the armor still needs of it (<see cref="MaterialRow.SetNeed"/>), so they spend only the spare. Made parts
        /// and unopened containers held cover the need first; counts outside the rows stay whole.
        /// </summary>
        public static AccountData Spare(AccountData acc, IEnumerable<MaterialRow> mats)
        {
            var items = new Dictionary<int, long>(acc.Items);
            var wallet = new Dictionary<int, long>(acc.Wallet);
            var reserve = new Dictionary<(bool, int), long>();
            foreach (var r in mats ?? Enumerable.Empty<MaterialRow>())
            {
                if (r.Def.InfoOnly || r.Def.Id == 0 || (r.Def.Kind != "item" && r.Def.Kind != "wallet")) continue;
                var w = r.Def.Kind == "wallet";
                var raw = (w ? acc.Wallet : acc.Items).Get(r.Def.Id);
                var k = (w, r.Def.Id);
                reserve[k] = reserve.Get(k) + Math.Max(0, r.SetNeed - (r.Have + r.Pending - raw));
            }
            foreach (var x in reserve)
            {
                var pool = x.Key.Item1 ? wallet : items;
                pool[x.Key.Item2] = Math.Max(0, pool.Get(x.Key.Item2) - x.Value);
            }
            return acc.WithCounts(items, wallet);
        }

        /// <summary>
        /// Material needs of the pieces still to craft and not omitted, or of <paramref name="only"/> alone; <paramref name="bomKeys"/> gets every key
        /// any piece's recipe uses, so a material the focus leaves out drops to 0 instead of keeping its set need.
        /// The made gifts held in <paramref name="held"/> (see <see cref="Held"/>) go to the counted pieces in craft order and are used up there.
        /// </summary>
        private static Dictionary<string, long> Needs(Req req, ICollection<string> crafted, ICollection<string> omitted, ICollection<string> collectionDone, Piece only,
            IDictionary<int, long> held, out HashSet<string> bomKeys)
        {
            bomKeys = new HashSet<string>();
            var need = new Dictionary<string, long>();
            foreach (var p in req.Pieces)
            {
                foreach (var x in PieceParts(req, p, new HashSet<string>())) bomKeys.Add(x.Key);
                if (crafted.Contains(p.Slot) || omitted.Contains(p.Slot) || (only != null && p != only)) continue;
                foreach (var x in PieceParts(req, p, collectionDone, held)) need[x.Key] = need.Get(x.Key) + x.Qty;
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
            var setNeed = Needs(M.Req, M.Crafted, M.Omitted, M.CollectionDone, null, Held(M.Acc), out var bomKeys);
            var need = only == null ? setNeed : Needs(M.Req, M.Crafted, M.Omitted, M.CollectionDone, only, Held(M.Acc), out _);
            // the same without the made parts held: the difference is what those parts already hold
            var setWhole = Needs(M.Req, M.Crafted, M.Omitted, M.CollectionDone, null, null, out _);
            var whole = only == null ? setWhole : Needs(M.Req, M.Crafted, M.Omitted, M.CollectionDone, only, null, out _);
            var none = M.NothingToCraft;
            foreach (var row in M.Mats)
            {
                if (bomKeys.Contains(row.Def.Key))
                {
                    row.SetNeed = setNeed.Get(row.Def.Key);
                    row.Need = row.Def.Need = need.Get(row.Def.Key);
                    row.SetCovered = setWhole.Get(row.Def.Key) - row.SetNeed;
                    row.Covered = whole.Get(row.Def.Key) - row.Need;
                }
                else if (row.Def.Need == 0) continue;
                // A set-wide material (outside the piece recipes) keeps its data amount until no piece is left to craft.
                else row.Need = row.SetNeed = none ? 0 : row.Def.Need;
                row.Left = Math.Max(0, row.Need - row.Have);
                row.Pct = PctOf(row);
                row.GoldLeft = row.Buy.HasValue && row.Buy != 0 && row.Left != 0 ? Text.Gold(row.Left * row.Buy.Value) : 0;
            }
        }

        /// <summary>
        /// Parts of one piece, in recipe order; the Arcanum unlock parts are dropped once that slot's collection is done.
        /// With <paramref name="held"/> (item id -> count held, see <see cref="Held"/>) a made gift already held covers its whole
        /// sub-tree: only the units still to make count their parts, and the held units used are taken out of <paramref name="held"/>.
        /// </summary>
        public static List<BomPart> PieceParts(Req req, Piece p, ICollection<string> collectionDone, IDictionary<int, long> held = null)
        {
            var tracked = new HashSet<string>(req.Materials.Where(m => !m.InfoOnly).Select(m => m.Key));
            var parts = new List<BomPart>();
            // Each tracked leaf, labelled with the top part it goes into and the made part right above it ("12 Amalgamated ...").
            void Leaf(RecipeNode gift, RecipeNode parent, RecipeNode n, long mult)
            {
                if (n.Key == null || !tracked.Contains(n.Key)) return;
                var via = parent == gift ? null : (parent.Qty > 1 ? parent.Qty + " " : "") + parent.Name;
                var row = parts.FirstOrDefault(x => x.Gift == gift.Name && x.Key == n.Key && x.Via == via);
                if (row != null) row.Qty += mult;
                else parts.Add(new BomPart { Gift = gift.Name, Key = n.Key, Qty = mult, Via = via });
            }
            var slot = req.ArcanumSlots.TryGetValue(p.Slot ?? "", out var s) ? s : null;
            foreach (var gift in RecipeTree.Counted(req, p).Parts) RecipeTree.Walk(gift, gift, gift.Qty, held, (n, parent, mult) => Leaf(gift, parent, n, mult));
            if (!collectionDone.Contains(p.Slot))
            {
                var unlock = req.UnlockCommon.Concat(slot?.Parts ?? new List<BomPart>()).ToList();
                // A made part of the unlock already held ("Gift of ...", Purified Rift Essence) covers its share of the parts listed under it.
                // Parts of one made part can sit under several Via texts ("2 Purified Rift Essence (50 each)"): they share it by item id.
                int IdOf(BomPart x) => x.Via == null ? 0 : x.ViaId != 0 ? x.ViaId : x.Via.StartsWith("Gift of") ? RecipeTree.ForgeId(req.Forge, x.Via) : 0;
                var share = new Dictionary<int, (long Of, long Used)>();
                foreach (var x in unlock)
                {
                    var id = IdOf(x);
                    if (held == null || id == 0 || share.ContainsKey(id) || !held.TryGetValue(id, out var h) || h <= 0) continue;
                    var of = ViaCount(x.Via);
                    var use = Math.Min(h, of);
                    held[id] = h - use;
                    share[id] = (of, use);
                }
                foreach (var x in unlock)
                {
                    if (!share.TryGetValue(IdOf(x), out var sh)) { parts.Add(x); continue; }
                    var qty = x.Qty * (sh.Of - sh.Used) / sh.Of;
                    if (qty > 0) parts.Add(new BomPart { Gift = x.Gift, Key = x.Key, Via = x.Via, ViaId = x.ViaId, Qty = qty });
                }
            }
            return parts;
        }

        /// <summary>
        /// Two armors farmed at once: a copy of <paramref name="acc"/> without what the first armor's model <paramref name="first"/> takes
        /// (for each material, the held amount up to its need). The second armor is built from this copy, so materials go to the first
        /// armor first. The main item or currency gives first, then the further holdings (<see cref="Material.Plus"/>) in their order.
        /// A holding several materials count (Amalgamated Rift Essence, in all four rift rows) is taken once, as many as the first armor
        /// can use, and each of those rows counts it. What is still short then takes the unopened containers that give it (<see cref="Containers"/>).
        /// </summary>
        public static AccountData Reserve(AccountData acc, TrackerModel first)
        {
            var left = new AccountData
            {
                Wallet = new Dictionary<int, long>(acc.Wallet), Items = new Dictionary<int, long>(acc.Items), Where = acc.Where, Crafting = acc.Crafting,
                Masteries = acc.Masteries, MasteryTotals = acc.MasteryTotals, ArmoryIds = acc.ArmoryIds, MapChests = acc.MapChests, Skins = acc.Skins, Equipped = acc.Equipped, Pvp = acc.Pvp,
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
            // Shared holdings: as many as every row that counts them can use (the fewest rows' need decides), taken once up front.
            var shared = first.Mats.SelectMany(r => (r.Def.Plus ?? new List<MaterialPlus>()).Select(p => (Row: r, Plus: p)))
                .GroupBy(x => (x.Plus.Kind, x.Plus.Id)).Where(g => g.Count() > 1).ToList();
            var sharedUsed = new Dictionary<(string, int), long>();
            var opened = new Dictionary<int, long>();
            foreach (var g in shared)
            {
                var use = Math.Min(Of(g.Key.Kind).Get(g.Key.Id), g.Min(x => (x.Row.Need + Math.Max(1, x.Plus.Mult) - 1) / Math.Max(1, x.Plus.Mult)));
                if (use > 0)
                {
                    Of(g.Key.Kind)[g.Key.Id] -= use;
                    sharedUsed[g.Key] = use;
                }
                if (g.Key.Kind != "item") continue;
                // containers that give the shared part: opened once for all its rows, as many as the row that is shortest needs
                var units = g.Max(x => Math.Min(Math.Max(0, x.Row.Need - x.Row.Have), x.Row.Pending - Containers.Pending(acc, x.Row.Key)) is var gap && gap > 0
                    ? (gap + Math.Max(1, x.Plus.Mult) - 1) / Math.Max(1, x.Plus.Mult) : 0);
                foreach (var c in Containers.All.Where(c => c.Item == g.Key.Id && c.Each > 0))
                {
                    var before = left.Items.Get(c.Id);
                    units = Take(left.Items, c.Id, c.Each, units);
                    var n = before - left.Items.Get(c.Id);
                    if (n > 0) opened[c.Id] = n;
                }
            }
            foreach (var row in first.Mats)
            {
                var want = Math.Min(row.Have, row.Need);
                var m = row.Def;
                var plus = m.Plus ?? new List<MaterialPlus>();
                foreach (var p in plus) if (sharedUsed.TryGetValue((p.Kind, p.Id), out var su)) want = Math.Max(0, want - su * Math.Max(1, p.Mult));
                if (m.Kind == "name")
                    foreach (var id in left.Items.Keys.ToList().Where(id => first.Cat.Items.TryGetValue(id, out var i) && Text.Lower(i.Name) == Text.Lower(m.Name)))
                        want = Take(left.Items, id, 1, want);
                else if (m.Kind == "wallet" || m.Kind == "item") want = Take(Of(m.Kind), m.Id, 1, want);
                foreach (var p in plus) if (!sharedUsed.ContainsKey((p.Kind, p.Id)) && !shared.Any(g => g.Key == (p.Kind, p.Id))) want = Take(Of(p.Kind), p.Id, Math.Max(1, p.Mult), want);
                // what the holdings leave short comes from the containers the first armor counts as pending
                var shortBy = Math.Max(0, row.Need - row.Have);
                foreach (var c in Containers.All.Where(c => c.Key == m.Key && c.Each > 0))
                    shortBy = Take(left.Items, c.Id, c.Each, Math.Max(0, shortBy - opened.Get(c.Id) * c.Each));
            }
            // the made gifts held that the first armor's pieces use (see PieceParts)
            var gifts = Held(acc);
            Needs(first.Req, first.Crafted, first.Omitted, first.CollectionDone, first.Req.Pieces.FirstOrDefault(p => p.Slot == first.OnlyPiece), gifts, out _);
            foreach (var kv in gifts)
            {
                var used = acc.Items.Get(kv.Key) - kv.Value;
                if (used > 0) left.Items[kv.Key] = Math.Max(0, left.Items.Get(kv.Key) - used);
            }
            return left;
        }

        /// <summary>
        /// How many of a further holding (<see cref="Material.Plus"/>) count. A made part of the recipe tree (Amalgamated Rift Essence)
        /// counts only up to how many the pieces still to craft make of it: beyond that its materials are locked inside it, and the
        /// other uses of the same material (the Purified Rift Essence of the unlocks) cannot take them.
        /// <paramref name="boxed"/>: units still inside unopened containers, counted on top of the ones held.
        /// </summary>
        private static long PlusUnits(Req req, TrackerModel M, AccountData acc, MaterialPlus p, long boxed = 0)
        {
            var held = HaveOf(acc, p.Kind, p.Id, null, null) + boxed;
            if (p.Kind != "item" || held <= 0) return held;
            long inTree = 0, used = 0;
            void Count(RecipeNode n, long mult)
            {
                if (n.ItemId == p.Id && n.Made.Any()) { inTree += mult; return; }
                foreach (var x in n.Made) Count(x, mult * x.Qty);
            }
            foreach (var piece in req.Pieces)
            {
                var before = inTree;
                foreach (var x in RecipeTree.Counted(req, piece).Made) Count(x, x.Qty);
                if (!M.Crafted.Contains(piece.Slot) && !M.Omitted.Contains(piece.Slot)) used += inTree - before;
            }
            return inTree == 0 ? held : Math.Min(held, used);
        }

        /// <summary>How many made parts a <see cref="BomPart.Via"/> names: its leading number ("2 Purified Rift Essence" = 2), else 1.</summary>
        private static long ViaCount(string via)
        {
            var i = 0;
            while (i < via.Length && char.IsDigit(via[i])) i++;
            return i > 0 && i < via.Length && via[i] == ' ' && long.TryParse(via.Substring(0, i), out var n) && n > 0 ? n : 1;
        }

        /// <summary>Share of <see cref="MaterialRow.Full"/> held, made parts held included; 1 with no need.</summary>
        public static double PctOf(MaterialRow row) => row.Full != 0 ? Math.Min(1, (double)row.Got / row.Full) : 1;

        /// <summary>A copy of the items held (item id -> count), for <see cref="PieceParts"/> to take the made gifts held from.</summary>
        public static Dictionary<int, long> Held(AccountData acc) =>
            acc?.Items != null ? new Dictionary<int, long>(acc.Items) : new Dictionary<int, long>();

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
