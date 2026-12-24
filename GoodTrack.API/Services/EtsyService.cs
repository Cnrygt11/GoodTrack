using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using GoodTrack.API.Abstractions.Repositories;
using GoodTrack.API.Abstractions.Services;
using GoodTrack.API.Constants;
using GoodTrack.API.DTOs.Etsy;
using GoodTrack.API.DTOs.Product;
using GoodTrack.API.Models;
using GoodTrack.API.Services.Etsy;

namespace GoodTrack.API.Services;

/// <summary>
/// Etsy entegrasyon orkestrasyonu: OAuth token yaşam döngüsü, aktif ürün (listing) içe
/// aktarımı ve sipariş (receipt) senkronizasyonu. Ham HTTP çağrıları <see cref="IEtsyApiClient"/>,
/// OAuth/PKCE <see cref="IEtsyOAuthService"/>, bağlantı kalıcılığı ise
/// <see cref="IEtsyConnectionRepository"/> tarafından yönetilir. Hangi siparişlerin alınacağı
/// <see cref="IEtsyReceiptReader"/>, siparişe çevrilmeleri <see cref="IEtsyReceiptImporter"/> işidir.
/// </summary>
public sealed class EtsyService : IEtsyService
{
    private readonly IEtsyApiClient _apiClient;
    private readonly IEtsyOAuthService _oauthService;
    private readonly IEtsyConnectionRepository _connectionRepository;
    private readonly ICatalogRepository _catalogRepository;
    private readonly IProductRepository _productRepository;
    private readonly IEtsyReceiptReader _receiptReader;
    private readonly IEtsyReceiptImporter _receiptImporter;
    private readonly IOrderWorkflowService _orderWorkflowService;
    private readonly ICreditsService _creditsService;
    private readonly ISkippedEtsyOrderRepository _skippedOrderRepository;
    private readonly INotificationService _notificationService;
    private readonly ILogger<EtsyService> _logger;

    public EtsyService(
        IEtsyApiClient apiClient,
        IEtsyOAuthService oauthService,
        IEtsyConnectionRepository connectionRepository,
        ICatalogRepository catalogRepository,
        IProductRepository productRepository,
        IEtsyReceiptReader receiptReader,
        IEtsyReceiptImporter receiptImporter,
        IOrderWorkflowService orderWorkflowService,
        ICreditsService creditsService,
        ISkippedEtsyOrderRepository skippedOrderRepository,
        INotificationService notificationService,
        ILogger<EtsyService> logger)
    {
        _apiClient = apiClient;
        _oauthService = oauthService;
        _connectionRepository = connectionRepository;
        _catalogRepository = catalogRepository;
        _productRepository = productRepository;
        _receiptReader = receiptReader;
        _receiptImporter = receiptImporter;
        _orderWorkflowService = orderWorkflowService;
        _creditsService = creditsService;
        _skippedOrderRepository = skippedOrderRepository;
        _notificationService = notificationService;
        _logger = logger;
    }

    public async Task<string> GenerateOAuthUrlAsync(string userId, string keystring, string callbackUrl, string frontendUrl, CancellationToken cancellationToken = default)
    {
        await EnsureEtsyPlanAsync(userId, cancellationToken);
        return await _oauthService.GenerateOAuthUrlAsync(userId, keystring, callbackUrl, frontendUrl, cancellationToken);
    }

    private async Task<bool> HasEtsyPlanAsync(string userId, CancellationToken cancellationToken)
    {
        var credits = await _creditsService.GetOrCreateCreditsAsync(userId, cancellationToken);
        return SubscriptionPlanCatalog.ResolveOrFree(credits.Plan).Plan != SubscriptionPlan.Free;
    }

    private async Task EnsureEtsyPlanAsync(string userId, CancellationToken cancellationToken)
    {
        if (!await HasEtsyPlanAsync(userId, cancellationToken))
        {
            throw new BusinessRuleException("Etsy entegrasyonu Pro ve Enterprise planlarında kullanılabilir.");
        }
    }

    public Task<PendingConnectionState?> ConsumeOAuthStateAsync(string state, CancellationToken cancellationToken = default)
    {
        return _oauthService.ConsumePendingConnectionAsync(state, cancellationToken);
    }

