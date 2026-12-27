using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using IsThereAnyDeal.Models.ApiWebsite;

namespace IsThereAnyDeal.Services
{
    public sealed class MarketChoice
    {
        public int ShopId { get; set; }
        public string ShopName { get; set; }
        public string CountryCode { get; set; }
    }

    public sealed class StorePrice
    {
        public string Store { get; private set; }
        public string Market { get; private set; }
        public string Local { get; private set; }
        public string Link { get; private set; }
        public string Source { get; private set; }
        public string Saving { get; private set; }
        public decimal? Usd { get; private set; }
        public string Converted => Usd.HasValue ? Usd.Value.ToString("C2", CultureInfo.GetCultureInfo("en-US")) : "—";
        public bool HasLink => !string.IsNullOrEmpty(Link);
        public bool Best { get; internal set; }

        public StorePrice(string store, Country market, RegionalOffer offer, RegionalFx rates,
            string source, string missing = "No local offer")
        {
            Store = store;
            Market = market.Name;
            Source = source;
            Local = missing;
            if (offer?.Price == null) return;
            var price = offer.Price;
            Local = price.Currency + " " + price.Value.ToString("#,##0.00", CultureInfo.InvariantCulture);
            if (offer.Discount > 0 && offer.Discount <= 100) Saving = "−" + offer.Discount + "%";
            if (string.Equals(price.Currency, "USD", StringComparison.OrdinalIgnoreCase))
                Usd = price.Value;
            else if (rates != null)
            {
                try { Usd = rates.ToUsd(price.Value, price.Currency); }
                catch (KeyNotFoundException) { Source += " · No FX rate"; }
            }

            if (Uri.TryCreate(offer.Url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
                && string.IsNullOrEmpty(uri.UserInfo) && uri.IsDefaultPort &&
                (uri.Host == "store.steampowered.com" || uri.Host == "store.epicgames.com" ||
                 uri.Host == "itad.link" || uri.Host == "isthereanydeal.com"))
                Link = uri.AbsoluteUri;
        }
    }

    public sealed class PriceComparison
    {
        public List<StorePrice> Rows { get; private set; } = new List<StorePrice>();
        public RegionalFx Rates { get; private set; }
        public string Status { get; private set; }

        public static Task<PriceComparison> LoadAsync(RegionalGame game, Country steam, Country epic,
            Country other, CancellationToken cancel)
        {
            var choices = new List<MarketChoice>();
            if (steam != null) choices.Add(new MarketChoice { ShopId = 61, CountryCode = steam.Alpha2 });
            if (epic != null) choices.Add(new MarketChoice { ShopId = 16, CountryCode = epic.Alpha2 });
            if (other != null) choices.Add(new MarketChoice { ShopId = 0, CountryCode = other.Alpha2 });
            return LoadMarketsAsync(game, choices, new List<Country> { steam, epic, other }, cancel);
        }

