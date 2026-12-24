using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using GoodTrack.API.Abstractions.Repositories;
using GoodTrack.API.Abstractions.Services;
using GoodTrack.API.Models;
using GoodTrack.API.Hubs;
using GoodTrack.API.Constants;
using GoodTrack.API.DTOs.Auth;
using GoodTrack.API.DTOs.Product;

namespace GoodTrack.API.Services;

public sealed class ProductService : IProductService
{
    private readonly IProductRepository _productRepository;
    private readonly ICatalogRepository _catalogRepository;
    private readonly IUserConnectionRepository _userConnectionRepository;
    private readonly INotificationService _notificationService;
    private readonly IImageStorageService _imageStorageService;
    private readonly IImageCleanupService _imageCleanupService;
    private readonly ICreditsService _creditsService;
    private readonly ITransactionRunner _transactionRunner;

    public ProductService(
        IProductRepository productRepository,
        ICatalogRepository catalogRepository,
        IUserConnectionRepository userConnectionRepository,
        INotificationService notificationService,
        IImageStorageService imageStorageService,
        IImageCleanupService imageCleanupService,
        ICreditsService creditsService,
        ITransactionRunner transactionRunner)
    {
        _productRepository = productRepository;
        _catalogRepository = catalogRepository;
        _userConnectionRepository = userConnectionRepository;
        _notificationService = notificationService;
        _imageStorageService = imageStorageService;
        _imageCleanupService = imageCleanupService;
        _creditsService = creditsService;
        _transactionRunner = transactionRunner;
    }

    private async Task<ManufacturerAccess> ValidateManufacturerAsync(string sellerId, string manufacturerId, CancellationToken cancellationToken)
    {
        var manufacturer = await _userConnectionRepository.FindManufacturerAsync(sellerId, manufacturerId, cancellationToken)
            ?? throw new ArgumentException("Seçilen üretici bulunamadı veya geçersiz.");

        return manufacturer.IsConnected
            ? manufacturer
            : throw new UnauthorizedAccessException("Yalnızca bağlantılı olduğunuz üreticilere sipariş gönderebilirsiniz.");
    }

    private static void ValidateImageSize(string? base64Image, string fieldName = "Görsel")
        => ImageLimits.ValidateImageSize(base64Image, fieldName);

    /// <summary>Katalog görsel referansı var olan ve satıcıya ait bir ürünü göstermelidir.</summary>
    private static void EnsureOwnCatalogProduct([NotNull] CatalogProduct? catalogProduct, string sellerId)
    {
        if (catalogProduct == null || catalogProduct.SellerId != sellerId)
        {
            throw new ArgumentException("Referans verilen katalog ürünü bulunamadı.");
        }
    }

    /// <summary>
    /// Katalog referanslı sipariş için kart thumbnail'ini seçer: istemcinin gönderdiği thumbnail,
    /// yoksa katalogtaki thumbnail, o da yoksa katalog görseli URL ise (Etsy CDN) URL'in kendisi.
    /// Ağır base64 katalog görseli asla thumbnail olarak kopyalanmaz.
    /// </summary>
    private static string? ResolveCatalogThumbnail(string? dtoThumbnail, CatalogProduct catalogProduct)
    {
        if (!string.IsNullOrEmpty(dtoThumbnail)) return dtoThumbnail;
        if (!string.IsNullOrEmpty(catalogProduct.ThumbnailImage)) return catalogProduct.ThumbnailImage;
        if (!string.IsNullOrEmpty(catalogProduct.Image) && !catalogProduct.Image.StartsWith("data:")) return catalogProduct.Image;
        return null;
    }

    public async Task<List<ProductResponseDto>> GetUserProductsAsync(string userId, string role, CancellationToken cancellationToken = default)
    {
        // Liste hafif projeksiyonla gelir: tam Image DB'den çekilmez, yalnız ThumbnailImage taşınır.
        List<ProductResponseDto> products;
        if (role == Roles.Seller)
        {
            products = await _productRepository.GetProductSummariesBySellerAsync(userId, cancellationToken);
        }
        else if (role == Roles.Mfr)
        {
            products = await _productRepository.GetProductSummariesByManufacturerAsync(userId, cancellationToken);
        }
        else
        {
            throw new UnauthorizedAccessException(Messages.Auth.Forbidden);
        }

        MaskCustomerInfoForManufacturer(role, products);
        return products;
    }

