using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace IsThereAnyDeal
{
    /// <summary>One daily USD snapshot for indicative store-price comparisons.</summary>
    public sealed class RegionalFx
    {
        // https://www.exchangerate-api.com/docs/free permits caching for conversions.
        // Display Attribution as a link to SourceUrl alongside the converted prices.
        public string Attribution { get { return "Rates By Exchange Rate API"; } }
        public string SourceUrl { get { return "https://www.exchangerate-api.com"; } }
        public DateTime DateUtc { get; private set; }

        private const string Endpoint = "https://open.er-api.com/v6/latest/USD";
        private static readonly object Gate = new object();
        private static readonly HttpClient Client = new HttpClient(new HttpClientHandler { UseCookies = false })
        {
            Timeout = TimeSpan.FromSeconds(8),
            MaxResponseContentBufferSize = 128 * 1024
        };
        private static RegionalFx cached;
        private readonly DateTime refreshUtc;
        private readonly Dictionary<string, decimal> rates;

        [DataContract]
        private sealed class Response
        {
            [DataMember(Name = "result")] public string Result { get; set; }
            [DataMember(Name = "base_code")] public string BaseCode { get; set; }
            [DataMember(Name = "time_last_update_unix")] public long Updated { get; set; }
            [DataMember(Name = "time_next_update_unix")] public long Next { get; set; }
            [DataMember(Name = "rates")] public Dictionary<string, decimal> Rates { get; set; }
        }

        private RegionalFx(Response response)
        {
            decimal usd;
            if (response == null || response.Result != "success" || response.BaseCode != "USD" ||
                response.Rates == null || !response.Rates.TryGetValue("USD", out usd) || usd != 1m ||
                response.Updated <= 0 || response.Next <= response.Updated)
            {
                throw new InvalidDataException("Invalid USD exchange rate snapshot.");
            }

            DateUtc = DateTimeOffset.FromUnixTimeSeconds(response.Updated).UtcDateTime;
            refreshUtc = DateTimeOffset.FromUnixTimeSeconds(response.Next).UtcDateTime;
            var now = DateTime.UtcNow;
            if (DateUtc > now.AddMinutes(10) || DateUtc < now.AddDays(-2) || refreshUtc > DateUtc.AddDays(2))
            {
                throw new InvalidDataException("Exchange rate timestamp is stale or invalid.");
            }

            rates = response.Rates;
        }

        /// <summary>
        /// Call off the UI thread. Reuses the snapshot until the provider's next update.
        /// Network and response errors propagate so callers can still show local prices.
        /// </summary>
        public static RegionalFx Fetch()
        {
            lock (Gate)
            {
                if (cached != null && DateTime.UtcNow < cached.refreshUtc)
                {
                    return cached;
                }

                var bytes = Client.GetByteArrayAsync(Endpoint).GetAwaiter().GetResult();
                var serializer = new DataContractJsonSerializer(typeof(Response),
                    new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true });
                using (var stream = new MemoryStream(bytes, false))
                {
                    cached = new RegionalFx((Response)serializer.ReadObject(stream));
                    return cached;
                }
            }
        }

        /// <summary>Convert a price in major currency units. Round only for display.</summary>
        public decimal ToUsd(decimal amount, string currency)
        {
            if (string.IsNullOrWhiteSpace(currency))
            {
                throw new ArgumentException("A currency code is required.", "currency");
            }

            var code = currency.Trim().ToUpperInvariant();
            decimal rate;
            if (!rates.TryGetValue(code, out rate) || rate <= 0m)
            {
                throw new KeyNotFoundException("No USD rate available for " + code + ".");
            }

            // Each rate is quoted in local currency units per US dollar.
            return amount / rate;
        }
    }
}
