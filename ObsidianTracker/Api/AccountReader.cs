// Account reader: one refresh's worth of account data, game data and prices from the GW2 API.
// The refresh loop calls it; the tracker turns its snapshot into the model the window shows.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Gw2Sharp.WebApi;
using Gw2Sharp.WebApi.Exceptions;
using Gw2Sharp.WebApi.V2;
using CommercePrices = Gw2Sharp.WebApi.V2.Models.CommercePrices;
using Newtonsoft.Json;
using LLLA.Core;

namespace LLLA.Api
{
    /// <summary>What one refresh read: the account, the game data around it and the resolved achievement plan.</summary>
    internal sealed class AccountSnapshot
    {
        /// <summary>Wallet, items by place, crafting, masteries, armory, map chests, skins and PvP league.</summary>
        public AccountData Account;
        /// <summary>Achievement categories, definitions and progress, item details, prices and currency icons.</summary>
        public Catalog Catalog;
        /// <summary>Which achievements the set's requirements map to, weeklies resolved.</summary>
        public AchievementPlan Plan;
        /// <summary>The second tracked armor's plan when two are farmed at once (same read, its own achievements); else null.</summary>
        public AchievementPlan Plan2;
        /// <summary>When the API made the newest account answer: the time of this update for the parts that are read live.</summary>
        public DateTime DataUtc;
        /// <summary>The parts the API renews only every few minutes, soonest first; an update before Next shows the same numbers.</summary>
        public List<Renewal> Renewals = new List<Renewal>();
    }

    /// <summary>One cached part of the account: how often the API renews it (Cache-Control max-age) and when next (Expires).</summary>
    internal sealed class Renewal
    {
        /// <summary>Display names of the endpoints that share this renewal time, comma-separated.</summary>
        public string Name;
        /// <summary>True when the map chests are among these endpoints.</summary>
        public bool MapChests;
        /// <summary>How often the API renews these endpoints.</summary>
        public TimeSpan Every;
        /// <summary>Soonest renewal among these endpoints, UTC.</summary>
        public DateTime NextUtc;
    }

    /// <summary>
    /// Reads everything a refresh needs through the Gw2Sharp client Blish HUD gives the module, in this order:
    /// account endpoints, achievement categories -> plan -> definitions -> weeklies -> progress, then item names and prices.
    /// Achievement categories, definitions, currencies and item details rarely change, so they come from <see cref="StaticCache"/>.
    /// </summary>
    internal sealed class AccountReader
    {
        private static readonly Blish_HUD.Logger Logger = Blish_HUD.Logger.GetLogger<AccountReader>();
        private readonly IGw2WebApiClient _api;
        // Public game data (achievements, categories, items, currencies) in English, whatever language Blish HUD is set to:
        // the data files and guides match English names. The names shown in the client's language come from _api (see LocalNamesAsync).
        private readonly IGw2WebApiV2Client _en = new Gw2Sharp.Gw2Client(new Gw2Sharp.Connection(Locale.English)).WebApi.V2;
        private readonly StaticCache _cache;

        /// <summary>Reads through <paramref name="api"/> and keeps rarely changing answers in <paramref name="cache"/>.</summary>
        public AccountReader(IGw2WebApiClient api, StaticCache cache) { _api = api; _cache = cache; }