    public async Task<PagedResultDto<ProductResponseDto>> GetActiveOrdersAsync(string userId, string role, ActiveOrdersRequest request, CancellationToken cancellationToken = default)
    {
        EnsureTradeRole(role);
        var (items, totalCount) = await _productRepository.GetActivePageAsync(
            new ActiveOrderQuery(
                userId, role == Roles.Seller, request.Tab, request.Search,
                Descending: request.Sort != ActiveOrdersRequest.OldestFirst, request.Page, request.PageSize),
            cancellationToken);

        MaskCustomerInfoForManufacturer(role, items);
        return new PagedResultDto<ProductResponseDto>
        {
            Items = items,
            TotalCount = totalCount,
            HasMore = request.Page * request.PageSize < totalCount,
        };
    }

    public Task<ActiveOrderCountsDto> GetActiveOrderCountsAsync(string userId, string role, CancellationToken cancellationToken = default)
    {
        EnsureTradeRole(role);
        return _productRepository.GetActiveCountsAsync(userId, asSeller: role == Roles.Seller, cancellationToken);
    }

    private static void EnsureTradeRole(string role)
    {
        if (role != Roles.Seller && role != Roles.Mfr)
        {
            throw new UnauthorizedAccessException(Messages.Auth.Forbidden);
        }
    }

    /// <summary>
    /// Üretici müşteri adı/adresi görmemeli — projeksiyonlar bu alanları taşır,
    /// üretici rolüne dönen tüm liste yanıtlarında burada maskelenir.
    /// </summary>
    private static void MaskCustomerInfoForManufacturer(string role, IEnumerable<ProductResponseDto> products)
    {
        if (role != Roles.Mfr) return;

        foreach (var p in products)
        {
            p.CustomerName = null;
            p.ShippingAddress = null;
        }
    }

    public async Task<PagedResultDto<ProductResponseDto>> GetArchivedProductsAsync(string userId, string role, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        EnsureTradeRole(role);
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var (items, totalCount) = await _productRepository.GetArchivedSummariesPageAsync(
            userId, asSeller: role == Roles.Seller, page, pageSize, cancellationToken);

        MaskCustomerInfoForManufacturer(role, items);

        return new PagedResultDto<ProductResponseDto>
        {
            Items = items,
            TotalCount = totalCount,
            HasMore = page * pageSize < totalCount,
        };
    }