    public async Task<EtsyConnection> ExchangeCodeForTokensAsync(string userId, string keystring, string sharedSecret, string authorizationCode, string codeVerifier, string redirectUri, CancellationToken cancellationToken = default)
    {
        await EnsureEtsyPlanAsync(userId, cancellationToken);
        _logger.LogInformation("Exchanging OAuth code for tokens. User: {UserId}", userId);

        var tokenResponse = await _apiClient.ExchangeCodeForTokensAsync(keystring, sharedSecret, authorizationCode, codeVerifier, redirectUri, cancellationToken);

        // Access token içindeki Etsy user_id bilgisini al (123456.xxxx formatındadır)
        var etsyUserId = tokenResponse.AccessToken.Split('.').FirstOrDefault();
        if (string.IsNullOrEmpty(etsyUserId))
        {
            throw new InvalidOperationException("Failed to extract Etsy User ID from Access Token.");
        }

        var credentials = new EtsyCredentials(keystring, sharedSecret, tokenResponse.AccessToken);
        var shop = await _apiClient.GetShopByEtsyUserAsync(etsyUserId, credentials, cancellationToken);
        if (shop == null || shop.ShopId == 0)
        {
            throw new BusinessRuleException("Kullanıcıya ait Etsy mağazası bulunamadı.");
        }

        var shopId = shop.ShopId.ToString();

        var connection = await _connectionRepository.GetAsync(userId, shopId, cancellationToken);
        if (connection == null)
        {
            connection = new EtsyConnection { UserId = userId, EtsyShopId = shopId, ConnectedAt = DateTime.UtcNow };
            await _connectionRepository.AddAsync(connection, cancellationToken);
        }

        connection.EtsyShopName = shop.ShopName;
        connection.ApiKeyKeystring = keystring;
        connection.ApiKeySharedSecret = sharedSecret;
        connection.AccessToken = tokenResponse.AccessToken;
        connection.RefreshToken = tokenResponse.RefreshToken;
        connection.TokenExpiresAt = DateTime.UtcNow.AddSeconds(tokenResponse.ExpiresIn);
        connection.IsActive = true;

        await _connectionRepository.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Successfully connected Etsy shop {ShopName} ({ShopId}) for user {UserId}", shop.ShopName, shopId, userId);
        return connection;
    }

    public async Task<EtsyConnection> RefreshAccessTokenAsync(string userId, string shopId, CancellationToken cancellationToken = default)
    {
        var connection = await _connectionRepository.GetAsync(userId, shopId, cancellationToken)
            ?? throw new InvalidOperationException($"Etsy connection not found for user {userId} and shop {shopId}.");

        // Token'ın süresi dolmadıysa yenilemeye gerek yok (güvenlik payı olarak son 5 dakika kala yenilenir)
        if (connection.TokenExpiresAt > DateTime.UtcNow.AddMinutes(5))
        {
            return connection;
        }

        // Otomatik eşitleme ile düğme aynı anda çalışabilir; tek kullanımlık refresh token iki kez gönderilirse
        // Etsy ikinciyi reddeder ve bağlantı kopmuş sayılırdı.
        await TokenRefreshGate.WaitAsync(cancellationToken);
        try
        {
            await _connectionRepository.ReloadAsync(connection, cancellationToken);
            if (connection.TokenExpiresAt > DateTime.UtcNow.AddMinutes(5))
            {
                return connection;
            }

            return await RenewTokenAsync(connection, cancellationToken);
        }
        finally
        {
            TokenRefreshGate.Release();
        }
    }

    private static readonly SemaphoreSlim TokenRefreshGate = new(1, 1);