        /// <summary>
        /// Reads one snapshot for the set described by <paramref name="req"/>, and for <paramref name="second"/> too when two armors
        /// are farmed at once (the account is read once; achievements, items and prices of both); <paramref name="pvp"/> also reads
        /// the PvP league. Updates the static cache in memory; the caller saves it.
        /// </summary>
        public async Task<AccountSnapshot> ReadAsync(Req req, bool pvp = false, Req second = null)
        {
            // The pvp permission is optional: without it (or if the read fails) the league row just asks for it.
            var league = pvp ? LeagueAsync() : Task.FromResult<PvpLeague>(null);
            var v2 = _api.V2;
            var wallet = v2.Account.Wallet.GetAsync();
            var materials = v2.Account.Materials.GetAsync();
            var bank = v2.Account.Bank.GetAsync();
            var shared = v2.Account.Inventory.GetAsync();
            var characters = v2.Characters.AllAsync();
            var masteries = v2.Account.Masteries.GetAsync();
            var points = v2.Account.Mastery.Points.GetAsync();
            var armory = v2.Account.LegendaryArmory.GetAsync();
            var chests = v2.Account.MapChests.GetAsync();
            var skins = v2.Account.Skins.GetAsync();
            var categories = _cache.Categories != null ? Task.FromResult(_cache.Categories) : AllCategoriesAsync();
            // Categories whose list changes every day (for example today's raid bounties) are read live, not from the cache.
            var live = req.LiveCategories.Concat(second?.LiveCategories ?? Enumerable.Empty<int>()).Distinct().ToList();
            var fresh = live.Count == 0 ? Task.FromResult(new List<AchCategory>()) : CategoriesAsync(live);
            await Task.WhenAll(wallet, materials, bank, shared, characters, masteries, points, armory, chests, skins, categories, fresh);

            var acc = new AccountData();
            Gw2Map.AddWallet(acc, wallet.Result);
            Gw2Map.AddMaterials(acc, materials.Result);
            Gw2Map.AddSlots(acc, bank.Result, "Bank");
            Gw2Map.AddSlots(acc, shared.Result, "Shared slots");
            Gw2Map.AddCharacters(acc, characters.Result);
            Gw2Map.AddMasteries(acc, masteries.Result, points.Result);
            acc.ArmoryIds.AddRange(armory.Result.Select(a => a.Id));
            acc.MapChests.AddRange(chests.Result);
            acc.Skins.UnionWith(skins.Result);
            acc.Pvp = await league.ConfigureAwait(false);

            _cache.Categories = categories.Result;
            var cat = new Catalog { Categories = categories.Result.Where(c => !live.Contains(c.Id)).Concat(fresh.Result).ToList() };
            var plan = AchievementPlan.From(req, cat.Categories);
            var plan2 = second == null ? null : AchievementPlan.From(second, cat.Categories);
            var defIds = plan2 == null ? plan.DefinitionIds : plan.DefinitionIds.Concat(plan2.DefinitionIds).Distinct().ToList();

            cat.AchDefs = await CachedManyAsync(defIds, _cache.Achievements, _cache.NoAchievement, a => a.Id,
                async ids => (await _en.Achievements.ManyAsync(ids).ConfigureAwait(false)).Select(Gw2Map.Achievement)).ConfigureAwait(false);
            plan.ResolveWeeklies(cat.AchDefs);
            plan2?.ResolveWeeklies(cat.AchDefs);

            var progressIds = new HashSet<int>(plan.ProgressIds);
            if (plan2 != null) progressIds.UnionWith(plan2.ProgressIds);
            var progress = v2.Account.Achievements.GetAsync();
            var items = CachedManyAsync(second == null ? Tracker.ItemIdsToFetch(req, acc) : Tracker.ItemIdsToFetch(req, acc).Concat(Tracker.ItemIdsToFetch(second, acc)).Distinct().ToList(), _cache.Items, _cache.NoItem, i => i.Id,
                async ids => (await _en.Items.ManyAsync(ids).ConfigureAwait(false)).Select(Gw2Map.Item));
            var prices = KnownManyAsync<CommercePrices>(second == null ? Tracker.PriceIds(req) : Tracker.PriceIds(req).Concat(Tracker.PriceIds(second)).Distinct().ToList(), _cache.NoPrice, p => p.Id,
                async ids => await v2.Commerce.Prices.ManyAsync(ids).ConfigureAwait(false));
            var currencies = _cache.CurrencyIcons != null ? Task.FromResult(_cache.CurrencyIcons) : CurrencyIconsAsync();
            await Task.WhenAll(progress, items, prices, currencies).ConfigureAwait(false);
            cat.LocalNames = await LocalNamesAsync(items.Result.Keys.Concat(Provisioner.Tabs.Select(t => t.ItemId)).Concat(Containers.All.Select(c => c.Id)).Distinct(), cat.AchDefs.Keys).ConfigureAwait(false);

            foreach (var p in progress.Result.Where(p => progressIds.Contains(p.Id))) cat.AchProgress[p.Id] = Gw2Map.Progress(p);
            cat.Items = items.Result;
            foreach (var p in prices.Result) cat.Prices[p.Id] = Gw2Map.Price(p);
            _cache.CurrencyIcons = currencies.Result;
            cat.CurrencyIcons = _cache.CurrencyIcons;

            // Each endpoint has its own cache time (Cache-Control max-age): most are read live on every update,
            // a few (characters, legendary armory, map chests) are renewed by the API only every few minutes.
            var now = DateTime.UtcNow;
            var answers = new (string Name, IApiV2Object Answer)[]
            {
                ("Wallet", wallet.Result), ("Material storage", materials.Result), ("Bank", bank.Result),
                ("Shared slots", shared.Result), ("Character bags and crafting", characters.Result), ("Masteries", masteries.Result),
                ("Mastery points", points.Result), ("Legendary armory", armory.Result),
                ("Map chests", chests.Result), ("Wardrobe skins", skins.Result), ("Achievements", progress.Result),
            };
            var snap = new AccountSnapshot { Account = acc, Catalog = cat, Plan = plan, Plan2 = plan2, DataUtc = now };
            var dates = new List<DateTime>();
            var cached = new List<(string Name, TimeSpan Every, DateTime Next, bool Chests)>();
            foreach (var (name, answer) in answers)
            {
                var i = answer?.HttpResponseInfo;
                if (i == null) continue;
                Logger.Debug("{Name}: {State}, made {Date:u}, max-age {MaxAge}, expires {Expires:u}", name, i.CacheState, i.Date, i.CacheMaxAge, i.Expires);
                if (i.Date != default(DateTimeOffset)) dates.Add(i.Date.UtcDateTime);
                if (i.CacheMaxAge is TimeSpan every && every > TimeSpan.Zero)
                    cached.Add((name, every, i.Expires?.UtcDateTime ?? now, ReferenceEquals(answer, chests.Result)));
            }
            if (dates.Count > 0) snap.DataUtc = Min(dates.Max(), now);
            snap.Renewals = cached.GroupBy(c => c.Every).OrderBy(g => g.Key)
                .Select(g => new Renewal { Name = string.Join(", ", g.Select(c => Words.Place(c.Name))), MapChests = g.Any(c => c.Chests), Every = g.Key, NextUtc = g.Min(c => c.Next) })
                .ToList();
            return snap;
        }