    public async Task<ProductResponseDto> CreateOrderAsync(string sellerId, string sellerName, CreateProductDto dto, CancellationToken cancellationToken = default)
    {
        if (dto == null || string.IsNullOrWhiteSpace(dto.Code))
        {
            throw new ArgumentException(Messages.Order.InvalidProductData);
        }

        if (string.IsNullOrWhiteSpace(dto.ManufacturerId))
        {
            throw new ArgumentException(Messages.Order.ManufacturerRequired);
        }

        // Katalog referansı: tam görsel siparişe kopyalanmaz, yalnız küçük thumbnail taşınır.
        // Tam görsel detay yanıtında katalogtan çözülür (bkz. GetProductByIdAsync).
        string? image = dto.Image;
        string? thumbnail = dto.ThumbnailImage;
        if (!string.IsNullOrWhiteSpace(dto.CatalogProductId))
        {
            var catalogProduct = await _catalogRepository.GetByIdAsync(dto.CatalogProductId, cancellationToken);
            EnsureOwnCatalogProduct(catalogProduct, sellerId);
            image = null;
            thumbnail = ResolveCatalogThumbnail(dto.ThumbnailImage, catalogProduct);
        }

        var orderId = (dto.RequestId ?? Guid.NewGuid()).ToString();
        if (dto.RequestId != null && await FindRepeatedOrderAsync(orderId, sellerId, dto, cancellationToken) is { } repeated)
        {
            return MapToResponseDto(repeated);
        }

        Product NewOrder(string manufacturerName) => new()
        {
            Id = orderId,
            Code = dto.Code,
            Image = image,
            ThumbnailImage = thumbnail,
            CatalogProductId = string.IsNullOrWhiteSpace(dto.CatalogProductId) ? null : dto.CatalogProductId,
            Text = dto.Text,
            Length = dto.Length,
            Extras = dto.Extras,
            Quantity = dto.Quantity < 1 ? 1 : dto.Quantity,
            EtsyReceiptId = dto.EtsyReceiptId,
            EtsyTransactionId = dto.EtsyTransactionId,
            CustomerName = dto.CustomerName,
            ShippingAddress = dto.ShippingAddress,
            ManufacturerId = dto.ManufacturerId,
            // Ad istemciden alınmaz; siparişte yalnız gerçek üretici görünür.
            ManufacturerName = manufacturerName,
            SellerId = sellerId,
            SellerName = sellerName,
            CreatedAt = DateTime.UtcNow,
            Status = OrderStatus.Awaiting,
            IsPendingApproval = true,
            Completed = false,
            IsDefective = false,
            // Satıcının kendi girdiği sipariş okunmuştur; Etsy'den kendiliğinden gelen yeni sayılır.
            IsReadBySeller = dto.EtsyTransactionId == null,
            IsReadByMfr = false,
            Logs = new List<OrderLog>
            {
                new OrderLog
                {
                    Timestamp = DateTime.UtcNow.ToString("o"),
                    Status = OrderStatus.Awaiting,
                    Message = "Sipariş oluşturuldu ve üretici onayına gönderildi.",
                    UserId = sellerId,
                    UserName = sellerName
                }
            }
        };

        ValidateImageSize(image, "Sipariş görseli");

        Product order;
        try
        {
            order = await _transactionRunner.RunAsync(async () =>
            {
                // İzin, sipariş kaydıyla aynı işlemde okunur: kapanan hesaba veya kesilen bağlantıya sipariş gitmez.
                var manufacturer = await ValidateManufacturerAsync(sellerId, dto.ManufacturerId, cancellationToken);
                var created = NewOrder(manufacturer.Username);
                created.PaidWithPurchasedCredit = await _creditsService.DeductForOrderAsync(created);
                created.Image = await _imageStorageService.StoreImageAsync(created.Image);
                await _productRepository.AddAsync(created);
                return created;
            });
        }
        catch (DbUpdateException) when (dto.RequestId != null)
        {
            // Aynı istek eşzamanlı iki kez geldiyse siparişi diğeri oluşturmuştur (kimlik tekildir). Başka bir hata yutulmaz.
            if (await FindRepeatedOrderAsync(orderId, sellerId, dto, cancellationToken) is not { } existing) throw;
            return MapToResponseDto(existing);
        }

        await _notificationService.NotifyUsersAsync(new[] { order.ManufacturerId, sellerId }, SignalRMethods.ReceiveOrderUpdate, order.Id);

        return MapToResponseDto(order);
    }

    /// <summary>Aynı istek kimliğiyle daha önce açılmış sipariş; yoksa null. Kimlik başka bir sipariş için kullanıldıysa hata verir.</summary>
    private async Task<Product?> FindRepeatedOrderAsync(string orderId, string sellerId, CreateProductDto dto, CancellationToken cancellationToken)
    {
        var existing = await _productRepository.GetByIdAsync(orderId, cancellationToken);
        if (existing == null) return null;

        var isSameRequest = existing.SellerId == sellerId
            && existing.Code == dto.Code
            && existing.ManufacturerId == dto.ManufacturerId
            && existing.CatalogProductId == (string.IsNullOrWhiteSpace(dto.CatalogProductId) ? null : dto.CatalogProductId)
            && (string.IsNullOrEmpty(dto.ThumbnailImage) || existing.ThumbnailImage == dto.ThumbnailImage)
            && existing.Text == dto.Text
            && existing.Length == dto.Length
            && HasSameExtras(existing.Extras, dto.Extras);
        return isSameRequest ? existing : throw new ConflictException(Messages.Order.RequestAlreadyUsed);
    }