    private async Task<EtsyConnection> RenewTokenAsync(EtsyConnection connection, CancellationToken cancellationToken)
    {
        var userId = connection.UserId;
        _logger.LogInformation("Refreshing Etsy access token for user {UserId}", userId);

        DTOs.Etsy.EtsyTokenResponse tokenResponse;
        try
        {
            tokenResponse = await _apiClient.RefreshTokenAsync(connection.ApiKeyKeystring, connection.ApiKeySharedSecret, connection.RefreshToken, cancellationToken);
        }
        catch (EtsyAccessRevokedException)
        {
            // Yalnız Etsy izni reddettiğinde pasifleşir; geçici bir kesinti mağazayı kopartmaz.
            connection.IsActive = false;
            await _connectionRepository.SaveChangesAsync(cancellationToken);
            throw;
        }

        connection.AccessToken = tokenResponse.AccessToken;
        connection.RefreshToken = tokenResponse.RefreshToken;
        connection.TokenExpiresAt = DateTime.UtcNow.AddSeconds(tokenResponse.ExpiresIn);
        connection.IsActive = true;

        await _connectionRepository.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Successfully refreshed Etsy access token for user {UserId}", userId);
        return connection;
    }

    public Task<List<EtsyConnection>> GetConnectionsAsync(string userId, CancellationToken cancellationToken = default)
    {
        return _connectionRepository.GetAllForUserAsync(userId, cancellationToken);
    }