        private static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;

        private async Task<List<AchCategory>> CategoriesAsync(IEnumerable<int> ids) =>
            (await _en.Achievements.Categories.ManyAsync(ids).ConfigureAwait(false)).Select(Gw2Map.Category).ToList();

        private async Task<List<AchCategory>> AllCategoriesAsync() =>
            (await _en.Achievements.Categories.AllAsync().ConfigureAwait(false)).Select(Gw2Map.Category).ToList();

        /// <summary>
        /// The standing for the running season: the /v2/pvp/seasons entry whose dates hold now, matched by season id in
        /// /v2/pvp/standings. No running season: the last standing. Failed is set when the read fails.
        /// </summary>
        private async Task<PvpLeague> LeagueAsync()
        {
            try
            {
                var standings = await _api.V2.Pvp.Standings.GetAsync().ConfigureAwait(false);
                var now = DateTimeOffset.UtcNow;
                var seasons = await _api.V2.Pvp.Seasons.AllAsync().ConfigureAwait(false);
                var running = seasons.FirstOrDefault(s => s.Start <= now && now < s.End);
                var mine = running != null ? standings.FirstOrDefault(s => s.SeasonId == running.Id) : standings.LastOrDefault();
                if (mine?.Current == null) return new PvpLeague { NoGames = true, Season = running?.Name };
                var c = mine.Current;
                return new PvpLeague { TotalPoints = c.TotalPoints, Division = c.Division, Tier = c.Tier, Repeats = c.Repeats, Season = running?.Name };
            }
            catch (Exception e)
            {
                Logger.Warn(e, "PvP standings read failed");
                return new PvpLeague { Failed = true };
            }
        }