    private static bool HasSameExtras(Dictionary<string, ExtraValue>? first, Dictionary<string, ExtraValue>? second)
    {
        first ??= new Dictionary<string, ExtraValue>();
        second ??= new Dictionary<string, ExtraValue>();
        return first.Count == second.Count
            && first.All(field => second.TryGetValue(field.Key, out var other) && other.Value == field.Value.Value);
    }

    public async Task<ProductResponseDto> UpdateProductAsync(string sellerId, string orderId, UpdateProductDto dto, CancellationToken cancellationToken = default)
    {
        if (dto == null || string.IsNullOrWhiteSpace(dto.Code))
        {
            throw new ArgumentException(Messages.Order.InvalidProductData);
        }

        if (string.IsNullOrWhiteSpace(dto.ManufacturerId))
        {
            throw new ArgumentException(Messages.Order.ManufacturerRequired);
        }

        var (updated, oldMfrId) = await _transactionRunner.RunAsync(
            () => ApplyUpdateAsync(sellerId, orderId, dto, cancellationToken), cancellationToken);

        var usersToNotify = new[] { sellerId, updated.ManufacturerId, oldMfrId }.Distinct().ToList();
        await _notificationService.NotifyUsersAsync(usersToNotify, SignalRMethods.ReceiveOrderUpdate, updated.Id);

        return MapToResponseDto(updated);
    }

    private async Task<(Product Order, string OldManufacturerId)> ApplyUpdateAsync(string sellerId, string orderId, UpdateProductDto dto, CancellationToken cancellationToken)
    {
        var manufacturer = await ValidateManufacturerAsync(sellerId, dto.ManufacturerId, cancellationToken);
        var existing = await _productRepository.GetByIdAsync(orderId, cancellationToken);
        if (existing == null)
        {
            throw new KeyNotFoundException(Messages.Order.NotFound);
        }

        if (existing.SellerId != sellerId)
        {
            throw new UnauthorizedAccessException("Bu siparişi düzenleme yetkiniz yok!");
        }

        if (!OrderStatus.IsEditableBySeller(OrderWorkflowService.ResolveCurrentStatus(existing)))
        {
            throw new BusinessRuleException(Messages.Order.NotEditable);
        }

        if (dto.Revision != null && dto.Revision != existing.Logs.Count)
        {
            throw new ConflictException(Messages.Order.ChangedMeanwhile);
        }

        string oldMfrId = existing.ManufacturerId;

        string? oldImage = existing.Image;
        string? newImage = dto.Image;

        if (!string.IsNullOrWhiteSpace(dto.CatalogProductId))
        {
            // Katalog referansı (korunuyor ya da yeni kuruluyor): tam görsel siparişte tutulmaz.
            // Ürün sonradan katalogdan silinmişse siparişin kendi referansı ve küçük görseli korunur.
            var catalogProduct = await _catalogRepository.GetByIdAsync(dto.CatalogProductId, cancellationToken);
            var isSameImage = dto.CatalogProductId == existing.CatalogProductId && dto.ThumbnailImage == existing.ThumbnailImage;
            if (catalogProduct != null || dto.CatalogProductId != existing.CatalogProductId)
            {
                EnsureOwnCatalogProduct(catalogProduct, sellerId);
                existing.CatalogProductId = dto.CatalogProductId;
                existing.ThumbnailImage = ResolveCatalogThumbnail(dto.ThumbnailImage, catalogProduct);
            }

            // Katalog görseli sonradan değiştiyse siparişte eski görselin kopyası durur (KeepCatalogImageAsync);
            // satıcı görsele dokunmadıysa o kopya korunur.
            if (!isSameImage) existing.Image = null;
            if (!isSameImage && !string.IsNullOrEmpty(oldImage))
            {
                await _imageCleanupService.DeleteOrderImageIfUnusedAsync(oldImage, sellerId, orderId);
            }
        }
        else
        {
            bool hadCatalogReference = existing.CatalogProductId != null;
            existing.CatalogProductId = null;

            if (newImage != oldImage)
            {
                existing.Image = await _imageStorageService.ResolveUpdatedImageAsync(
                    oldImage, newImage, "Sipariş görseli",
                    old => _imageCleanupService.DeleteOrderImageIfUnusedAsync(old, sellerId, orderId));

                // Görsel değiştiğinde thumbnail'i de senkronize et: görsel silindiyse thumbnail de temizlenir.
                existing.ThumbnailImage = string.IsNullOrEmpty(newImage) ? null : dto.ThumbnailImage;
            }
            else if (hadCatalogReference && string.IsNullOrEmpty(newImage))
            {
                // Katalog referansı kaldırıldı ve yerine görsel konmadı: thumbnail da temizlenir.
                existing.ThumbnailImage = null;
            }
        }

        existing.Code = dto.Code;
        existing.Text = dto.Text;
        existing.Length = dto.Length;
        existing.Extras = dto.Extras;
        existing.ManufacturerId = dto.ManufacturerId;
        existing.ManufacturerName = manufacturer.Username;

        if (existing.Status == OrderStatus.Broken)
        {
            existing.Status = OrderStatus.Corrected;
            existing.IsPendingApproval = true;
        }
        else if (string.IsNullOrEmpty(existing.Status))
        {
            existing.Status = OrderStatus.Awaiting;
            existing.IsPendingApproval = true;
        }

        existing.Logs ??= new List<OrderLog>();

        existing.Logs.Add(new OrderLog
        {
            Timestamp = DateTime.UtcNow.ToString("o"),
            Status = existing.Status,
            Message = existing.Status == OrderStatus.Corrected
                ? "Sipariş detayları satıcı tarafından düzeltildi ve tekrar gönderildi."
                : "Sipariş detayları satıcı tarafından güncellendi.",
            UserId = sellerId,
            UserName = existing.SellerName
        });

        existing.IsReadBySeller = true;
        existing.IsReadByMfr = false;
        await _productRepository.SaveAsync(existing);

        return (existing, oldMfrId);
    }

