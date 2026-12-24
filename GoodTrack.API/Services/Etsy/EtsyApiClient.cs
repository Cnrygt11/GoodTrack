using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using GoodTrack.API.Abstractions.Services;
using GoodTrack.API.DTOs.Etsy;
using GoodTrack.API.Models;

namespace GoodTrack.API.Services.Etsy;

/// <summary>
/// Etsy Open API v3 için typed HttpClient. Auth başlıkları ve endpoint yolları
/// burada tek yerde toplanır; çağıranlar yalnızca kimlik bilgilerini geçer.
/// HttpClient.BaseAddress "https://api.etsy.com/" olarak DI'da yapılandırılır.
/// </summary>
public sealed class EtsyApiClient : IEtsyApiClient
{
    /// <summary>
    /// Etsy yanıtlarındaki tüm string alanlar HTML-decode edilir
    /// (ör. "Buyer&amp;#39;s Note" → "Buyer's Note", "26&amp;quot;" → 26").
    /// </summary>
    private static readonly JsonSerializerOptions EtsyJsonOptions = new()
    {
        Converters = { new HtmlDecodingStringConverter() }
    };

    private readonly HttpClient _httpClient;
    private readonly ILogger<EtsyApiClient> _logger;

    public EtsyApiClient(HttpClient httpClient, ILogger<EtsyApiClient> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
    }

    public async Task<EtsyTokenResponse> ExchangeCodeForTokensAsync(string keystring, string sharedSecret, string authorizationCode, string codeVerifier, string redirectUri, CancellationToken cancellationToken = default)
    {
        var body = new Dictionary<string, string>
        {
            { "grant_type", "authorization_code" },
            { "client_id", keystring },
            { "redirect_uri", redirectUri },
            { "code", authorizationCode },
            { "code_verifier", codeVerifier }
        };

        var request = new HttpRequestMessage(HttpMethod.Post, "v3/public/oauth/token")
        {
            Content = new FormUrlEncodedContent(body)
        };
        request.Headers.Add("x-api-key", $"{keystring}:{sharedSecret}");

        var response = await _httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var errorContent = await response.Content.ReadAsStringAsync(cancellationToken);
            _logger.LogError("Etsy token exchange failed. Status: {Status}, Body: {Body}", response.StatusCode, errorContent);
            throw new InvalidOperationException($"Etsy token exchange failed: {errorContent}");
        }

        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        var tokenResponse = JsonSerializer.Deserialize<EtsyTokenResponse>(json);
        if (tokenResponse == null || string.IsNullOrEmpty(tokenResponse.AccessToken))
        {
            throw new InvalidOperationException("Etsy token response is invalid.");
        }

