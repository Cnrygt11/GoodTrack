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

namespace GoodTrack.API.Services;

/// <summary>
/// Etsy entegrasyon orkestrasyonu: OAuth token yaşam döngüsü, aktif ürün (listing) içe
/// aktarımı ve sipariş (receipt) senkronizasyonu. Ham HTTP çağrıları <see cref="IEtsyApiClient"/>,
/// OAuth/PKCE <see cref="IEtsyOAuthService"/>, bağlantı kalıcılığı ise
/// <see cref="IEtsyConnectionRepository"/> tarafından yönetilir.
/// </summary>
public sealed class EtsyService : IEtsyService
{
    private readonly IEtsyApiClient _apiClient;
    private readonly IEtsyOAuthService _oauthService;
    private readonly IEtsyConnectionRepository _connectionRepository;
    private readonly ICatalogRepository _catalogRepository;
    private readonly IProductRepository _productRepository;
    private readonly IUserRepository _userRepository;
    private readonly IProductService _productService;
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
        IUserRepository userRepository,
        IProductService productService,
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
        _userRepository = userRepository;
        _productService = productService;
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
        using (await LockReceiptAsync(userId, receiptId, cancellationToken))
        {
            // Kilitten sonra okunur: bu sırada işlenen bir iptal, siparişin güncel durumunda görünür.
            var receipt = await _apiClient.GetReceiptAsync(shopId, receiptId, credentials, cancellationToken);
            if (receipt == null)
            {
                _logger.LogWarning("Etsy receipt {ReceiptId} was not found.", receiptId);
                result.Failed++;
                return result;
            }

            var catalog = await BuildCatalogIndexAsync(userId, cancellationToken);
            var imported = await GetImportedTransactionsAsync(userId, new[] { receipt }, cancellationToken);
            result = await ProcessReceiptAsync(userId, shopId, receipt, catalog, imported, cancellationToken);
        }

        if (result.SkippedOrders.Count > 0)
        {
            // Sipariş oluşmadı; bildirim yalnız satıcının ekranındaki uyarıyı tazeler.
            await _notificationService.NotifyUsersAsync(new[] { userId }, SignalRMethods.ReceiveSkippedEtsyOrder, cancellationToken: cancellationToken);
        }