    public async Task<ProductResponseDto?> GetProductByIdAsync(string userId, string role, string orderId, CancellationToken cancellationToken = default)
    {
        var product = await _productRepository.GetByIdAsync(orderId, cancellationToken);
        if (product == null) return null;

        if (role == Roles.Seller && product.SellerId != userId) return null;
        if (role == Roles.Mfr && product.ManufacturerId != userId) return null;

        var response = MapToResponseDto(product, includeCustomerInfo: role != Roles.Mfr);

        // Katalog referanslı siparişte tam görsel satırda tutulmaz; detayda katalogtan çözülür.
        // Katalog ürünü silinmişse thumbnail ile devam edilir (görsel yoksa kart görseli kalır).
        if (response.Image == null && product.CatalogProductId != null)
        {
            var catalogProduct = await _catalogRepository.GetByIdAsync(product.CatalogProductId, cancellationToken);
            response.Image = catalogProduct?.Image;
        }

        return response;
    }

    public async Task<ProductResponseDto?> GetProductSummaryAsync(string userId, string role, string orderId, CancellationToken cancellationToken = default)
    {
        if (role != Roles.Seller && role != Roles.Mfr) return null;

        var summary = await _productRepository.GetSummaryAsync(orderId, userId, asSeller: role == Roles.Seller, cancellationToken);
        if (summary != null) MaskCustomerInfoForManufacturer(role, new[] { summary });
        return summary;
    }

    public Task<List<string>> MarkStatusAsReadAsync(string userId, string role, string status)
        => _productRepository.MarkProductsAsReadAsync(userId, role, status);

    /// <summary>Detay eşlemesinin tek kaynağı <see cref="ProductMappings.ToDetailDto"/>'dur.</summary>
    private static ProductResponseDto MapToResponseDto(Product product, bool includeCustomerInfo = true)
        => ProductMappings.ToDetailDto(product, includeCustomerInfo);

}
