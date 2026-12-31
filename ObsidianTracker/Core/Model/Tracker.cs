// Builds the account model (TrackerModel) of one refresh: materials, achievements, pieces and needs.
// The model feeds the Views and every tab.
using System;
using System.Collections.Generic;
using System.Linq;

namespace LLLA.Core
{
    /// <summary>Computes the <see cref="TrackerModel"/> of a refresh and the helpers it uses.</summary>
    public static partial class Tracker
    {
        /// <summary>
        /// Computes the model from one refresh's data and records the refresh in <paramref name="state"/>.
        /// <paramref name="plan"/> must already have had <see cref="AchievementPlan.ResolveWeeklies"/> called.
        /// For a set that counts what others leave (<see cref="BuildAll"/>), <paramref name="full"/> is the whole account, for the gains since reset, and
        /// <paramref name="after"/> names the sets before it.
        /// </summary>
        public static TrackerModel Build(Req loaded, AccountData acc, Catalog cat, AchievementPlan plan, TrackerState state,
            DateTime nowUtc, TimeZoneInfo tz, string firstPiece = null, ICollection<string> omitted = null,
            AccountData full = null, string after = "")
        {
            var req = loaded.Clone();
            var M = new TrackerModel { Req = req, Acc = acc, Cat = cat, NowUtc = nowUtc, Tz = tz, Day = Time.UtcDay(nowUtc), State = state, FirstPiece = firstPiece, After = after };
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
                if ((p.ItemId != 0 && acc.ArmoryCount(p.ItemId) >= Math.Max(1, p.Nth)) ||
                    (req.SlotWords.TryGetValue(p.Slot, out var word) && armoryNames.Any(a => a.Contains(word))) ||
                    state.SeePiece(req.Weight, p.Slot, Owned(acc, p), nowUtc)) M.Crafted.Add(p.Slot);
            foreach (var s in req.ArcanumSlots)
            {
                var a = M.GiftAch.Get(Text.Lower(s.Value.Collection));
                // the slot's Arcanum is sold only after its collection, so one held (or a piece of that slot crafted) means it is done
                var arcanum = s.Value.Collection == null ? 0 : req.Forge.Where(f => f.Slot == s.Key && f.ItemId != 0 && f.Name != null && f.Name.EndsWith(s.Value.Collection)).Select(f => f.ItemId).FirstOrDefault();
                if ((a != null && a.Done) || (arcanum != 0 && acc.Items.Get(arcanum) > 0) || M.Crafted.Contains(s.Key)) M.CollectionDone.Add(s.Key);
            }
            // a collection of a made piece must be done, even when the API does not say so
            foreach (var p in req.Pieces)
                foreach (var c in req.CollectionsOf(p))
                    if (M.Crafted.Contains(p.Slot) || M.GiftAch.Get(c.DoneKey)?.Done == true) M.CollectionDone.Add(c.DoneKey);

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
                if (m.Kind == "item")
                {
                    row.OnOrder = acc.OnOrder?.Get(m.Id) ?? 0;
                    row.ToCollect = acc.ToCollect?.Get(m.Id) ?? 0;
                }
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
            M.Snapshot = Snapshot(full ?? acc, req);
            state.Record(M.Day, M.Snapshot, M.Mats, Text.Gold(acc.Wallet.Get(1)), nowUtc, req.Row, M.Crafted, after);
            // recorded into a copy, so the UI never reads prices while an update writes them; older prices are not today's
            if (cat.OldPricesUtc == null)
            {
                var prices = new Dictionary<string, Dictionary<string, long>>(state.Prices);
                PriceHistory.Record(prices, M.Day, M.Mats);
                state.Prices = prices;
            }
            // the plain account counts all sets share: a set tracked later shows the days before it and measures a pace at once
            var account = full ?? acc;
            foreach (var m in req.Materials) M.Raw[m.Key] = HaveOf(account, m.Kind, m.Id, m.Name, cat.Items);
            state.Shared.RecordAmounts(M.Day, Time.ToUnixMs(nowUtc), Text.Gold(account.Wallet.Get(1)), req.Materials, M.Raw);
            M.Ticks = state.TicksFor(M.Day);
            M.AstralWardTrained = acc.Masteries.TryGetValue(37, out var aw) ? aw + 1 : 0;
            M.HeartOfObscureTrained = acc.Masteries.TryGetValue(38, out var hoo) ? hoo + 1 : 0;
            M.T2 = req.Set.Has("suffused") ? Suffused.From(acc, cat, req.Weight, req.Set, Spare(acc, M.Mats), M.Crafted.Count > 0) : new Suffused.State();
            M.Variants = req.Set.Has("variants") ? Core.Variants.From(acc, req.Weight, req.Set) : new List<Variants.State>();

            // day snapshot for the History tab; the model keeps its own list, so the UI never reads the state while an update writes it
            History.LookBack(M, state);
            state.RecordDay(History.Snapshot(M));
            M.Days = History.Days(state.Daily, req.Row);
            M.SharedDays = History.SharedDays(state.Shared, M);
            return M;
        }

        /// <summary>Share of <see cref="MaterialRow.Full"/> held, made parts held included; 1 with no need.</summary>
        public static double PctOf(MaterialRow row) => row.Full != 0 ? Math.Min(1, (double)row.Got / row.Full) : 1;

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

        /// <summary>Item ids whose names/weights a refresh needs: armory entries, material items (all account items when a material is matched by name) and the items of the daily steps.</summary>
        public static IEnumerable<int> ItemIdsToFetch(Req req, AccountData acc)
        {
            var ids = req.Materials.Where(m => m.Kind == "item" && m.Id != 0).Select(m => m.Id);
            if (req.Materials.Any(m => m.Kind == "name")) ids = ids.Concat(acc.Items.Keys);
            return acc.ArmoryIds.Concat(ids).Concat(RecipeTree.ItemIds(req)).Concat(req.DailySteps.Where(s => s.Item != 0).Select(s => s.Item)).Distinct();
        }

        /// <summary>Item ids that need trading post prices.</summary>
        public static IEnumerable<int> PriceIds(Req req) =>
            req.Materials.Where(m => m.Kind == "item" && m.Id != 0).Select(m => m.Id).Concat(RecipeTree.PricedIds()).Distinct();
    }
}
