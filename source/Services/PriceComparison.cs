using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using IsThereAnyDeal.Models.ApiWebsite;

namespace IsThereAnyDeal.Services
{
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

        // All calls run outside Playnite's dispatcher. A single game's offers share
        // the same snapshot, independent of the original wishlist's cached prices.
        public static async Task<PriceComparison> LoadAsync(RegionalGame game, Country steam, Country epic,
            Country other, CancellationToken cancel)
        {
            var result = new PriceComparison();
            var messages = new List<string>();
            var fx = Task.Run(() => RegionalFx.Fetch(), cancel);
            var steamCall = LocalStorePrices.GetAsync(61, game, steam.Alpha2, steam.Currency, cancel);
            var epicCall = LocalStorePrices.GetAsync(16, game, epic.Alpha2, epic.Currency, cancel);
            var extras = other == null || !Guid.TryParse(game.Id, out _) ? null :
                IsThereAnyDealApi.OtherPrices(other.Alpha2, game.Id, cancel);
            if (other != null && extras == null)
                messages.Add("Search for a catalog match to include other stores.");
            try { result.Rates = await fx.ConfigureAwait(false); }
            catch (Exception) { messages.Add("Daily rates unavailable. Showing original amounts."); }

            async Task AddLocal(Task<RegionalOffer> task, string name, Country market, string source)
            {
                try
                {
                    var quote = await task.ConfigureAwait(false);
                    if (quote != null && !string.Equals(quote.Price.Currency, market.Currency, StringComparison.OrdinalIgnoreCase))
                        quote = null;
                    result.Rows.Add(new StorePrice(name, market, quote, result.Rates, quote?.Source ?? source));
                }
                catch (Exception)
                {
                    result.Rows.Add(new StorePrice(name, market, null, result.Rates, source, "Lookup failed"));
                }
            }
            await AddLocal(steamCall, "Steam", steam, "Steam").ConfigureAwait(false);
            await AddLocal(epicCall, "Epic Games Store", epic, "Lootwatch").ConfigureAwait(false);
            if (extras != null)
            {
                try
                {
                    foreach (var quote in await extras.ConfigureAwait(false))
                    {
                        var row = new StorePrice(quote.Store.Name, other, quote, result.Rates, "IsThereAnyDeal");
                        result.Rows.Add(row);
                    }
                }
                catch (Exception) { messages.Add("Other stores could not be refreshed."); }
            }
            cancel.ThrowIfCancellationRequested();
            result.Rows = result.Rows.OrderBy(row => row.Usd ?? decimal.MaxValue).ThenBy(row => row.Store).ToList();
            var available = result.Rows.Where(row => row.Usd.HasValue).ToList();
            if (available.Count > 1)
                foreach (var row in available) row.Best = row.Converted == available[0].Converted;
            result.Status = string.Join("  ", messages);
            return result;
        }
    }
}
