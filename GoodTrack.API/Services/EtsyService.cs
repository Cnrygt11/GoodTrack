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
    private readonly ICreditsRepository _creditsRepository;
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
        ICreditsRepository creditsRepository,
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
        _creditsRepository = creditsRepository;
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
        // Kredi kaydı olmayan kullanıcı henüz Free'dir (kayıt ilk erişimde oluşur).
        var credits = await _creditsRepository.GetByUserIdAsync(userId, cancellationToken);
        return SubscriptionPlanCatalog.ResolveOrFree(credits?.Plan).Plan != SubscriptionPlan.Free;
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

    public Task<EtsyConnection?> GetConnectionAsync(string userId, string shopId, CancellationToken cancellationToken = default)
    {
        return _connectionRepository.GetAsync(userId, shopId, cancellationToken);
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
        await _skippedOrderRepository.RemoveResolvedForShopAsync(userId, shopId, Array.Empty<SkippedEtsyOrder>(), cancellationToken);
    }

    public async Task<int> CountOrdersWaitingForCreditsAsync(string userId, CancellationToken cancellationToken = default)
        => await HasEtsyPlanAsync(userId, cancellationToken) ? await _skippedOrderRepository.CountAsync(userId, cancellationToken) : 0;

    public async Task<List<CatalogProduct>> FetchAndImportEtsyListingsAsync(string userId, CancellationToken cancellationToken = default)
        => (await ImportListingsAsync(userId, restoreDeleted: true, cancellationToken)).Products;

    public async Task<bool> SyncCatalogAsync(string userId, CancellationToken cancellationToken = default)
        => (await ImportListingsAsync(userId, restoreDeleted: false, cancellationToken)).ChangedRows > 0;

    private async Task<(List<CatalogProduct> Products, int ChangedRows)> ImportListingsAsync(string userId, bool restoreDeleted, CancellationToken cancellationToken)
    {
        await EnsureEtsyPlanAsync(userId, cancellationToken);
        var connections = await _connectionRepository.GetActiveForUserAsync(userId, cancellationToken);

        EnsureHasActiveConnection(connections);

        Exception? failure = null;
        var importedProducts = new List<CatalogProduct>();

        // Mağazalar arasında ortaktır: kayıt en sonda yapıldığından ikinci mağaza ilkinin eklediklerini yalnız burada görür.
        var index = await BuildCatalogIndexAsync(userId, cancellationToken);
        var productsById = new Dictionary<string, CatalogProduct>();

        foreach (var connection in connections)
        {
            try
            {
                var refreshed = await RefreshAccessTokenAsync(userId, connection.EtsyShopId, cancellationToken);
                _logger.LogInformation("Fetching Etsy active listings for Shop: {ShopName}", refreshed.EtsyShopName);

                var credentials = EtsyCredentials.FromConnection(refreshed);
                var listingsContainer = await _apiClient.GetActiveListingsAsync(refreshed.EtsyShopId, credentials, cancellationToken)
                    ?? throw new InvalidOperationException("Etsy active listings could not be fetched.");

                var activeIds = listingsContainer.Results?.Select(r => r.ListingId).ToList();
                if (activeIds != null && activeIds.Count > 0)
                {
                    // Görselleri listing başına ayrı ayrı çekmek yerine (N+1), 100'erlik
                    // gruplar halinde tek batch çağrısıyla gömülü (Images) getir.
                    // Inventory artık includes enum'ında desteklenmediğinden SKU bilgisi
                    // ayrı GET /listings/batch/inventory çağrısıyla çekilir.
                    var detailedListings = new List<DTOs.Etsy.EtsyListingResult>();
                    var skuLookup = new Dictionary<long, string?>();

                    foreach (var chunk in activeIds.Chunk(100))
                    {
                        var batch = await _apiClient.GetListingsBatchAsync(chunk, credentials, cancellationToken)
                            ?? throw new InvalidOperationException("Etsy listing details could not be fetched.");
                        if (batch.Results != null)
                        {
                            detailedListings.AddRange(batch.Results);
                        }

                        // SKU bilgisini ayrık inventory endpoint'inden çek.
                        // Başarısız olursa (404, ağ hatası vb.) graceful fallback:
                        // SKU bulunamazsa etsy-{listingId} kullanılır.
                        var inventoryBatch = await _apiClient.GetListingsInventoryBatchAsync(chunk, credentials, cancellationToken);
                        if (inventoryBatch?.Results != null)
                        {
                            foreach (var inv in inventoryBatch.Results)
                            {
                                skuLookup[inv.ListingId] = inv.Products?.FirstOrDefault()?.Sku;
                            }
                        }
                    }

                    var matchedIds = detailedListings
                        .Select(l => index.Find(l.ListingId, ResolveProductCode(l.ListingId, skuLookup))?.Id)
                        .OfType<string>()
                        .Distinct()
                        .ToList();
                    foreach (var product in await _catalogRepository.GetTrackedByIdsAsync(userId, matchedIds, cancellationToken))
                    {
                        productsById[product.Id] = product;
                    }

                    // Ürünlerden SONRA okunur: tur sırasında silinen ürünün kaydı da görülür ve ürün geri gelmez.
                    var hiddenListings = await _catalogRepository.GetHiddenEtsyListingsAsync(userId, cancellationToken);

                    foreach (var etsyListing in detailedListings)
                    {
                        var targetProductCode = ResolveProductCode(etsyListing.ListingId, skuLookup);
                        var imageUrl = etsyListing.Images?.FirstOrDefault()?.Url570xN;

                        var match = index.Find(etsyListing.ListingId, targetProductCode);

                        if (match != null && productsById.TryGetValue(match.Id, out var existingProduct))
                        {
                            // SKU bilgisi alınamadıysa (Etsy envanter hatası) kayıtlı kod korunur.
                            if (skuLookup.ContainsKey(etsyListing.ListingId))
                            {
                                if (index.TryClaimCode(existingProduct, targetProductCode))
                                {
                                    existingProduct.ProductCode = targetProductCode;
                                }
                                else
                                {
                                    _logger.LogInformation(
                                        "SKU of Etsy listing {ListingId} already belongs to another catalog product of seller {UserId}; product code kept.",
                                        etsyListing.ListingId, userId);
                                }
                            }

                            existingProduct.Text = etsyListing.Title;

                            // Görseli indirip base64 olarak saklamak yerine doğrudan Etsy CDN URL'sini
                            // tutuyoruz: DB yükü ~0 ve kopya barındırmadığımız için Etsy Terms açısından
                            // da daha uygun. Listing görseli değişmiş olabileceğinden her senkronda güncel
                            // URL'yi yansıtırız (indirme maliyeti yok).
                            if (!string.IsNullOrEmpty(imageUrl))
                            {
                                existingProduct.Image = imageUrl;
                                // Etsy görseli zaten CDN URL; thumbnail olarak da aynı URL kullanılır.
                                existingProduct.ThumbnailImage = imageUrl;
                            }

                            TagWithListingId(existingProduct, etsyListing.ListingId);

                            // Entity izlenen sorgudan geldi; mutasyonlar SaveChangesAsync ile kalıcılaşır.
                            importedProducts.Add(existingProduct);
                            continue;
                        }

                        var hidden = hiddenListings
                            .Where(h => h.ListingId == etsyListing.ListingId || h.ProductCode == targetProductCode)
                            .ToList();
                        if (hidden.Count > 0 && !restoreDeleted)
                        {
                            continue;
                        }

                        foreach (var restored in hidden)
                        {
                            _catalogRepository.Unhide(restored);
                            hiddenListings.Remove(restored);
                        }

                        var newProduct = new CatalogProduct
                        {
                            Id = Guid.NewGuid().ToString(),
                            SellerId = userId,
                            ProductCode = targetProductCode,
                            Image = imageUrl ?? string.Empty,
                            ThumbnailImage = imageUrl,
                            Text = etsyListing.Title,
                            CreatedAt = DateTime.UtcNow.ToString("o"),
                            Extras = new Dictionary<string, ExtraValue>
                            {
                                { ListingIdField, new ExtraValue { Name = "Etsy Listing ID", Type = "text", Value = etsyListing.ListingId.ToString() } }
                            }
                        };

                        await _catalogRepository.AddAsync(newProduct, cancellationToken);
                        index.Add(newProduct);
                        productsById[newProduct.Id] = newProduct;
                        importedProducts.Add(newProduct);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to import listings for shop {ShopId}", connection.EtsyShopId);
                failure = ex;
            }
        }

        var changedRows = await _catalogRepository.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Imported/Updated {Count} Etsy active listings into Catalog for User {UserId}", importedProducts.Count, userId);
        ThrowIfShopFailed(failure, Messages.Etsy.ListingsUnavailable);

        return (importedProducts, changedRows);
    }

    private async Task<CatalogMatchIndex> BuildCatalogIndexAsync(string userId, CancellationToken cancellationToken)
        => CatalogMatchIndex.Build(await _catalogRepository.GetMatchKeysBySellerAsync(userId, cancellationToken));

    private static string ResolveProductCode(long listingId, IReadOnlyDictionary<long, string?> skuLookup)
        => skuLookup.TryGetValue(listingId, out var sku) && !string.IsNullOrEmpty(sku) ? sku : $"etsy-{listingId}";

    private const string ListingIdField = "etsy_listing_id";

    /// <summary>Yalnız değer farklıysa yeni sözlük atanır: jsonb değişikliği referansla algılanır, aynı değer boşuna yazılmaz.</summary>
    private static void TagWithListingId(CatalogProduct product, long listingId)
    {
        var value = listingId.ToString();
        if (product.Extras != null && product.Extras.TryGetValue(ListingIdField, out var current) && current.Value == value)
        {
            return;
        }

        product.Extras = new Dictionary<string, ExtraValue>(product.Extras ?? new Dictionary<string, ExtraValue>())
        {
            [ListingIdField] = new ExtraValue { Name = "Etsy Listing ID", Type = "text", Value = value }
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
        var receipt = await _apiClient.GetReceiptAsync(shopId, receiptId, credentials, cancellationToken);
        var catalog = await BuildCatalogIndexAsync(userId, cancellationToken);
        result = await CreateOrdersFromReceiptAsync(userId, shopId, receiptId, receipt, catalog, cancellationToken);

        if (receipt != null)
        {
            await _skippedOrderRepository.RemoveResolvedForReceiptAsync(userId, receipt.ReceiptId, result.SkippedOrders, cancellationToken);
        }

        if (result.SkippedOrders.Count > 0)
        {
            await _skippedOrderRepository.AddMissingAsync(userId, result.SkippedOrders, cancellationToken);
            // Sipariş oluşmadı; bildirim yalnız satıcının ekranındaki uyarıyı tazeler.
            await _notificationService.NotifyUsersAsync(new[] { userId }, SignalRMethods.ReceiveSkippedEtsyOrder, cancellationToken: cancellationToken);
        }

        return result;
    }

    private async Task<EtsyOrderSyncResult> CreateOrdersFromReceiptAsync(string userId, string shopId, string receiptId, EtsyReceipt? receipt, CatalogMatchIndex catalog, CancellationToken cancellationToken)
    {
        var result = new EtsyOrderSyncResult();

        if (receipt == null || receipt.Transactions == null || !receipt.Transactions.Any())
        {
            _logger.LogWarning("Etsy receipt has no transactions to sync. ReceiptId: {ReceiptId}", receiptId);
            return result;
        }

        var sellerUser = await _userRepository.GetByIdAsync(userId, cancellationToken);
        var sellerUsername = sellerUser?.Username ?? "Etsy Satıcı";

        foreach (var transaction in receipt.Transactions)
        {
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
            var transactionKey = TransactionKey(transaction);
            if (await _productRepository.ExistsByEtsyTransactionAsync(userId, transactionKey, cancellationToken))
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
                if (!await _productRepository.ExistsByEtsyTransactionAsync(userId, transactionKey, cancellationToken))
                {
                    throw;
                }

                _logger.LogInformation("Order for Etsy transaction {TransactionId} was created concurrently. Skipping.", transactionKey);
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

    /// <summary>transaction_id yoksa geriye dönük uyum için listing_id'ye düşülür.</summary>
    private static long TransactionKey(EtsyTransaction transaction)
        => transaction.TransactionId != 0 ? transaction.TransactionId : transaction.ListingId;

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
        await ForEachShopAsync(userId, async (shop, credentials) =>
        {
            var windowStart = DateTimeOffset.UtcNow - SyncWindow;

            // Önce iptaller: Etsy'de iptal edilmiş siparişin üretimi bir an önce dursun.
            foreach (var receipt in await _apiClient.GetCanceledReceiptsAsync(shop.EtsyShopId, credentials, windowStart, cancellationToken))
            {
                total.Add(await ProcessEtsyOrderCancellationAsync(userId, shop.EtsyShopId, receipt.ReceiptId.ToString(), cancellationToken));
            }

            // Bağlantıdan önceki siparişler üreticiye zaten iletilmiş olabilir; satıcı onları ayrıca seçer.
            var connectedAt = ConnectedAt(shop);
            var since = connectedAt > windowStart ? connectedAt : windowStart;
            var receipts = await _apiClient.GetUnshippedPaidReceiptsAsync(shop.EtsyShopId, credentials, since, null, cancellationToken);
            var shopResult = new EtsyOrderSyncResult();
            await CreateOrdersAsync(userId, shop.EtsyShopId, receipts, shopResult, cancellationToken);
            total.Add(shopResult);

            // Tarama eksiksizse listede olmayanlar artık beklemiyordur (aktarıldı veya Etsy'de kargolandı).
            if (shopResult.Failed == 0)
            {
                await _skippedOrderRepository.RemoveResolvedForShopAsync(userId, shop.EtsyShopId, shopResult.SkippedOrders, cancellationToken);
            }

            await _skippedOrderRepository.AddMissingAsync(userId, shopResult.SkippedOrders, cancellationToken);
        }, cancellationToken);
        return total;
    }

    public async Task<EtsyOlderOrdersPreview> PreviewOlderOrdersAsync(string userId, CancellationToken cancellationToken = default)
    {
        var preview = new EtsyOlderOrdersPreview();
        await ForEachShopAsync(userId, async (shop, credentials) =>
        {
            var catalog = await BuildCatalogIndexAsync(userId, cancellationToken);
            var transactions = (await GetOlderReceiptsAsync(shop, credentials, cancellationToken))
                .SelectMany(r => r.Transactions ?? new List<EtsyTransaction>());
            foreach (var transaction in transactions)
            {
                if (FindAssignableProduct(catalog, transaction) == null)
                {
                    preview.Unassigned++;
                }
                else if (!await _productRepository.ExistsByEtsyTransactionAsync(userId, TransactionKey(transaction), cancellationToken))
                {
                    preview.Importable++;
                }
            }
        }, cancellationToken);
        preview.Credits = (await _creditsRepository.GetByUserIdAsync(userId, cancellationToken))?.Credits ?? 0;
        return preview;
    }

    public async Task<EtsyOrderSyncResult> ImportOlderOrdersAsync(string userId, CancellationToken cancellationToken = default)
    {
        var total = new EtsyOrderSyncResult();
        await ForEachShopAsync(userId, async (shop, credentials) =>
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
        foreach (var receipt in receipts)
        {
            try
            {
                total.Add(await CreateOrdersFromReceiptAsync(userId, shopId, receipt.ReceiptId.ToString(), receipt, catalog, cancellationToken));
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                _logger.LogError(ex, "Error processing sync for Receipt ID: {ReceiptId}", receipt.ReceiptId);
                total.Failed++;
            }
        }
    }

    /// <summary>Plan ve bağlantı kontrolünden sonra işlemi her aktif mağazada çalıştırır; taranamayan mağaza hata olarak bildirilir.</summary>
    private async Task ForEachShopAsync(string userId, Func<EtsyConnection, EtsyCredentials, Task> work, CancellationToken cancellationToken)
    {
        await EnsureEtsyPlanAsync(userId, cancellationToken);
        var connections = await _connectionRepository.GetActiveForUserAsync(userId, cancellationToken);
        EnsureHasActiveConnection(connections);

        Exception? failure = null;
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
                failure = ex;
            }
        }

        ThrowIfShopFailed(failure, Messages.Etsy.OrdersUnavailable);
    }

    private static void EnsureHasActiveConnection(List<EtsyConnection> connections)
    {
        if (connections.Count == 0)
        {
            throw new BusinessRuleException(Messages.Etsy.NoActiveConnection);
        }
    }

    /// <summary>Mağaza taranamadıysa kullanıcıya başarı bildirilmez. Kullanıcıya dönük hata aynen, diğerleri genel mesajla iletilir.</summary>
    private static void ThrowIfShopFailed(Exception? failure, string message)
    {
        if (failure == null) return;
        throw failure as BusinessRuleException ?? new BusinessRuleException(message);
    }
}
