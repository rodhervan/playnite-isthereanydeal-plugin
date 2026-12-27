using AngleSharp.Dom;
using AngleSharp.Parser.Html;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace IsThereAnyDeal.Services
{
    // Only for a single game explicitly selected by the user. Never poll or bulk-fetch.
    public static class LocalStorePrices
    {
        private const int Steam = 61, Epic = 16;
        private static readonly HttpClient Client = new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = false, UseCookies = false,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
        }) { Timeout = TimeSpan.FromSeconds(10), MaxResponseContentBufferSize = 2097152 };

        private sealed class Entry
        {
            public DateTime Expires;
            public List<RegionalOffer> Offers;
        }

        private static readonly SemaphoreSlim Gate = new SemaphoreSlim(1, 1);
        private static readonly Dictionary<string, Entry> Cache = new Dictionary<string, Entry>();
        private static DateTime nextRequest;

        public static async Task<RegionalOffer> GetAsync(int shop, RegionalGame game, string country,
            string currency, CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            if (shop != Steam && shop != Epic) throw new ArgumentOutOfRangeException("shop");
            if (game == null || string.IsNullOrWhiteSpace(game.Title) || game.Title.Length > 160)
                throw new ArgumentException("Invalid game title.");
            if (!Regex.IsMatch(country ?? "", @"\A[A-Za-z]{2}\z") ||
                !Regex.IsMatch(currency ?? "", @"\A[A-Za-z]{3}\z"))
                throw new ArgumentException("Invalid region or currency code.");

            var cc = country.ToLowerInvariant();
            var code = currency.ToUpperInvariant();
            var title = Normalize(game.Title);
            if (title.Length == 0) return null;
            if (shop == Steam)
            {
                var url = "https://store.steampowered.com/api/storesearch/?term=" +
                    Uri.EscapeDataString(game.Title.Trim()) + "&l=english&cc=" + cc;
                var matches = await Lookup(url, title, html => SteamOffers(html, title), cancel).ConfigureAwait(false);
                var offer = matches.FirstOrDefault(x => x.Price.Currency == code);
                if (offer != null) return offer;
            }

            // One public country page contains the visible offers for both stores.
            var slug = (game.Slug ?? "").ToLowerInvariant();
            if (!Regex.IsMatch(slug, @"\A[a-z0-9]+(?:-[a-z0-9]+)*\z"))
                slug = Regex.Replace(game.Title.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
            if (slug.Length == 0 || slug.Length > 180) return null;
            var page = "https://lootwatch.cc/game/" + slug + "?cc=" + cc;
            var offers = await Lookup(page, title, html => PageOffers(html, title, slug, cc), cancel).ConfigureAwait(false);
            return offers.FirstOrDefault(x => x.Store.Id == shop && x.Price.Currency == code);
        }

        private static async Task<List<RegionalOffer>> Lookup(string url, string title,
            Func<string, List<RegionalOffer>> parse, CancellationToken cancel)
        {
            await Gate.WaitAsync(cancel).ConfigureAwait(false);
            try
            {
                var key = url + "|" + title;
                Entry hit;
                if (Cache.TryGetValue(key, out hit) && hit.Expires > DateTime.UtcNow) return hit.Offers;
                var delay = nextRequest - DateTime.UtcNow;
                if (delay > TimeSpan.Zero) await Task.Delay(delay, cancel).ConfigureAwait(false);
                nextRequest = DateTime.UtcNow.AddSeconds(1);
                using (var response = await Client.GetAsync(url, cancel).ConfigureAwait(false))
                {
                    var offers = new List<RegionalOffer>();
                    if (response.StatusCode != HttpStatusCode.NotFound)
                    {
                        response.EnsureSuccessStatusCode();
                        var html = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        cancel.ThrowIfCancellationRequested();
                        offers = parse(html);
                    }
                    if (Cache.Count >= 32) Cache.Remove(Cache.OrderBy(x => x.Value.Expires).First().Key);
                    Cache[key] = new Entry { Expires = DateTime.UtcNow.AddMinutes(5), Offers = offers };
                    return offers;
                }
            }
            finally { Gate.Release(); }
        }

        private static string Normalize(string value)
        {
            return new string((value ?? "").Normalize(NormalizationForm.FormC)
                .Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        }

        private static T Read<T>(string json)
        {
            using (var input = new MemoryStream(Encoding.UTF8.GetBytes(json), false))
                return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(input);
        }

        [DataContract]
        private sealed class Results
        {
            [DataMember(Name = "items")] public List<Item> Items { get; set; }
        }
        [DataContract]
        private sealed class Item
        {
            [DataMember(Name = "type")] public string Type { get; set; }
            [DataMember(Name = "id")] public int Id { get; set; }
            [DataMember(Name = "name")] public string Name { get; set; }
            [DataMember(Name = "price")] public SteamPrice Price { get; set; }
        }
        [DataContract]
        private sealed class SteamPrice
        {
            [DataMember(Name = "initial")] public decimal Initial { get; set; }
            [DataMember(Name = "final")] public decimal? Final { get; set; }
            [DataMember(Name = "currency")] public string Currency { get; set; }
        }

        private static List<RegionalOffer> SteamOffers(string json, string title)
        {
            var offers = new List<RegionalOffer>();
            foreach (var item in Read<Results>(json)?.Items ?? new List<Item>())
            {
                if (item == null || item.Type != "app" || item.Id <= 0 || Normalize(item.Name) != title ||
                    item.Price?.Final == null || item.Price.Final < 0) continue;
                var final = item.Price.Final.Value;
                var initial = item.Price.Initial;
                var discount = initial > final ? (int)Math.Round(100m * (initial - final) / initial) : 0;
                offers.Add(Offer(Steam, item.Price.Currency, final / 100m, discount, "Steam",
                    "https://store.steampowered.com/app/" + item.Id.ToString(CultureInfo.InvariantCulture) + "/"));
            }
            return offers;
        }

        [DataContract]
        private sealed class Tracking
        {
            [DataMember(Name = "game_slug")] public string Slug { get; set; }
            [DataMember(Name = "region_cc")] public string Country { get; set; }
            [DataMember(Name = "placement")] public string Placement { get; set; }
            [DataMember(Name = "store")] public string Store { get; set; }
            [DataMember(Name = "currency")] public string Currency { get; set; }
            [DataMember(Name = "value")] public decimal? Value { get; set; }
            [DataMember(Name = "discount_pct")] public int? Discount { get; set; }
        }

        private static List<RegionalOffer> PageOffers(string html, string title, string slug, string cc)
        {
            var offers = new List<RegionalOffer>();
            using (var doc = new HtmlParser().Parse(html))
            {
                var game = doc.QuerySelector("article[data-track=game_view][data-track-params]");
                if (game == null || game.GetAttribute("data-game") != slug ||
                    Normalize(game.QuerySelector("h1")?.TextContent) != title) return offers;
                // AngleSharp decodes attribute entities once, including &quot; in JSON.
                var page = Read<Tracking>(game.GetAttribute("data-track-params"));
                if (page?.Slug != slug || page.Country != cc) return offers;
                foreach (var link in game.QuerySelectorAll(".gp-offers a.gp-offer[data-track-params][href]"))
                {
                    var price = link.QuerySelector(".gp-offer__price strong");
                    if (price == null || string.IsNullOrWhiteSpace(price.TextContent) || Hidden(price)) continue;
                    var data = Read<Tracking>(link.GetAttribute("data-track-params"));
                    if (data?.Placement != "offers_list" || data.Country != cc || data.Slug != slug ||
                        !data.Value.HasValue || data.Value < 0 || data.Discount < 0 || data.Discount > 100) continue;
                    var id = data.Store == "epic" ? Epic : data.Store == "steam" ? Steam : 0;
                    var label = Normalize(link.QuerySelector(".gp-offer__store")?.TextContent);
                    if (id == 0 || label != (id == Steam ? "STEAM" : "EPICGAMESSTORE")) continue;
                    Uri uri;
                    if (!Uri.TryCreate(link.GetAttribute("href"), UriKind.Absolute, out uri) ||
                        uri.Scheme != Uri.UriSchemeHttps || !uri.IsDefaultPort || uri.UserInfo.Length != 0 ||
                        uri.Host != (id == Steam ? "store.steampowered.com" : "store.epicgames.com")) continue;
                    var pattern = id == Steam ? @"\A/app/[0-9]+/?\z" : @"\A/(?:[a-zA-Z-]+/)?p/[A-Za-z0-9_-]+/?\z";
                    if (!Regex.IsMatch(uri.AbsolutePath, pattern)) continue;
                    offers.Add(Offer(id, data.Currency, data.Value.Value, data.Discount ?? 0, "Lootwatch",
                        uri.GetLeftPart(UriPartial.Path)));
                }
            }
            return offers;
        }

        private static bool Hidden(IElement element)
        {
            for (var current = element; current != null; current = current.ParentElement)
            {
                if (current.HasAttribute("hidden") || current.GetAttribute("aria-hidden") == "true" ||
                    Regex.IsMatch(current.GetAttribute("style") ?? "", @"(?:display\s*:\s*none|visibility\s*:\s*hidden)", RegexOptions.IgnoreCase))
                    return true;
            }
            return false;
        }

        private static RegionalOffer Offer(int shop, string currency, decimal price, int discount, string source, string url)
        {
            return new RegionalOffer
            {
                Store = new RegionalOffer.Shop { Id = shop, Name = shop == Steam ? "Steam" : "Epic Games Store" },
                Price = new RegionalOffer.Amount { Currency = currency, Value = price },
                Source = source,
                Discount = discount,
                Url = url
            };
        }
    }
}