    public async Task<bool> UpdateWebhookSecretAsync(string userId, string shopId, string? webhookSigningSecret, CancellationToken cancellationToken = default)
    {
        var connection = await _connectionRepository.GetAsync(userId, shopId, cancellationToken);
        if (connection == null)
        {
            return false;
        }

        connection.WebhookSigningSecret = webhookSigningSecret;
        await _connectionRepository.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task DisconnectShopAsync(string userId, string shopId, CancellationToken cancellationToken = default)
    {
        var connection = await _connectionRepository.GetAsync(userId, shopId, cancellationToken);
        if (connection == null)
        {
            // İdempotent: bağlantı zaten yoksa istek başarılı sayılır.
            return;
        }

        _connectionRepository.Remove(connection);
        await _connectionRepository.SaveChangesAsync(cancellationToken);
        await _skippedOrderRepository.RemoveForShopAsync(userId, shopId, cancellationToken);
    }

    public async Task<int> CountOrdersWaitingForCreditsAsync(string userId, CancellationToken cancellationToken = default)
        => await HasEtsyPlanAsync(userId, cancellationToken) ? await _skippedOrderRepository.CountAsync(userId, cancellationToken) : 0;

    public async Task<EtsyListingSyncResult> FetchAndImportEtsyListingsAsync(string userId, CancellationToken cancellationToken = default)
        => (await ImportListingsAsync(userId, restoreDeleted: true, cancellationToken)).Result;

    public async Task<bool> SyncCatalogAsync(string userId, CancellationToken cancellationToken = default)
        => (await ImportListingsAsync(userId, restoreDeleted: false, cancellationToken)).ChangedRows > 0;

    /// <summary>Etsy'de satışta olan bir ürün. SKU okunamadıysa <c>CodeKnown</c> false olur ve kayıtlı ürün kodu değişmez.</summary>
    private sealed record ShopListing(long ListingId, string? Title, string? ImageUrl, string ProductCode, bool CodeKnown);

    private async Task<(EtsyListingSyncResult Result, int ChangedRows)> ImportListingsAsync(string userId, bool restoreDeleted, CancellationToken cancellationToken)
    {
        await EnsureEtsyPlanAsync(userId, cancellationToken);
        var connections = await _connectionRepository.GetActiveForUserAsync(userId, cancellationToken);
        EnsureHasActiveConnection(connections);

        // Önce bütün mağazalar okunur: aynı SKU'yu taşıyan ürünler ancak hepsi bir arada görülünce ayırt edilir.
        var failures = new List<Exception>();
        var listings = new Dictionary<long, ShopListing>();
        foreach (var connection in connections)
        {
            try
            {
                foreach (var listing in await FetchListingsAsync(userId, connection.EtsyShopId, cancellationToken))
                {
                    listings[listing.ListingId] = listing;
                }
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                _logger.LogError(ex, "Failed to import listings for shop {ShopId}", connection.EtsyShopId);
                failures.Add(ex);
            }
        }

        ThrowIfAllShopsFailed(failures, connections, Messages.Etsy.ListingsUnavailable);

        var index = await BuildCatalogIndexAsync(userId, cancellationToken);
        var matches = index.Match(listings.Values.Select(l => (l.ListingId, l.ProductCode)).ToList());
        var existingProducts = (await _catalogRepository.GetTrackedByIdsAsync(userId, matches.Values.Select(p => p.Id).ToList(), cancellationToken))
            .ToDictionary(p => p.Id);

        // Ürünlerden SONRA okunur: tur sırasında silinen ürünün kaydı da görülür ve ürün geri gelmez.
        var hiddenListings = await _catalogRepository.GetHiddenEtsyListingsAsync(userId, cancellationToken);

        var importedCount = 0;
        foreach (var listing in listings.Values)
        {
            if (matches.TryGetValue(listing.ListingId, out var match) && existingProducts.TryGetValue(match.Id, out var existing))
            {
                var previousImage = existing.Image;
                UpdateFromListing(existing, listing, index);
                if (!string.IsNullOrEmpty(previousImage) && previousImage != existing.Image)
                {
                    await _productRepository.KeepCatalogImageAsync(userId, existing.Id, previousImage, cancellationToken);
                }

                importedCount++;
            }
            else if ((failures.Count == 0 || !index.HasCode(listing.ProductCode)) && TryRestoreHidden(listing, hiddenListings, restoreDeleted))
            {
                // Okunamayan mağaza varken bu SKU'nun kime ait olduğu bilinemez; öyle bir ürün sonraki eşitlemeyi bekler.
                var added = CreateFromListing(userId, listing, index);
                await _catalogRepository.AddAsync(added, cancellationToken);
                importedCount++;
            }
        }

        var changedRows = await _catalogRepository.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Imported/Updated {Count} Etsy active listings into Catalog for User {UserId}", importedCount, userId);

        return (new EtsyListingSyncResult(importedCount, failures.Count), changedRows);
    }

    /// <summary>Mağazanın satıştaki ürünleri. Görsel ve SKU, ürün başına ayrı istek yerine yüzlük gruplarla okunur.</summary>
    private async Task<List<ShopListing>> FetchListingsAsync(string userId, string shopId, CancellationToken cancellationToken)
    {
        var connection = await RefreshAccessTokenAsync(userId, shopId, cancellationToken);
        _logger.LogInformation("Fetching Etsy active listings for Shop: {ShopName}", connection.EtsyShopName);

        var credentials = EtsyCredentials.FromConnection(connection);
        var active = await _apiClient.GetActiveListingsAsync(shopId, credentials, cancellationToken)
            ?? throw new InvalidOperationException("Etsy active listings could not be fetched.");

        var listings = new List<ShopListing>();
        foreach (var chunk in (active.Results ?? new List<EtsyListingResult>()).Select(r => r.ListingId).Chunk(100))
        {
            var details = await _apiClient.GetListingsBatchAsync(chunk, credentials, cancellationToken)
                ?? throw new InvalidOperationException("Etsy listing details could not be fetched.");

            // SKU ayrı uçtan gelir. Okunamazsa (404, ağ hatası) ürünler yine alınır, yalnız kodları bilinmez.
            var inventory = await _apiClient.GetListingsInventoryBatchAsync(chunk, credentials, cancellationToken);
            var skus = new Dictionary<long, string?>();
            foreach (var item in inventory?.Results ?? new List<EtsyBatchInventoryResult>())
            {
                skus[item.ListingId] = item.Products?.FirstOrDefault()?.Sku;
            }

            foreach (var detail in details.Results ?? new List<EtsyListingResult>())
            {
                bool codeKnown = skus.TryGetValue(detail.ListingId, out var sku);
                listings.Add(new ShopListing(
                    detail.ListingId,
                    detail.Title,
                    detail.Images?.FirstOrDefault()?.Url570xN,
                    string.IsNullOrEmpty(sku) ? CatalogMatchIndex.FallbackCode(detail.ListingId) : sku,
                    codeKnown));
            }
        }

        return listings;
    }

    /// <summary>Ürün izlenen sorgudan gelir; değişiklikler turun sonundaki kayıtla kalıcılaşır.</summary>
    private void UpdateFromListing(CatalogProduct product, ShopListing listing, CatalogMatchIndex index)
    {
        if (listing.CodeKnown)
        {
            if (index.TryClaimCode(product, listing.ProductCode))
            {
                product.ProductCode = listing.ProductCode;
            }
            else
            {
                _logger.LogInformation(
                    "SKU of Etsy listing {ListingId} already belongs to another catalog product of seller {UserId}; product code kept.",
                    listing.ListingId, product.SellerId);
            }
        }

        product.Text = listing.Title;

        // Görsel indirilmez, Etsy'nin adresi saklanır: veritabanı büyümez ve kopya barındırılmaz (Etsy koşulları).
        // Satıcı görseli değiştirmiş olabileceğinden adres her eşitlemede yenilenir.
        if (!string.IsNullOrEmpty(listing.ImageUrl))
        {
            product.Image = listing.ImageUrl;
            product.ThumbnailImage = listing.ImageUrl;
        }

        TagWithListingId(product, listing.ListingId);
    }

    /// <summary>Kodu başka bir ürün kullanıyorsa (iki ilanda aynı SKU) ürün, ilana özel "etsy-{id}" koduyla eklenir.</summary>
    private static CatalogProduct CreateFromListing(string userId, ShopListing listing, CatalogMatchIndex index)
    {
        var product = new CatalogProduct
        {
            Id = Guid.NewGuid().ToString(),
            SellerId = userId,
            ProductCode = index.HasCode(listing.ProductCode) ? CatalogMatchIndex.FallbackCode(listing.ListingId) : listing.ProductCode,
            Image = listing.ImageUrl ?? string.Empty,
            ThumbnailImage = listing.ImageUrl,
            Text = listing.Title,
            CreatedAt = DateTime.UtcNow.ToString("o")
        };
        TagWithListingId(product, listing.ListingId);
        index.Add(product);
        return product;
    }

    /// <summary>
    /// Satıcının sildiği ürünü yalnız "Şimdi Eşitle" geri getirir. Ürün hiç silinmemişse veya geri getirildiyse true döner.
    /// </summary>
    private bool TryRestoreHidden(ShopListing listing, List<HiddenEtsyListing> hiddenListings, bool restoreDeleted)
    {
        var hidden = hiddenListings.Find(h => h.ListingId == listing.ListingId);
        if (hidden == null)
        {
            return true;
        }

        if (!restoreDeleted)
        {
            return false;
        }

        _catalogRepository.Unhide(hidden);
        hiddenListings.Remove(hidden);
        return true;
    }

    private async Task<CatalogMatchIndex> BuildCatalogIndexAsync(string userId, CancellationToken cancellationToken)
        => CatalogMatchIndex.Build(await _catalogRepository.GetMatchKeysBySellerAsync(userId, cancellationToken));

    /// <summary>Yalnız değer farklıysa yeni sözlük atanır: jsonb değişikliği referansla algılanır, aynı değer boşuna yazılmaz.</summary>
    private static void TagWithListingId(CatalogProduct product, long listingId)
    {
        var value = listingId.ToString();
        if (product.Extras != null && product.Extras.TryGetValue(CatalogMatchIndex.ListingIdField, out var current) && current.Value == value)
        {
            return;
        }

        product.Extras = new Dictionary<string, ExtraValue>(product.Extras ?? new Dictionary<string, ExtraValue>())
        {
            [CatalogMatchIndex.ListingIdField] = new ExtraValue { Name = "Etsy Listing ID", Type = "text", Value = value }
        };
    }

    public async Task<EtsyOrderSyncResult> ProcessEtsyOrderSyncAsync(string userId, string shopId, string receiptId, CancellationToken cancellationToken = default)
    {
        var result = new EtsyOrderSyncResult();
        if (!await HasEtsyPlanAsync(userId, cancellationToken))
        {
            // Webhook da bu yoldan gelir: hata yerine boş sonuç dönülür ki Etsy bildirimi tekrar tekrar göndermesin.
            _logger.LogInformation("Etsy order sync skipped: seller {UserId} is on the Free plan.", userId);
            return result;
        }

        var connection = await RefreshAccessTokenAsync(userId, shopId, cancellationToken);

        _logger.LogInformation("Processing Etsy order sync. ReceiptId: {ReceiptId}", receiptId);

        var credentials = EtsyCredentials.FromConnection(connection);
        using (await EtsyReceiptLock.AcquireAsync(userId, receiptId, cancellationToken))
        {
            // Kilitten sonra okunur: bu sırada işlenen bir iptal, siparişin güncel durumunda görünür.
            var receipt = await _apiClient.GetReceiptAsync(shopId, receiptId, credentials, cancellationToken);
            if (receipt == null)
            {
                _logger.LogWarning("Etsy receipt {ReceiptId} was not found.", receiptId);
                result.Failed++;
                return result;
            }

            result = await _receiptImporter.ImportLockedAsync(userId, shopId, receipt, cancellationToken);
        }

        if (result.SkippedOrders.Count > 0)
        {
            // Sipariş oluşmadı; bildirim yalnız satıcının ekranındaki uyarıyı tazeler.
            await _notificationService.NotifyUsersAsync(new[] { userId }, SignalRMethods.ReceiveSkippedEtsyOrder, cancellationToken: cancellationToken);
        }

        return result;
    }

    /// <summary>
    /// Etsy'de iptal edilen bir siparişin (receipt) GoodTrack karşılığını işler. Üretim
    /// durumuna göre ya doğrudan iptal edilir ya da üreticiye iptal talebi gönderilir
    /// (bkz. <see cref="IOrderWorkflowService.ApplyExternalCancellationAsync"/>).
    /// İlgili receipt'e ait siparişler <see cref="Product.EtsyReceiptId"/> üzerinden bulunur;
    /// Etsy API'sine tekrar gitmeye gerek yoktur.
    /// </summary>
    public async Task<EtsyOrderSyncResult> ProcessEtsyOrderCancellationAsync(string userId, string shopId, string receiptId, CancellationToken cancellationToken = default)
    {
        var result = new EtsyOrderSyncResult();
        _logger.LogInformation("Processing Etsy order cancellation. ReceiptId: {ReceiptId}", receiptId);

        if (!long.TryParse(receiptId, out var receiptIdValue))
        {
            _logger.LogError("Invalid Etsy receipt id '{ReceiptId}' in cancellation request. Ignoring.", receiptId);
            return result;
        }

        using var receiptLock = await EtsyReceiptLock.AcquireAsync(userId, receiptId, cancellationToken);
        await _skippedOrderRepository.RemoveResolvedForReceiptAsync(userId, receiptIdValue, Array.Empty<SkippedEtsyOrder>(), cancellationToken);
        var orderIds = await _productRepository.GetIdsByEtsyReceiptAsync(userId, receiptIdValue, cancellationToken);

        if (orderIds.Count == 0)
        {
            _logger.LogInformation("No GoodTrack orders found for canceled Etsy receipt {ReceiptId}. Nothing to cancel.", receiptId);
            return result;
        }

        foreach (var orderId in orderIds)
        {
            try
            {
                var outcome = await _orderWorkflowService.ApplyExternalCancellationAsync(
                    userId, orderId, "Sipariş Etsy üzerinde iptal edildi.");
                if (outcome is ExternalCancellationOutcome.Cancelled or ExternalCancellationOutcome.CancellationRequested or ExternalCancellationOutcome.RequiresManualReview)
                {
                    result.Cancelled++;
                }

                _logger.LogInformation("Applied Etsy cancellation to GoodTrack order {OrderId} (receipt {ReceiptId}). Outcome: {Outcome}", orderId, receiptId, outcome);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to apply Etsy cancellation to GoodTrack order {OrderId} for receipt {ReceiptId}.", orderId, receiptId);
                result.Failed++;
            }
        }

        return result;
    }

    public async Task<EtsyOrderSyncResult> SyncRecentOrdersAsync(string userId, CancellationToken cancellationToken = default)
    {
        var total = new EtsyOrderSyncResult();
        total.FailedShops = await ForEachShopAsync(userId, async (shop, credentials) =>
        {
            var startedAt = DateTimeOffset.UtcNow;

            // Önce iptaller: Etsy'de iptal edilmiş siparişin üretimi bir an önce dursun ve iade edilen kredi kullanılabilsin.
            await ApplyCancellationsAsync(userId, shop.EtsyShopId, credentials, modifiedAfter: null, total, cancellationToken);

            var open = await _receiptReader.GetOpenAsync(shop, credentials, cancellationToken);
            total.Failed += open.Failed;

            var shopResult = await _receiptImporter.ImportAsync(userId, shop.EtsyShopId, open.Receipts, cancellationToken);
            total.Add(shopResult);

            if (shopResult.Created > 0)
            {
                // Liste okunduktan sonra iptal edilen sipariş üretimde kalmasın.
                await ApplyCancellationsAsync(userId, shop.EtsyShopId, credentials, startedAt, total, cancellationToken);
            }
        }, cancellationToken);
        return total;
    }

    private async Task ApplyCancellationsAsync(string userId, string shopId, EtsyCredentials credentials, DateTimeOffset? modifiedAfter, EtsyOrderSyncResult total, CancellationToken cancellationToken)
    {
        foreach (var receipt in await _receiptReader.GetCanceledAsync(shopId, credentials, modifiedAfter, cancellationToken))
        {
            total.Add(await ProcessEtsyOrderCancellationAsync(userId, shopId, receipt.ReceiptId.ToString(), cancellationToken));
        }
    }

    public async Task<EtsyOlderOrdersPreview> PreviewOlderOrdersAsync(string userId, CancellationToken cancellationToken = default)
    {
        var preview = new EtsyOlderOrdersPreview();
        preview.FailedShops = await ForEachShopAsync(userId, async (shop, credentials) =>
        {
            var receipts = await _receiptReader.GetOlderAsync(shop, credentials, cancellationToken);
            var (importable, unassigned) = await _receiptImporter.PreviewAsync(userId, receipts, cancellationToken);
            preview.Importable += importable;
            preview.Unassigned += unassigned;
        }, cancellationToken);
        preview.Credits = (await _creditsService.GetOrCreateCreditsAsync(userId, cancellationToken)).Credits;
        return preview;
    }

    public async Task<EtsyOrderSyncResult> ImportOlderOrdersAsync(string userId, CancellationToken cancellationToken = default)
    {
        var total = new EtsyOrderSyncResult();
        total.FailedShops = await ForEachShopAsync(userId, async (shop, credentials) =>
            total.Add(await _receiptImporter.ImportAsync(userId, shop.EtsyShopId, await _receiptReader.GetOlderAsync(shop, credentials, cancellationToken), cancellationToken)), cancellationToken);
        return total;
    }

    /// <summary>Plan ve bağlantı kontrolünden sonra işlemi her aktif mağazada çalıştırır; taranamayan mağaza sayısını döner. Hiçbiri taranamazsa hata verir.</summary>
    private async Task<int> ForEachShopAsync(string userId, Func<EtsyConnection, EtsyCredentials, Task> work, CancellationToken cancellationToken)
    {
        await EnsureEtsyPlanAsync(userId, cancellationToken);
        var connections = await _connectionRepository.GetActiveForUserAsync(userId, cancellationToken);
        EnsureHasActiveConnection(connections);

        var failures = new List<Exception>();
        foreach (var connection in connections)
        {
            try
            {
                var refreshed = await RefreshAccessTokenAsync(userId, connection.EtsyShopId, cancellationToken);
                _logger.LogInformation("Syncing Etsy orders for Shop: {ShopName}", refreshed.EtsyShopName);
                await work(refreshed, EtsyCredentials.FromConnection(refreshed));
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                _logger.LogError(ex, "Failed to sync orders for shop {ShopId}", connection.EtsyShopId);
                failures.Add(ex);
            }
        }

        ThrowIfAllShopsFailed(failures, connections, Messages.Etsy.OrdersUnavailable);
        return failures.Count;
    }

    private static void EnsureHasActiveConnection(List<EtsyConnection> connections)
    {
        if (connections.Count == 0)
        {
            throw new BusinessRuleException(Messages.Etsy.NoActiveConnection);
        }
    }

    /// <summary>Hiçbir mağaza okunamadıysa kullanıcıya başarı bildirilmez. Kullanıcıya dönük hata aynen, diğerleri genel mesajla iletilir.</summary>
    private static void ThrowIfAllShopsFailed(List<Exception> failures, List<EtsyConnection> connections, string message)
    {
        if (failures.Count < connections.Count) return;
        throw failures.OfType<BusinessRuleException>().FirstOrDefault() ?? new BusinessRuleException(message);
    }
}