        return result;
    }

    private const int ReceiptLockCount = 64;

    private static readonly SemaphoreSlim[] ReceiptLocks =
        Enumerable.Range(0, ReceiptLockCount).Select(_ => new SemaphoreSlim(1, 1)).ToArray();

    /// <summary>
    /// Aynı Etsy siparişinin ödeme ve iptal bildirimleri sırayla işlenir. Aksi halde iptal, henüz kaydedilmemiş
    /// siparişi bulamaz ve iptal edilmiş sipariş üretimde kalır.
    /// </summary>
    private static async Task<IDisposable> LockReceiptAsync(string userId, string receiptId, CancellationToken cancellationToken)
    {
        var receiptLock = ReceiptLocks[(uint)HashCode.Combine(userId, receiptId) % ReceiptLockCount];
        await receiptLock.WaitAsync(cancellationToken);
        return new Releaser(receiptLock);
    }

    private sealed class Releaser(SemaphoreSlim semaphore) : IDisposable
    {
        public void Dispose() => semaphore.Release();
    }

    /// <summary>Etsy siparişinin satırlarını siparişe çevirir ve kredi bekleyenlerin kaydını güncel sonuca göre düzeltir.</summary>
    private async Task<EtsyOrderSyncResult> ProcessReceiptAsync(string userId, string shopId, EtsyReceipt receipt, CatalogMatchIndex catalog, HashSet<long> imported, CancellationToken cancellationToken)
    {
        var result = new EtsyOrderSyncResult();
        var state = EtsyReceiptRules.GetState(receipt);
        if (state == EtsyReceiptState.AwaitingPayment)
        {
            _logger.LogInformation("Etsy receipt {ReceiptId} is not paid yet.", receipt.ReceiptId);
            result.Failed++;
            return result;
        }

        if (state == EtsyReceiptState.Open)
        {
            result = await CreateOrdersFromReceiptAsync(userId, shopId, receipt, catalog, imported, cancellationToken);
        }
        else
        {
            _logger.LogInformation("Etsy receipt {ReceiptId} is closed ({Status}); no order is created.", receipt.ReceiptId, receipt.Status);
        }

        await _skippedOrderRepository.RemoveResolvedForReceiptAsync(userId, receipt.ReceiptId, result.SkippedOrders, cancellationToken);
        await _skippedOrderRepository.AddMissingAsync(userId, result.SkippedOrders, cancellationToken);
        return result;
    }

    private async Task<EtsyOrderSyncResult> CreateOrdersFromReceiptAsync(string userId, string shopId, EtsyReceipt receipt, CatalogMatchIndex catalog, HashSet<long> imported, CancellationToken cancellationToken)
    {
        var result = new EtsyOrderSyncResult();

        if (receipt.Transactions == null || !receipt.Transactions.Any())
        {
            _logger.LogWarning("Etsy receipt has no transactions to sync. ReceiptId: {ReceiptId}", receipt.ReceiptId);
            return result;
        }

        var seller = (await _userRepository.GetActiveSummariesAsync(new[] { userId }, cancellationToken)).SingleOrDefault();
        var sellerUsername = seller?.Username ?? "Etsy Satıcı";

        foreach (var transaction in receipt.Transactions)
        {
            if (!HasTransactionId(transaction))
            {
                // Numarasız satırın daha önce aktarılıp aktarılmadığı bilinemez.
                _logger.LogError("Etsy receipt {ReceiptId} has a transaction without an id. ListingId: {ListingId}", receipt.ReceiptId, transaction.ListingId);
                result.Failed++;
                continue;
            }

            var catalogProduct = FindAssignableProduct(catalog, transaction);
            if (catalogProduct == null)
            {
                result.SkippedUnassigned++;
                continue;
            }

            // Sipariş kodu = ürünün SKU'su (yoksa katalog ürün kodu).
            // Etsy kimliği Code'da değil, Product.EtsyReceiptId / EtsyTransactionId alanlarında tutulur.
            var orderCode = !string.IsNullOrWhiteSpace(transaction.Sku)
                ? transaction.Sku!
                : catalogProduct.ProductCode;

            // Duplicate önleme transaction bazlıdır: aynı receipt içinde aynı ürünün farklı ekstra
            // özelliklerle alınması Etsy'de ayrı transaction'lara bölünür → ayrı siparişler oluşur.
            var transactionKey = transaction.TransactionId;
            if (imported.Contains(transactionKey))
            {
                _logger.LogInformation("Order for Etsy transaction {TransactionId} already exists. Skipping.", transactionKey);
                continue;
            }

            // Varyasyonları ve kişiselleştirmeyi 'extras' alanına ekle
            var extras = new Dictionary<string, ExtraValue>();

            if (transaction.Variations != null && transaction.Variations.Any())
            {
                foreach (var variation in transaction.Variations)
                {
                    extras[variation.FormattedName] = new ExtraValue
                    {
                        Name = variation.FormattedName,
                        Type = "text",
                        Value = variation.FormattedValue
                    };
                }
            }

            if (!string.IsNullOrEmpty(transaction.Personalization))
            {
                extras["Kişiselleştirme"] = new ExtraValue
                {
                    Name = "Kişiselleştirme",
                    Type = "text",
                    Value = transaction.Personalization
                };
            }

            // NOT: Etsy sipariş no, müşteri adı ve adres artık 'extras' içinde DEĞİL.
            // Bunlar Product üzerinde ayrı alanlarda tutulur; müşteri adı/adresi üreticiye
            // gönderilen yanıtlarda gizlenir. Extras yalnızca üretim için gerekli bilgileri taşır.

            var createProductDto = new CreateProductDto
            {
                Code = orderCode,
                // Görsel kopyalanmaz: sipariş katalog ürününe referans verir, tam görsel
                // detayda katalogtan çözülür (thumbnail seçimi de CreateOrderAsync'te yapılır).
                Image = null,
                ThumbnailImage = null,
                CatalogProductId = catalogProduct.Id,
                Text = null, // Etsy listing başlığı sipariş kartında gereksiz gürültü yaratıyordu
                Length = catalogProduct.Length,
                Extras = extras,
                Quantity = transaction.Quantity < 1 ? 1 : transaction.Quantity,
                EtsyReceiptId = receipt.ReceiptId,
                EtsyTransactionId = transactionKey,
                CustomerName = receipt.Name,
                ShippingAddress = FormatAddress(receipt),
                ManufacturerId = catalogProduct.ManufacturerId,
                ManufacturerName = catalogProduct.ManufacturerName
            };

            // Kredi yetersizliği siparişi SESSİZCE kaybettirmez: sayaca yazılır ve kullanıcıya
            // bildirilir. Duplicate kontrolü idempotent olduğundan kredi yüklendikten sonraki
            // senkron aynı transaction'ları yeniden dener.
            try
            {
                await _productService.CreateOrderAsync(userId, sellerUsername, createProductDto);
                result.Created++;
                _logger.LogInformation(
                    "Created GoodTrack order {OrderCode} (Etsy receipt {ReceiptId}, transaction {TransactionId}) automatically from Etsy purchase.",
                    orderCode, receipt.ReceiptId, transactionKey);
            }
            catch (DbUpdateException) when (!cancellationToken.IsCancellationRequested)
            {
                // Yukarıdaki kontrol ile kayıt arasında aynı siparişi başka bir eşitleme oluşturmuş olabilir;
                // unique index ikinci kaydı reddeder ve kredi düşümü geri alınır. Başka bir DB hatası yutulmaz.
                if ((await _productRepository.GetExistingEtsyTransactionsAsync(userId, new[] { transactionKey }, cancellationToken)).Count == 0)
                {
                    throw;
                }

                _logger.LogInformation("Order for Etsy transaction {TransactionId} was created concurrently. Skipping.", transactionKey);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or ArgumentException)
            {
                // Üreticinin bağlantısı kesilmiş veya hesabı kapanmış: ürün üreticisiz sayılır, siparişteki diğer ürünler işlenir.
                result.SkippedUnassigned++;
                _logger.LogWarning(
                    "Etsy transaction {TransactionId} of receipt {ReceiptId} was skipped: {Reason}",
                    transactionKey, receipt.ReceiptId, ex.Message);
            }
            catch (InsufficientCreditsException)
            {
                result.SkippedInsufficientCredits++;
                result.SkippedOrders.Add(new SkippedEtsyOrder
                {
                    SellerId = userId,
                    ShopId = shopId,
                    ReceiptId = receipt.ReceiptId,
                    TransactionId = transactionKey,
                    SkippedAt = DateTime.UtcNow
                });
                _logger.LogWarning(
                    "Etsy order skipped due to insufficient credits. Seller: {UserId}, Receipt: {ReceiptId}, Transaction: {TransactionId}",
                    userId, receipt.ReceiptId, transactionKey);
            }
        }

        return result;
    }

    /// <summary>Siparişin atanacağı katalog ürünü; ürün katalogda yoksa veya üreticisi seçilmemişse null.</summary>
    private CatalogProduct? FindAssignableProduct(CatalogMatchIndex catalog, EtsyTransaction transaction)
    {
        var catalogProduct = catalog.FindForOrder(transaction.ListingId, transaction.Sku);

        if (catalogProduct == null)
        {
            _logger.LogWarning("Etsy listing not found in catalog. ListingId: {ListingId}. Order cannot be auto-assigned.", transaction.ListingId);
            return null;
        }

        if (string.IsNullOrEmpty(catalogProduct.ManufacturerId))
        {
            _logger.LogWarning("Catalog product {ProductCode} has no manufacturer assigned. Skipping order creation.", catalogProduct.ProductCode);
            return null;
        }

        return catalogProduct;
    }

    /// <summary>Verilen Etsy siparişlerindeki satırlardan GoodTrack'e daha önce aktarılmış olanlar.</summary>
    private Task<HashSet<long>> GetImportedTransactionsAsync(string userId, IEnumerable<EtsyReceipt> receipts, CancellationToken cancellationToken)
        => _productRepository.GetExistingEtsyTransactionsAsync(
            userId,
            receipts.SelectMany(r => r.Transactions ?? new List<EtsyTransaction>()).Where(HasTransactionId).Select(t => t.TransactionId).Distinct().ToList(),
            cancellationToken);

    private static bool HasTransactionId(EtsyTransaction transaction) => transaction.TransactionId > 0;

    /// <summary>
    /// Receipt adres alanlarını tek satıra birleştirir. Boş alanlar atlanır
    /// (aksi halde ", ," gibi bozuk çıktılar oluşuyordu).
    /// </summary>
    private static string FormatAddress(DTOs.Etsy.EtsyReceipt receipt)
    {
        var parts = new[]
        {
            $"{receipt.FirstLine} {receipt.SecondLine}".Trim(),
            receipt.City,
            receipt.State,
            receipt.Zip,
            receipt.CountryIso
        };

        return string.Join(", ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));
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

        using var receiptLock = await LockReceiptAsync(userId, receiptId, cancellationToken);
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

    /// <summary>Eşitlemede geriye dönük taranan süre.</summary>
    private static readonly TimeSpan SyncWindow = TimeSpan.FromDays(60);

    public async Task<EtsyOrderSyncResult> SyncRecentOrdersAsync(string userId, CancellationToken cancellationToken = default)
    {
        var total = new EtsyOrderSyncResult();
        total.FailedShops = await ForEachShopAsync(userId, async (shop, credentials) =>
        {
            var startedAt = DateTimeOffset.UtcNow;
            var windowStart = startedAt - SyncWindow;

            // Önce iptaller: Etsy'de iptal edilmiş siparişin üretimi bir an önce dursun ve iade edilen kredi kullanılabilsin.
            await ApplyCancellationsAsync(userId, shop.EtsyShopId, credentials, windowStart, total, cancellationToken);

            // Bağlantıdan önceki siparişler üreticiye zaten iletilmiş olabilir; satıcı onları ayrıca seçer.
            var connectedAt = ConnectedAt(shop);
            var since = connectedAt > windowStart ? connectedAt : windowStart;
            var recent = await _apiClient.GetUnshippedPaidReceiptsAsync(shop.EtsyShopId, credentials, since, null, cancellationToken);
            var waiting = await GetWaitingReceiptsAsync(shop, credentials, recent, total, cancellationToken);

            var shopResult = new EtsyOrderSyncResult();
            await CreateOrdersAsync(userId, shop.EtsyShopId, recent.Concat(waiting).ToList(), shopResult, cancellationToken);
            total.Add(shopResult);

            if (shopResult.Created > 0)
            {
                // Liste okunduktan sonra iptal edilen sipariş üretimde kalmasın.
                await ApplyCancellationsAsync(userId, shop.EtsyShopId, credentials, startedAt, total, cancellationToken);
            }
        }, cancellationToken);
        return total;
    }

    private async Task ApplyCancellationsAsync(string userId, string shopId, EtsyCredentials credentials, DateTimeOffset modifiedAfter, EtsyOrderSyncResult total, CancellationToken cancellationToken)
    {
        foreach (var receipt in await _apiClient.GetCanceledReceiptsAsync(shopId, credentials, modifiedAfter, cancellationToken))
        {
            total.Add(await ProcessEtsyOrderCancellationAsync(userId, shopId, receipt.ReceiptId.ToString(), cancellationToken));
        }
    }

    /// <summary>
    /// Kredi beklerken taranan listenin dışında kalan siparişler: bağlantıdan önce verilmiş, kargolanmış veya 60 günü
    /// geçmiş olabilir. Etsy'den tek tek doğrulanır; doğrulanamayan sipariş beklemede kalır.
    /// </summary>
    private async Task<List<EtsyReceipt>> GetWaitingReceiptsAsync(EtsyConnection shop, EtsyCredentials credentials, List<EtsyReceipt> scanned, EtsyOrderSyncResult total, CancellationToken cancellationToken)
    {
        var waitingIds = (await _skippedOrderRepository.GetReceiptIdsForShopAsync(shop.UserId, shop.EtsyShopId, cancellationToken))
            .Except(scanned.Select(r => r.ReceiptId))
            .ToHashSet();
        if (waitingIds.Count == 0)
        {
            return new List<EtsyReceipt>();
        }

        var receipts = (await GetOlderReceiptsAsync(shop, credentials, cancellationToken)).FindAll(r => waitingIds.Contains(r.ReceiptId));
        waitingIds.ExceptWith(receipts.Select(r => r.ReceiptId));
        foreach (var receiptId in waitingIds)
        {
            try
            {
                var receipt = await _apiClient.GetReceiptAsync(shop.EtsyShopId, receiptId.ToString(), credentials, cancellationToken);
                if (receipt != null)
                {
                    receipts.Add(receipt);
                    continue;
                }

                await _skippedOrderRepository.RemoveResolvedForReceiptAsync(shop.UserId, receiptId, Array.Empty<SkippedEtsyOrder>(), cancellationToken);
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                _logger.LogError(ex, "Waiting Etsy receipt {ReceiptId} could not be checked.", receiptId);
                total.Failed++;
            }
        }

        return receipts;
    }

    public async Task<EtsyOlderOrdersPreview> PreviewOlderOrdersAsync(string userId, CancellationToken cancellationToken = default)
    {
        var preview = new EtsyOlderOrdersPreview();
        preview.FailedShops = await ForEachShopAsync(userId, async (shop, credentials) =>
        {
            var catalog = await BuildCatalogIndexAsync(userId, cancellationToken);
            var receipts = await GetOlderReceiptsAsync(shop, credentials, cancellationToken);
            var imported = await GetImportedTransactionsAsync(userId, receipts, cancellationToken);
            foreach (var transaction in receipts
                .Where(r => EtsyReceiptRules.GetState(r) == EtsyReceiptState.Open)
                .SelectMany(r => r.Transactions ?? new List<EtsyTransaction>())
                .Where(HasTransactionId))
            {
                if (FindAssignableProduct(catalog, transaction) == null)
                {
                    preview.Unassigned++;
                }
                else if (!imported.Contains(transaction.TransactionId))
                {
                    preview.Importable++;
                }
            }
        }, cancellationToken);
        preview.Credits = (await _creditsService.GetOrCreateCreditsAsync(userId, cancellationToken)).Credits;
        return preview;
    }

    public async Task<EtsyOrderSyncResult> ImportOlderOrdersAsync(string userId, CancellationToken cancellationToken = default)
    {
        var total = new EtsyOrderSyncResult();
        total.FailedShops = await ForEachShopAsync(userId, async (shop, credentials) =>
            await CreateOrdersAsync(userId, shop.EtsyShopId, await GetOlderReceiptsAsync(shop, credentials, cancellationToken), total, cancellationToken), cancellationToken);
        return total;
    }

    private static DateTimeOffset ConnectedAt(EtsyConnection shop) => new(DateTime.SpecifyKind(shop.ConnectedAt, DateTimeKind.Utc));

    /// <summary>Tarama süresi içinde olup mağaza bağlanmadan önce verilmiş, kargolanmamış siparişler.</summary>
    private async Task<List<EtsyReceipt>> GetOlderReceiptsAsync(EtsyConnection shop, EtsyCredentials credentials, CancellationToken cancellationToken)
    {
        var windowStart = DateTimeOffset.UtcNow - SyncWindow;
        var connectedAt = ConnectedAt(shop);
        return connectedAt <= windowStart
            ? new List<EtsyReceipt>()
            : await _apiClient.GetUnshippedPaidReceiptsAsync(shop.EtsyShopId, credentials, windowStart, connectedAt, cancellationToken);
    }

    /// <summary>Siparişleri tek tek oluşturur; birinin hatası diğerlerini durdurmaz, sayaca yazılır.</summary>
    private async Task CreateOrdersAsync(string userId, string shopId, List<EtsyReceipt> receipts, EtsyOrderSyncResult total, CancellationToken cancellationToken)
    {
        var catalog = await BuildCatalogIndexAsync(userId, cancellationToken);
        var imported = await GetImportedTransactionsAsync(userId, receipts, cancellationToken);
        foreach (var receipt in receipts)
        {
            try
            {
                using var receiptLock = await LockReceiptAsync(userId, receipt.ReceiptId.ToString(), cancellationToken);
                total.Add(await ProcessReceiptAsync(userId, shopId, receipt, catalog, imported, cancellationToken));
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                _logger.LogError(ex, "Error processing sync for Receipt ID: {ReceiptId}", receipt.ReceiptId);
                total.Failed++;
            }
        }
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
