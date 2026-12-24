using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using GoodTrack.API.Abstractions.Repositories;
using GoodTrack.API.Abstractions.Services;
using GoodTrack.API.DTOs.Etsy;
using GoodTrack.API.DTOs.Product;
using GoodTrack.API.Models;

namespace GoodTrack.API.Services.Etsy;

/// <summary>
/// Etsy siparişlerini (receipt) GoodTrack siparişine çevirir. Bildirim, otomatik eşitleme ve eski siparişlerin
/// aktarımı aynı yoldan geçer; aynı Etsy siparişi hangi yoldan gelirse gelsin aynı sonucu verir.
/// </summary>
public sealed class EtsyReceiptImporter : IEtsyReceiptImporter
{
    private readonly ICatalogRepository _catalogRepository;
    private readonly IProductRepository _productRepository;
    private readonly IUserRepository _userRepository;
    private readonly IProductService _productService;
    private readonly ISkippedEtsyOrderRepository _skippedOrderRepository;
    private readonly ILogger<EtsyReceiptImporter> _logger;

    public EtsyReceiptImporter(
        ICatalogRepository catalogRepository,
        IProductRepository productRepository,
        IUserRepository userRepository,
        IProductService productService,
        ISkippedEtsyOrderRepository skippedOrderRepository,
        ILogger<EtsyReceiptImporter> logger)
    {
        _catalogRepository = catalogRepository;
        _productRepository = productRepository;
        _userRepository = userRepository;
        _productService = productService;
        _skippedOrderRepository = skippedOrderRepository;
        _logger = logger;
    }

    /// <summary>Bir aktarım boyunca değişmeyen, bir kez okunan bilgiler.</summary>
    private sealed record ImportBatch(string UserId, string ShopId, string SellerUsername, CatalogMatchIndex Catalog, HashSet<long> Imported);

    public async Task<EtsyOrderSyncResult> ImportAsync(string userId, string shopId, IReadOnlyList<EtsyReceipt> receipts, CancellationToken cancellationToken = default)
    {
        var total = new EtsyOrderSyncResult();
        if (receipts.Count == 0)
        {
            return total;
        }

        var batch = await LoadBatchAsync(userId, shopId, receipts, cancellationToken);
        foreach (var receipt in receipts)
        {
            try
            {
                using var receiptLock = await EtsyReceiptLock.AcquireAsync(userId, receipt.ReceiptId.ToString(), cancellationToken);
                total.Add(await ProcessReceiptAsync(batch, receipt, cancellationToken));
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                _logger.LogError(ex, "Error processing sync for Receipt ID: {ReceiptId}", receipt.ReceiptId);
                total.Failed++;
            }
        }

        return total;
    }

    public async Task<EtsyOrderSyncResult> ImportLockedAsync(string userId, string shopId, EtsyReceipt receipt, CancellationToken cancellationToken = default)
        => await ProcessReceiptAsync(await LoadBatchAsync(userId, shopId, new[] { receipt }, cancellationToken), receipt, cancellationToken);

    public async Task<(int Importable, int Unassigned)> PreviewAsync(string userId, IReadOnlyList<EtsyReceipt> receipts, CancellationToken cancellationToken = default)
    {
        var catalog = await BuildCatalogIndexAsync(userId, cancellationToken);
        var imported = await GetImportedTransactionsAsync(userId, receipts, cancellationToken);
        int importable = 0, unassigned = 0;
        foreach (var transaction in receipts
            .Where(r => EtsyReceiptRules.GetState(r) == EtsyReceiptState.Open)
            .SelectMany(r => r.Transactions ?? new List<EtsyTransaction>())
            .Where(HasTransactionId))
        {
            if (FindAssignableProduct(catalog, transaction) == null)
            {
                unassigned++;
            }
            else if (!imported.Contains(transaction.TransactionId))
            {
                importable++;
            }
        }

        return (importable, unassigned);
    }