        return tokenResponse;
    }

    private const string InvalidGrantError = "invalid_grant";

    public async Task<EtsyTokenResponse> RefreshTokenAsync(string keystring, string sharedSecret, string refreshToken, CancellationToken cancellationToken = default)
    {
        var body = new Dictionary<string, string>
        {
            { "grant_type", "refresh_token" },
            { "client_id", keystring },
            { "refresh_token", refreshToken }
        };

        var request = new HttpRequestMessage(HttpMethod.Post, "v3/public/oauth/token")
        {
            Content = new FormUrlEncodedContent(body)
        };
        request.Headers.Add("x-api-key", $"{keystring}:{sharedSecret}");

        var response = await _httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var errorContent = await response.Content.ReadAsStringAsync(cancellationToken);
            _logger.LogError("Etsy token refresh failed. Status: {Status}, Body: {Body}", response.StatusCode, errorContent);
            // Yalnız Etsy'nin izni açıkça reddetmesi kalıcıdır; kesinti veya 5xx bağlantıyı geçersiz kılmaz.
            if (errorContent.Contains(InvalidGrantError, StringComparison.OrdinalIgnoreCase))
            {
                throw new EtsyAccessRevokedException();
            }

            throw new InvalidOperationException($"Etsy token refresh failed: {errorContent}");
        }

        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        var tokenResponse = JsonSerializer.Deserialize<EtsyTokenResponse>(json);
        if (tokenResponse == null || string.IsNullOrEmpty(tokenResponse.AccessToken))
        {
            throw new InvalidOperationException("Etsy refresh token response is invalid.");
        }

        return tokenResponse;
    }

    public async Task<EtsyShopResult?> GetShopByEtsyUserAsync(string etsyUserId, EtsyCredentials credentials, CancellationToken cancellationToken = default)
    {
        var request = BuildAuthorizedRequest(HttpMethod.Get, $"v3/application/users/{etsyUserId}/shops", credentials);

        var response = await _httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var err = await response.Content.ReadAsStringAsync(cancellationToken);
            _logger.LogError("Failed to fetch shop details. User: {User}, Error: {Error}", etsyUserId, err);
            throw new InvalidOperationException("Etsy mağaza detayları alınamadı.");
        }

        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        return JsonSerializer.Deserialize<EtsyShopResult>(json, EtsyJsonOptions);
    }

    public async Task<EtsyListingsContainer?> GetActiveListingsAsync(string shopId, EtsyCredentials credentials, CancellationToken cancellationToken = default)
    {
        var listings = await ReadAllPagesAsync(
            $"v3/application/shops/{shopId}/listings?state=active",
            json => JsonSerializer.Deserialize<EtsyListingsContainer>(json, EtsyJsonOptions)?.Results,
            listing => listing.ListingId,
            credentials,
            cancellationToken);
        return listings == null ? null : new EtsyListingsContainer { Count = listings.Count, Results = listings };
    }

    private const int PageSize = 100; // Etsy tek çağrıda en fazla 100 kayıt döner.

    /// <summary>
    /// Bütün sayfaları okur. Bir sayfa bile alınamazsa null döner: eksik liste tamamlanmış sayılırsa
    /// kalan ürün ve siparişler fark edilmeden atlanır.
    /// </summary>
    private async Task<List<T>?> ReadAllPagesAsync<T>(string url, Func<string, List<T>?> readPage, Func<T, long> getId, EtsyCredentials credentials, CancellationToken cancellationToken)
    {
        // Okuma sürerken yeni kayıt eklenirse sayfalar kayar ve aynı kayıt iki sayfada görülebilir.
        var items = new Dictionary<long, T>();
        for (var offset = 0; ; offset += PageSize)
        {
            using var request = BuildAuthorizedRequest(HttpMethod.Get, $"{url}&limit={PageSize}&offset={offset}", credentials);
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError("Etsy page could not be read. Url: {Url}, Offset: {Offset}, Status: {Status}, Error: {Error}", url, offset, response.StatusCode, json);
                return null;
            }

            var page = readPage(json) ?? new List<T>();
            var knownCount = items.Count;
            foreach (var item in page)
            {
                items.TryAdd(getId(item), item);
            }

            // Yeni kayıt getirmeyen sayfa, Etsy offset'i yok sayarsa döngünün sonsuza dek sürmesini önler.
            if (page.Count < PageSize || items.Count == knownCount)
            {
                return items.Values.ToList();
            }
        }
    }

    public async Task<EtsyListingsContainer?> GetListingsBatchAsync(IEnumerable<long> listingIds, EtsyCredentials credentials, CancellationToken cancellationToken = default)
    {
        var ids = string.Join(",", listingIds);
        if (string.IsNullOrEmpty(ids))
        {
            return new EtsyListingsContainer { Count = 0, Results = new List<EtsyListingResult>() };
        }

        var url = $"v3/application/listings/batch?listing_ids={ids}&includes=Images";
        var request = BuildAuthorizedRequest(HttpMethod.Get, url, credentials);

        var response = await _httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var err = await response.Content.ReadAsStringAsync(cancellationToken);
            _logger.LogError("Failed to fetch listings batch. Status: {Status}, Error: {Error}", response.StatusCode, err);
            return null;
        }

        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        return JsonSerializer.Deserialize<EtsyListingsContainer>(json, EtsyJsonOptions);
    }

    public async Task<EtsyBatchInventoryContainer?> GetListingsInventoryBatchAsync(IEnumerable<long> listingIds, EtsyCredentials credentials, CancellationToken cancellationToken = default)
    {
        var ids = string.Join(",", listingIds);
        if (string.IsNullOrEmpty(ids))
        {
            return new EtsyBatchInventoryContainer { Results = new List<EtsyBatchInventoryResult>() };
        }

        var url = $"v3/application/listings/batch/inventory?listing_ids={ids}";
        var request = BuildAuthorizedRequest(HttpMethod.Get, url, credentials);

        var response = await _httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var err = await response.Content.ReadAsStringAsync(cancellationToken);
            _logger.LogWarning("Failed to fetch listings batch inventory. Status: {Status}, Error: {Error}", response.StatusCode, err);
            return null;
        }

        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        return JsonSerializer.Deserialize<EtsyBatchInventoryContainer>(json, EtsyJsonOptions);
    }

    // NOT (Etsy API Terms): Receipt/sipariş yanıtları alıcı kişisel verisi (isim, adres) içerir.
    // Bu veriler BİLİNÇLİ olarak önbelleğe alınmaz; her seferinde canlı çekilir.
    public async Task<EtsyReceipt?> GetReceiptAsync(string shopId, string receiptId, EtsyCredentials credentials, CancellationToken cancellationToken = default)
    {
        var request = BuildAuthorizedRequest(HttpMethod.Get, $"v3/application/shops/{shopId}/receipts/{receiptId}", credentials);

        var response = await _httpClient.SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        if (!response.IsSuccessStatusCode)
        {
            var err = await response.Content.ReadAsStringAsync(cancellationToken);
            _logger.LogError("Failed to fetch receipt details. ReceiptId: {ReceiptId}, Error: {Error}", receiptId, err);
            throw new InvalidOperationException($"Etsy sipariş detayları çekilemedi: {err}");
        }

        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        return JsonSerializer.Deserialize<EtsyReceipt>(json, EtsyJsonOptions);
    }

    public Task<List<EtsyReceipt>> GetUnshippedPaidReceiptsAsync(string shopId, EtsyCredentials credentials, DateTimeOffset createdAfter, DateTimeOffset? createdBefore, CancellationToken cancellationToken = default)
        => GetReceiptsAsync(shopId, $"was_paid=true&was_shipped=false&was_canceled=false&min_created={createdAfter.ToUnixTimeSeconds()}{(createdBefore is { } before ? $"&max_created={before.ToUnixTimeSeconds()}" : string.Empty)}", credentials, cancellationToken);

    public Task<List<EtsyReceipt>> GetCanceledReceiptsAsync(string shopId, EtsyCredentials credentials, DateTimeOffset modifiedAfter, CancellationToken cancellationToken = default)
        => GetReceiptsAsync(shopId, $"was_canceled=true&min_last_modified={modifiedAfter.ToUnixTimeSeconds()}", credentials, cancellationToken);

    private async Task<List<EtsyReceipt>> GetReceiptsAsync(string shopId, string filter, EtsyCredentials credentials, CancellationToken cancellationToken)
        => await ReadAllPagesAsync(
            $"v3/application/shops/{shopId}/receipts?{filter}&sort_on=created&sort_order=asc",
            json => JsonSerializer.Deserialize<EtsyReceiptsContainer>(json, EtsyJsonOptions)?.Results,
            receipt => receipt.ReceiptId,
            credentials,
            cancellationToken)
        ?? throw new InvalidOperationException("Etsy receipts could not be fetched.");

    private static HttpRequestMessage BuildAuthorizedRequest(HttpMethod method, string relativeUrl, EtsyCredentials credentials)
    {
        var request = new HttpRequestMessage(method, relativeUrl);
        request.Headers.Add("x-api-key", $"{credentials.Keystring}:{credentials.SharedSecret}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", credentials.AccessToken);
        return request;
    }
}
