// Downloads the daily buy-order prices the price history lacks from DataWars2 (api.datawars2.ie), each item once a day, on its own thread.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using LLLA.Core;

namespace LLLA.Api
{
    /// <summary>
    /// The price history fill's download (see <see cref="PriceFill"/>): after a refresh, when the setting is on, it asks DataWars2 for the
    /// past days without a price of the tracked tradable items not asked yet today, in batches of <see cref="Batch"/> ids, so a set tracked
    /// later in the day gets its history at once. Only item ids and days are sent. The result goes to <see cref="PriceFill.Hand"/>, also
    /// the batches that came before one that failed; the items of a failed batch wait for the next day or session.
    /// </summary>
    internal static class DataWars2
    {
        private static readonly Blish_HUD.Logger Logger = Blish_HUD.Logger.GetLogger(typeof(DataWars2));
        private const string Url = "https://api.datawars2.ie/gw2/v2/history/json";
        /// <summary>Item ids per request.</summary>
        public const int Batch = 50;
        private static readonly HttpClient Http = MakeClient();
        // The item ids asked this session on _askedDay (UTC), so none is asked twice a day; read and written only while _running is held.
        private static readonly HashSet<int> Asked = new HashSet<int>();
        private static string _askedDay;
        private static int _running;
        // Cancelled when the module unloads (Stop), so no download outlives it.
        private static CancellationTokenSource _stop = new CancellationTokenSource();

        private static HttpClient MakeClient()
        {
            var c = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            c.DefaultRequestHeaders.UserAgent.ParseAdd("LLLA-BlishHUD-module");
            return c;
        }

        /// <summary>
        /// Starts the download for the tradable items of <paramref name="model"/>'s sets that lack a price and were not asked yet today;
        /// <paramref name="done"/> runs after a download that brought prices (a refresh, so they are merged and saved). Never blocks the caller.
        /// </summary>
        public static void StartIfDue(TrackerModel model, Action done)
        {
            if (!PriceFill.Enabled || model?.State?.Shared == null) return;
            var today = model.Day;
            var shared = model.State.Shared;
            if (today == null) return;
            if (Interlocked.CompareExchange(ref _running, 1, 0) != 0) return;
            if (_askedDay != today) { Asked.Clear(); _askedDay = today; }
            var keysOf = new Dictionary<int, List<string>>();
            foreach (var m in model.All.SelectMany(x => x.Mats).Where(m => m.Tradable && m.Def.Kind == "item" && m.Def.Id > 0))
            {
                if (!keysOf.TryGetValue(m.Def.Id, out var keys)) keysOf[m.Def.Id] = keys = new List<string>();
                if (!keys.Contains(m.Key)) keys.Add(m.Key);
            }
            var ids = PriceFill.ToAsk(shared.Prices, today, keysOf, Asked, out var first);
            if (ids.Count == 0)
            {
                Interlocked.Exchange(ref _running, 0);
                return;
            }
            Asked.UnionWith(ids);
            var stop = _stop.Token;
            Task.Run(async () =>
            {
                var result = new PriceFill.Result();
                try
                {
                    // DataWars2's start is exclusive and end inclusive: the day before the first gap, up to yesterday.
                    var start = Shift(first, -1);
                    var end = Shift(today, -1);
                    foreach (var part in ids.Select((id, i) => (id, i)).GroupBy(x => x.i / Batch, x => x.id))
                    {
                        var url = Url + "?itemID=" + string.Join(",", part) + "&fields=date,itemID,buy_price_avg&start=" + start + "&end=" + end;
                        using (var answer = await Http.GetAsync(url, stop).ConfigureAwait(false))
                        {
                            answer.EnsureSuccessStatusCode();
                            result.Prices.AddRange(PriceFill.Parse(await answer.Content.ReadAsStringAsync().ConfigureAwait(false), keysOf));
                        }
                    }
                    result.RanOn = today;
                    Logger.Debug("Price history fill: {Count} daily prices for {Items} items from {Start}.", result.Prices.Count, ids.Count, start);
                }
                catch (Exception ex) when (stop.IsCancellationRequested)
                {
                    Logger.Debug(ex, "Price history fill from DataWars2 stopped: the module unloads.");
                    return;
                }
                catch (Exception ex)
                {
                    // Debug, not Warn: a site that is down or blocked only means the module's own history grows a day at a time.
                    Logger.Debug(ex, "Price history fill from DataWars2 failed after {Count} daily prices.", result.Prices.Count);
                }
                finally { Interlocked.Exchange(ref _running, 0); }
                if (result.Prices.Count == 0) return;
                PriceFill.Hand(result);
                done?.Invoke();
            });
        }

        /// <summary>The module unloads: a download still running stops, and the next load asks for every item again.</summary>
        public static void Stop()
        {
            Interlocked.Exchange(ref _stop, new CancellationTokenSource()).Cancel();
            _askedDay = null;
        }

        private static string Shift(string day, int days) =>
            DateTime.ParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture).AddDays(days).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }
}