    private async Task<ImportBatch> LoadBatchAsync(string userId, string shopId, IReadOnlyList<EtsyReceipt> receipts, CancellationToken cancellationToken)
    {
        var seller = (await _userRepository.GetActiveSummariesAsync(new[] { userId }, cancellationToken)).SingleOrDefault();
        return new ImportBatch(
            userId,
            shopId,
            seller?.Username ?? "Etsy Satıcı",
            await BuildCatalogIndexAsync(userId, cancellationToken),
            await GetImportedTransactionsAsync(userId, receipts, cancellationToken));
    }

    private async Task<CatalogMatchIndex> BuildCatalogIndexAsync(string userId, CancellationToken cancellationToken)
        => CatalogMatchIndex.Build(await _catalogRepository.GetMatchKeysBySellerAsync(userId, cancellationToken));

    /// <summary>Etsy siparişinin satırlarını siparişe çevirir ve kredi bekleyenlerin kaydını güncel sonuca göre düzeltir.</summary>
    private async Task<EtsyOrderSyncResult> ProcessReceiptAsync(ImportBatch batch, EtsyReceipt receipt, CancellationToken cancellationToken)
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
            result = await CreateOrdersFromReceiptAsync(batch, receipt, cancellationToken);
        }
        else
        {
            _logger.LogInformation("Etsy receipt {ReceiptId} is closed ({Status}); no order is created.", receipt.ReceiptId, receipt.Status);
        }

        await _skippedOrderRepository.RemoveResolvedForReceiptAsync(batch.UserId, receipt.ReceiptId, result.SkippedOrders, cancellationToken);
        await _skippedOrderRepository.AddMissingAsync(batch.UserId, result.SkippedOrders, cancellationToken);
        return result;
    }

    private async Task<EtsyOrderSyncResult> CreateOrdersFromReceiptAsync(ImportBatch batch, EtsyReceipt receipt, CancellationToken cancellationToken)
    {
        var result = new EtsyOrderSyncResult();

        if (receipt.Transactions == null || !receipt.Transactions.Any())
        {
            _logger.LogWarning("Etsy receipt has no transactions to sync. ReceiptId: {ReceiptId}", receipt.ReceiptId);
            return result;
        }

        foreach (var transaction in receipt.Transactions)
        {
            if (!HasTransactionId(transaction))
            {
                // Numarasız satırın daha önce aktarılıp aktarılmadığı bilinemez.
                _logger.LogError("Etsy receipt {ReceiptId} has a transaction without an id. ListingId: {ListingId}", receipt.ReceiptId, transaction.ListingId);
                result.Failed++;
                continue;
            }

            var catalogProduct = FindAssignableProduct(batch.Catalog, transaction);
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
            if (batch.Imported.Contains(transactionKey))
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
                await _productService.CreateOrderAsync(batch.UserId, batch.SellerUsername, createProductDto);
                result.Created++;
                _logger.LogInformation(
                    "Created GoodTrack order {OrderCode} (Etsy receipt {ReceiptId}, transaction {TransactionId}) automatically from Etsy purchase.",
                    orderCode, receipt.ReceiptId, transactionKey);
            }
            catch (DbUpdateException) when (!cancellationToken.IsCancellationRequested)
            {
                // Yukarıdaki kontrol ile kayıt arasında aynı siparişi başka bir eşitleme oluşturmuş olabilir;
                // unique index ikinci kaydı reddeder ve kredi düşümü geri alınır. Başka bir DB hatası yutulmaz.
                if ((await _productRepository.GetExistingEtsyTransactionsAsync(batch.UserId, new[] { transactionKey }, cancellationToken)).Count == 0)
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
                    SellerId = batch.UserId,
                    ShopId = batch.ShopId,
                    ReceiptId = receipt.ReceiptId,
                    TransactionId = transactionKey,
                    SkippedAt = DateTime.UtcNow
                });
                _logger.LogWarning(
                    "Etsy order skipped due to insufficient credits. Seller: {UserId}, Receipt: {ReceiptId}, Transaction: {TransactionId}",
                    batch.UserId, receipt.ReceiptId, transactionKey);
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
    private static string FormatAddress(EtsyReceipt receipt)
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
}