        /// <summary>
        /// Item, currency and achievement names in Blish HUD's language ("item:id" / "wallet:id" / "ach:id" -> name), for display only; empty in English.
        /// Kept in <see cref="StaticCache"/> per language: only ids not read before are asked. A failed read leaves the English names.
        /// </summary>
        private async Task<Dictionary<string, string>> LocalNamesAsync(IEnumerable<int> itemIds, IEnumerable<int> achievementIds)
        {
            var lang = Blish_HUD.GameService.Overlay.UserLocale.Value;
            if (lang == Locale.English) return new Dictionary<string, string>();
            if (_cache.LocalLang != lang.ToString()) { _cache.LocalLang = lang.ToString(); _cache.LocalNames = new Dictionary<string, string>(); }
            var names = _cache.LocalNames;
            try
            {
                var missing = itemIds.Where(id => !names.ContainsKey("item:" + id)).ToList();
                foreach (var chunk in missing.Select((id, i) => (id, i)).GroupBy(x => x.i / 200, x => x.id))
                    foreach (var x in await _api.V2.Items.ManyAsync(chunk.ToList()).ConfigureAwait(false))
                        names["item:" + x.Id] = x.Name;
                var ach = achievementIds.Where(id => !names.ContainsKey("ach:" + id)).ToList();
                foreach (var chunk in ach.Select((id, i) => (id, i)).GroupBy(x => x.i / 200, x => x.id))
                    foreach (var x in await _api.V2.Achievements.ManyAsync(chunk.ToList()).ConfigureAwait(false))
                        names["ach:" + x.Id] = x.Name;
                if (!names.Keys.Any(k => k.StartsWith("wallet:", StringComparison.Ordinal)))
                    foreach (var c in await _api.V2.Currencies.AllAsync().ConfigureAwait(false))
                        names["wallet:" + c.Id] = c.Name;
            }
            catch (Exception e)
            {
                Logger.Warn(e, "Names in the client language could not be read; English names stay");
            }
            return new Dictionary<string, string>(names);
        }

        private async Task<Dictionary<int, string>> CurrencyIconsAsync() =>
            (await _en.Currencies.AllAsync().ConfigureAwait(false)).ToDictionary(c => c.Id, c => Gw2Map.Url(c.Icon));

        /// <summary>Entries for <paramref name="ids"/>, fetching only the ones missing from <paramref name="store"/>.</summary>
        private static async Task<Dictionary<int, T>> CachedManyAsync<T>(IEnumerable<int> ids, Dictionary<int, T> store, HashSet<int> unknown,
            Func<T, int> idOf, Func<List<int>, Task<IEnumerable<T>>> fetch)
        {
            var want = ids.Distinct().ToList();
            foreach (var x in await KnownManyAsync(want.Where(id => !store.ContainsKey(id)), unknown, idOf, fetch).ConfigureAwait(false))
                store[idOf(x)] = x;
            return want.Where(store.ContainsKey).ToDictionary(id => id, id => store[id]);
        }

