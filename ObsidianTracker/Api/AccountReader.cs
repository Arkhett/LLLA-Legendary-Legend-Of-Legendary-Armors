// Account reader: one refresh's worth of account data, game data and prices from the GW2 API.
// The refresh loop calls it; the tracker turns its snapshot into the model the window shows.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Gw2Sharp.WebApi;
using Gw2Sharp.WebApi.Exceptions;
using Gw2Sharp.WebApi.V2;
using CommercePrices = Gw2Sharp.WebApi.V2.Models.CommercePrices;
using LLLA.Core;

namespace LLLA.Api
{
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
        // One client for every read.
        private static readonly IGw2WebApiV2Client _en = new Gw2Sharp.Gw2Client(new Gw2Sharp.Connection(Locale.English)).WebApi.V2;
        private readonly StaticCache _cache;

        /// <summary>Reads through <paramref name="api"/> and keeps rarely changing answers in <paramref name="cache"/>.</summary>
        public AccountReader(IGw2WebApiClient api, StaticCache cache) { _api = api; _cache = cache; }

        /// <summary>
        /// Reads one snapshot for every set of <paramref name="reqs"/> (the account is read once; the achievements, items and prices
        /// of all of them, without repeats); <paramref name="pvp"/> also reads
        /// the PvP league, <paramref name="orders"/> the trading post orders and pickups. Updates the static cache in memory; the caller saves it.
        /// </summary>
        public async Task<AccountSnapshot> ReadAsync(IReadOnlyList<Req> reqs, bool pvp = false, bool orders = false)
        {
            var onOrder = orders ? CountsAsync("Buy orders", BuyOrdersAsync) : Task.FromResult<Dictionary<int, long>>(null);
            var toCollect = orders ? CountsAsync("Trading post pickups", PickupsAsync) : Task.FromResult<Dictionary<int, long>>(null);
            var raids = reqs.Any(r => r.ReadsRaids) ? RaidsAsync() : Task.FromResult<HashSet<string>>(null);
            var daily = DailyIdsAsync(reqs.SelectMany(r => r.DailyCategories).Distinct().ToList());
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
            var live = reqs.SelectMany(r => r.LiveCategories).Distinct().ToList();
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
            foreach (var a in armory.Result) acc.ArmoryCounts[a.Id] = a.Count;
            acc.MapChests.AddRange(chests.Result);
            acc.Skins.UnionWith(skins.Result);
            acc.Pvp = await league.ConfigureAwait(false);
            acc.OnOrder = await onOrder.ConfigureAwait(false);
            acc.ToCollect = await toCollect.ConfigureAwait(false);
            acc.Raids = await raids.ConfigureAwait(false);

            _cache.Categories = categories.Result;
            var cat = new Catalog { Categories = categories.Result.Where(c => !live.Contains(c.Id)).Concat(fresh.Result).ToList(), DailyIds = await daily.ConfigureAwait(false) };
            var plans = reqs.Select(r => AchievementPlan.From(r, cat.Categories, cat.DailyIds)).ToList();
            var defIds = plans.SelectMany(p => p.DefinitionIds).Distinct().ToList();

            cat.AchDefs = await CachedManyAsync(defIds, _cache.Achievements, _cache.NoAchievement, a => a.Id,
                async ids => (await _en.Achievements.ManyAsync(ids).ConfigureAwait(false)).Select(Gw2Map.Achievement)).ConfigureAwait(false);
            foreach (var p in plans) p.ResolveWeeklies(cat.AchDefs);

            var progressIds = new HashSet<int>(plans.SelectMany(p => p.ProgressIds));
            var progress = v2.Account.Achievements.GetAsync();
            var items = CachedManyAsync(reqs.SelectMany(r => Tracker.ItemIdsToFetch(r, acc)).Distinct().ToList(), _cache.Items, _cache.NoItem, i => i.Id,
                async ids => (await _en.Items.ManyAsync(ids).ConfigureAwait(false)).Select(Gw2Map.Item));
            var prices = PricesAsync(reqs.SelectMany(r => Tracker.PriceIds(r)).Distinct().ToList());
            var currencies = _cache.CurrencyIcons != null ? Task.FromResult(_cache.CurrencyIcons) : CurrencyIconsAsync();
            await Task.WhenAll(progress, items, prices, currencies).ConfigureAwait(false);
            cat.LocalNames = await LocalNamesAsync(items.Result.Keys.Concat(Containers.All.Select(c => c.Id)).Distinct(), cat.AchDefs.Keys).ConfigureAwait(false);

            foreach (var p in progress.Result.Where(p => progressIds.Contains(p.Id))) cat.AchProgress[p.Id] = Gw2Map.Progress(p);
            cat.Items = items.Result;
            foreach (var p in prices.Result.Prices) cat.Prices[p.Key] = p.Value;
            cat.OldPricesUtc = prices.Result.OldUtc;
            _cache.CurrencyIcons = currencies.Result;
            cat.CurrencyIcons = _cache.CurrencyIcons ?? new Dictionary<int, string>();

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
            var snap = new AccountSnapshot { Account = acc, Catalog = cat, Plans = plans, DataUtc = now };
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

        /// <summary>Today's achievements in the daily <paramref name="categories"/>, never from the cache; empty when the read fails, so only the daily step rows are missing.</summary>
        private async Task<HashSet<int>> DailyIdsAsync(List<int> categories)
        {
            if (categories.Count == 0) return new HashSet<int>();
            try { return new HashSet<int>((await CategoriesAsync(categories).ConfigureAwait(false)).SelectMany(c => c.AchievementIds)); }
            catch (Exception e)
            {
                Logger.Warn(e, "Daily achievements read failed");
                return new HashSet<int>();
            }
        }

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

        /// <summary>Raid encounters killed this week; null when the read fails, so the task asks to be checked.</summary>
        private async Task<HashSet<string>> RaidsAsync()
        {
            try { return new HashSet<string>(await _api.V2.Account.Raids.GetAsync().ConfigureAwait(false)); }
            catch (Exception e)
            {
                Logger.Warn(e, "Raid read failed");
                return null;
            }
        }

        /// <summary>Item counts from <paramref name="read"/>, summed by id; empty when the read fails (the update goes on without them).</summary>
        private static async Task<Dictionary<int, long>> CountsAsync(string what, Func<Task<List<(int Id, long Count)>>> read)
        {
            try { return (await read().ConfigureAwait(false)).GroupBy(x => x.Id).ToDictionary(g => g.Key, g => g.Sum(x => x.Count)); }
            catch (Exception e)
            {
                Logger.Warn(e, "{What} read failed", what);
                return new Dictionary<int, long>();
            }
        }

        /// <summary>The open buy orders, every page.</summary>
        private async Task<List<(int Id, long Count)>> BuyOrdersAsync()
        {
            const int PageSize = 200;   // the API's largest
            var all = new List<(int Id, long Count)>();
            for (var page = 0; ; page++)
            {
                var got = await _api.V2.Commerce.Transactions.Current.Buys.PageAsync(page, PageSize).ConfigureAwait(false);
                all.AddRange(got.Select(o => (o.ItemId, (long)o.Quantity)));
                if (got.Count < PageSize || page + 1 >= (got.HttpResponseInfo?.PageTotal ?? int.MaxValue)) return all;
            }
        }

        /// <summary>The items waiting for pickup at the trading post.</summary>
        private async Task<List<(int Id, long Count)>> PickupsAsync() =>
            (await _api.V2.Commerce.Delivery.GetAsync().ConfigureAwait(false)).Items.Select(i => (i.Id, (long)i.Count)).ToList();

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

        /// <summary>
        /// Trading post prices of <paramref name="ids"/>. When the read fails: the prices kept from the last good read, with their
        /// time; without those the failure goes on, since missing prices would read as "not tradable".
        /// </summary>
        private async Task<(Dictionary<int, Price> Prices, DateTime? OldUtc)> PricesAsync(List<int> ids)
        {
            try
            {
                var got = await KnownManyAsync<CommercePrices>(ids, _cache.NoPrice, p => p.Id,
                    async ask => await _api.V2.Commerce.Prices.ManyAsync(ask).ConfigureAwait(false)).ConfigureAwait(false);
                var prices = got.ToDictionary(p => p.Id, Gw2Map.Price);
                _cache.KeepPrices(prices, DateTime.UtcNow);
                return (prices, null);
            }
            catch (Exception e) when (_cache.KeptPrices(ids) != null)
            {
                Logger.Warn(e, "Price read failed; the last good prices stay");
                return (_cache.KeptPrices(ids), Time.FromUnixMs(_cache.LastPricesMs));
            }
        }

        /// <summary>Currency icon URLs by id; null when the read fails, so the next update asks again (rows show no icon meanwhile).</summary>
        private static async Task<Dictionary<int, string>> CurrencyIconsAsync()
        {
            try { return (await _en.Currencies.AllAsync().ConfigureAwait(false)).ToDictionary(c => c.Id, c => Gw2Map.Url(c.Icon)); }
            catch (Exception e)
            {
                Logger.Warn(e, "Currency icons could not be read");
                return null;
            }
        }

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
}