        // One FX snapshot per comparison. Steam and Epic use their regional providers.
        // All other shop selections in one country share a single ITAD request.
        public static async Task<PriceComparison> LoadMarketsAsync(RegionalGame game, List<MarketChoice> selections,
            List<Country> countries, CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            if (game == null) throw new ArgumentNullException(nameof(game));
            if (selections == null) throw new ArgumentNullException(nameof(selections));
            if (countries == null) throw new ArgumentNullException(nameof(countries));

            var result = new PriceComparison();
            var messages = new List<string>();
            bool matched = Guid.TryParse(game.Id, out _);
            var markets = countries.Where(c => !string.IsNullOrWhiteSpace(c?.Alpha2))
                .GroupBy(c => c.Alpha2.Trim().ToUpperInvariant()).ToDictionary(g => g.Key, g => g.First());
            var groups = selections.Where(s => s != null && s.ShopId >= 0)
                .GroupBy(s => s.CountryCode?.Trim().ToUpperInvariant() ?? "").ToList();
            if (groups.Any(g => !markets.ContainsKey(g.Key)))
                messages.Add("One or more selected countries are unavailable.");

            var requests = groups.Where(g => markets.ContainsKey(g.Key)).Select(group =>
            {
                var market = markets[group.Key];
                var shops = group.GroupBy(s => s.ShopId).Select(g => g.First()).ToList();
                var local = shops.Where(s => s.ShopId == 61 || s.ShopId == 16).ToDictionary(s => s.ShopId,
                    s => LocalStorePrices.GetAsync(s.ShopId, game, group.Key, market.Currency, cancel));
                var others = shops.Where(s => s.ShopId != 61 && s.ShopId != 16).ToList();
                var query = matched && others.Count != 0
                    ? IsThereAnyDealApi.OtherPrices(group.Key, game.Id, cancel) : null;
                return new { Market = market, Local = local, Others = others, Query = query };
            }).ToList();
            if (!matched && requests.Any(r => r.Others.Count != 0))
                messages.Add("Search for a catalog match to include other stores.");
            if (!requests.Any(r => r.Local.Count != 0 || r.Query != null))
            {
                result.Status = string.Join("  ", messages);
                return result;
            }

            var fx = Task.Run(() => RegionalFx.Fetch(), cancel);
            try { result.Rates = await fx.ConfigureAwait(false); }
            catch (Exception) when (!cancel.IsCancellationRequested)
            {
                messages.Add("Daily rates unavailable. Showing original amounts.");
            }

            foreach (var request in requests)
            {
                cancel.ThrowIfCancellationRequested();
                var market = request.Market;
                foreach (var call in request.Local)
                {
                    string name = call.Key == 61 ? "Steam" : "Epic Games Store";
                    string source = call.Key == 61 ? "Steam" : "Lootwatch";
                    try
                    {
                        var quote = await call.Value.ConfigureAwait(false);
                        if (!string.Equals(quote?.Price?.Currency, market.Currency, StringComparison.OrdinalIgnoreCase))
                            quote = null;
                        result.Rows.Add(new StorePrice(name, market, quote, result.Rates, quote?.Source ?? source));
                    }
                    catch (Exception) when (!cancel.IsCancellationRequested)
                    {
                        result.Rows.Add(new StorePrice(name, market, null, result.Rates, source, "Lookup failed"));
                    }
                }

                if (request.Query == null) continue;
                List<RegionalOffer> offers;
                try
                {
                    offers = await request.Query.ConfigureAwait(false);
                }
                catch (Exception) when (!cancel.IsCancellationRequested)
                {
                    messages.Add("Other stores could not be refreshed for " + market.Name + ".");
                    offers = null;
                }

                var all = request.Others.Any(s => s.ShopId == 0);
                var named = request.Others.Where(s => s.ShopId > 0).ToDictionary(s => s.ShopId);
                var seen = new HashSet<int>();
                foreach (var quote in offers ?? new List<RegionalOffer>())
                {
                    var id = quote.Store.Id;
                    if ((!all && !named.ContainsKey(id)) || !seen.Add(id)) continue;
                    var source = "IsThereAnyDeal";
                    if (!string.Equals(quote.Price.Currency, market.Currency, StringComparison.OrdinalIgnoreCase))
                        source += " · Listed in " + quote.Price.Currency + " instead of " + market.Currency;
                    MarketChoice choice;
                    named.TryGetValue(id, out choice);
                    var name = id == 4 ? "Battle.net (Blizzard)" : quote.Store.Name ?? choice?.ShopName ?? "Store " + id;
                    result.Rows.Add(new StorePrice(name, market, quote, result.Rates, source));
                }
                if (offers != null && !all && !seen.Any())
                    messages.Add("No matching offer in " + market.Name + ".");
            }
            cancel.ThrowIfCancellationRequested();
            result.Rows = result.Rows.OrderBy(row => row.Usd ?? decimal.MaxValue)
                .ThenBy(row => row.Store).ThenBy(row => row.Market).ToList();
            var available = result.Rows.Where(row => row.Usd.HasValue).ToList();
            if (available.Count > 1)
                foreach (var row in available) row.Best = row.Converted == available[0].Converted;
            result.Status = string.Join("  ", messages);
            return result;
        }
    }
}