        /// <summary>
        /// Entries for <paramref name="ids"/> the API knows. Ids it does not return (removed items, items not on the trading post)
        /// go into <paramref name="unknown"/> and are not asked again until the cache expires.
        /// Gw2Sharp asks the API only for ids it has not cached; when those are all unknown the API answers 404
        /// "all ids provided are invalid" and the whole call fails, cached entries included. Then each id is asked alone.
        /// </summary>
        private static async Task<List<T>> KnownManyAsync<T>(IEnumerable<int> ids, HashSet<int> unknown, Func<T, int> idOf,
            Func<List<int>, Task<IEnumerable<T>>> fetch)
        {
            var ask = ids.Distinct().Where(id => !unknown.Contains(id)).ToList();
            var got = new List<T>();
            if (ask.Count == 0) return got;
            try { got.AddRange(await fetch(ask).ConfigureAwait(false)); }
            catch (NotFoundException ex) when (AllInvalid(ex))
            {
                foreach (var id in ask)
                {
                    try { got.AddRange(await fetch(new List<int> { id }).ConfigureAwait(false)); }
                    catch (NotFoundException one) when (AllInvalid(one)) { }
                }
            }
            var found = new HashSet<int>(got.Select(idOf));
            unknown.UnionWith(ask.Where(id => !found.Contains(id)));
            return got;
        }

        /// <summary>A 404 for unknown ids, not an API failure (those can be 404s too).</summary>
        private static bool AllInvalid(NotFoundException ex) =>
            ex.Message?.IndexOf("all ids provided are invalid", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    /// <summary>
    /// Achievement categories, achievement definitions, currency icons and item details kept on disk (cache.json), dropped after
    /// three days so renamed or rebalanced entries come back fresh.
    /// </summary>
    internal sealed class StaticCache
    {
        private static readonly TimeSpan MaxAge = TimeSpan.FromDays(3);
        /// <summary>Bumped when the stored shape changes; a cache.json of another version is dropped.</summary>
        private const int CurrentVersion = 3;

        /// <summary>Shape version this cache was written with; see <see cref="CurrentVersion"/>.</summary>
        public int Version;
        /// <summary>When the cache was started, Unix milliseconds UTC.</summary>
        public long Created;
        /// <summary>All achievement categories; null until the first read.</summary>
        public List<AchCategory> Categories;
        /// <summary>Currency icon URLs by currency id; null until the first read.</summary>
        public Dictionary<int, string> CurrencyIcons;
        /// <summary>Achievement definitions by id.</summary>
        public Dictionary<int, AchDef> Achievements = new Dictionary<int, AchDef>();
        /// <summary>Item details by id.</summary>
        public Dictionary<int, ItemInfo> Items = new Dictionary<int, ItemInfo>();
        /// <summary>Language of <see cref="LocalNames"/> (a Gw2Sharp Locale name); null until a non-English read.</summary>
        public string LocalLang;
        /// <summary>Item, currency and achievement names in <see cref="LocalLang"/>, "item:id" / "wallet:id" / "ach:id" -> name.</summary>
        public Dictionary<string, string> LocalNames = new Dictionary<string, string>();
        /// <summary>Ids the API did not return, so they are not asked again.</summary>
        public HashSet<int> NoAchievement = new HashSet<int>(), NoItem = new HashSet<int>(), NoPrice = new HashSet<int>();

        [JsonIgnore] private string _path;

        /// <summary>Loads the cache at <paramref name="path"/>, or starts an empty one when it is missing, broken, of another version or too old.</summary>
        public static StaticCache Load(string path, DateTime nowUtc)
        {
            StaticCache c = null;
            try { if (File.Exists(path)) c = JsonConvert.DeserializeObject<StaticCache>(File.ReadAllText(path)); }
            catch (Exception) { c = null; } // a broken cache is only a slower refresh
            if (c == null || c.Version != CurrentVersion || nowUtc - Time.FromUnixMs(c.Created) > MaxAge)
                c = new StaticCache { Version = CurrentVersion, Created = Time.ToUnixMs(nowUtc) };
            c._path = path;
            return c;
        }

        /// <summary>Writes the cache back to the file it was loaded from.</summary>
        public void Save() => StateStore.WriteAtomic(_path, JsonConvert.SerializeObject(this));
    }
}
