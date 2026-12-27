using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace IsThereAnyDeal.Services
{
    [DataContract]
    public sealed class RegionalGame
    {
        [DataMember(Name="id")] public string Id { get; set; }
        [DataMember(Name="title")] public string Title { get; set; }
        [DataMember(Name="slug")] public string Slug { get; set; }
        public override string ToString() => Title;
    }

    [DataContract]
    public sealed class RegionalOffer
    {
        [DataContract]
        public sealed class Amount
        {
            [DataMember(Name="amount", IsRequired=true)] public decimal Value { get; set; }
            [DataMember(Name="currency", IsRequired=true)] public string Currency { get; set; }
        }

        [DataContract]
        public sealed class Shop
        {
            [DataMember(Name="id")] public int Id { get; set; }
            [DataMember(Name="name")] public string Name { get; set; }
        }

        [DataMember(Name="price")] public Amount Price { get; set; }
        [DataMember(Name="shop")] public Shop Store { get; set; }
        [DataMember(Name="url")] public string Url { get; set; }
        [DataMember(Name="cut")] public int Discount { get; set; }
        public string Source { get; set; }
    }

    public partial class IsThereAnyDealApi
    {
        [DataContract]
        private sealed class RegionalResult
        {
            [DataMember(Name="id")] public string Id { get; set; }
            [DataMember(Name="deals")] public List<RegionalOffer> Offers { get; set; }
        }

        public const int SteamShop = 61, EpicShop = 16;
        private static readonly HttpClient RegionalClient = new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = false, UseCookies = false
        }) { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 8388608 };

        // Use the add-on's existing API configuration and shared throttle. Keep
        // searches separate from the single-country history and notification cache.
        private static Task<T> RegionalRequest<T>(string path, string payload, CancellationToken cancel)
        {
            return WithRateLimitAsync(async () =>
            {
                cancel.ThrowIfCancellationRequested();
                using (var request = new HttpRequestMessage(payload == null ? HttpMethod.Get : HttpMethod.Post,
                    ApiUrl + path + "&key=" + Uri.EscapeDataString(Key)))
                {
                    if (payload != null) request.Content = new StringContent(payload, Encoding.UTF8, "application/json");
                    using (var response = await RegionalClient.SendAsync(request, cancel).ConfigureAwait(false))
                    {
                        if (!response.IsSuccessStatusCode) throw new InvalidDataException("IsThereAnyDeal HTTP " + (int)response.StatusCode);
                        var bytes = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                        using (var stream = new MemoryStream(bytes, false))
                            return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(stream);
                    }
                }
            });
        }

        public static Task<List<RegionalGame>> SearchRegional(string title, CancellationToken cancel)
        {
            if (string.IsNullOrWhiteSpace(title) || title.Length > 160) throw new ArgumentException("Invalid search title.");
            return RegionalRequest<List<RegionalGame>>("/games/search/v1?results=20&title=" +
                Uri.EscapeDataString(title.Trim()), null, cancel);
        }

        // A typed name may not be catalogued yet. Never silently select a related
        // edition or DLC just because it ranked first in a fuzzy search.
        internal static async Task<RegionalGame> ResolveExact(RegionalGame game, CancellationToken cancel)
        {
            if (Guid.TryParse(game.Id, out _)) return game;
            try
            {
                var matches = (await SearchRegional(game.Title, cancel).ConfigureAwait(false))
                    .Where(x => string.Equals(x.Title?.Trim(), game.Title.Trim(), StringComparison.OrdinalIgnoreCase))
                    .Take(2).ToList();
                if (matches.Count == 1) return matches[0];
            }
            catch (Exception) { cancel.ThrowIfCancellationRequested(); }
            return game;
        }

        internal static async Task<List<RegionalOffer>> OtherPrices(
            string country, string gameId, CancellationToken cancel)
        {
            if (country == null || country.Length != 2 || !country.All(c => c >= 'A' && c <= 'Z'))
                throw new ArgumentException("Invalid country.");
            var id = Guid.Parse(gameId).ToString("D");
            var prices = await RegionalRequest<List<RegionalResult>>(
                "/games/prices/v3?country=" + country + "&vouchers=false&capacity=0",
                "[\"" + id + "\"]", cancel).ConfigureAwait(false);
            var offers = prices.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase))?.Offers;
            return (offers ?? new List<RegionalOffer>()).Where(x => x?.Store != null &&
                x.Store.Id != SteamShop && x.Store.Id != EpicShop && x.Price != null &&
                x.Price.Value >= 0 && !string.IsNullOrEmpty(x.Price.Currency)).ToList();
        }
    }
}
