using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using GoodTrack.API.Abstractions.Repositories;
using GoodTrack.API.Models;
using GoodTrack.API.Constants;
using GoodTrack.API.DTOs.Product;
using GoodTrack.API.Utils;

namespace GoodTrack.API.Infrastructure.Repositories;

public sealed class PostgresProductRepository : IProductRepository
{
    private static readonly string[] ImageColumns =
        { nameof(Product.Image), nameof(Product.ThumbnailImage), nameof(Product.DefectImage) };

    private readonly AppDbContext _context;

    public PostgresProductRepository(AppDbContext context)
    {
        _context = context;
    }

    public async Task<Product?> GetByIdAsync(string id, CancellationToken cancellationToken = default)
    {
        return await _context.Products.FindAsync(new object?[] { id }, cancellationToken);
    }

    public async Task<bool> IsImageUsedBySellerAsync(string sellerId, string imageUrl, string? excludeProductId, CancellationToken cancellationToken = default)
    {
        return await _context.Products
            .AsNoTracking()
            .AnyAsync(p => p.SellerId == sellerId
                && p.Image == imageUrl
                && (excludeProductId == null || p.Id != excludeProductId), cancellationToken);
    }

    public async Task<bool> IsDefectImageUsedBySellerAsync(string sellerId, string imageUrl, string excludeProductId, CancellationToken cancellationToken = default)
    {
        return await _context.Products
            .AsNoTracking()
            .AnyAsync(p => p.SellerId == sellerId
                && p.Id != excludeProductId
                && p.DefectImage == imageUrl, cancellationToken);
    }

    /// <summary>Liste projeksiyonunun tek kaynağı <see cref="ProductMappings.SummaryProjection"/>'dır.</summary>
    private static readonly Expression<Func<Product, ProductResponseDto>> SummaryProjection = ProductMappings.SummaryProjection;

    public async Task<List<ProductResponseDto>> GetProductSummariesBySellerAsync(string sellerId, CancellationToken cancellationToken = default)
    {
        // Ana liste yalnız aktif akışı taşır; arşivlenmiş (kargolandı/iptal) siparişler
        // ayrı sayfalı arşiv sorgusundan döner (GetArchivedSummariesPageAsync).
        return await _context.Products
            .AsNoTracking()
            .Where(p => p.SellerId == sellerId && p.ArchivedAt == null)
            .Select(SummaryProjection)
            .ToListAsync(cancellationToken);
    }

    public async Task<List<ProductResponseDto>> GetProductSummariesByManufacturerAsync(string mfrId, CancellationToken cancellationToken = default)
    {
        // Üretici için to_ship terminal sayılır: satıcı "doğru" dediğinde sipariş
        // üreticinin aktif listesinden düşer ve arşive geçer.
        return await _context.Products
            .AsNoTracking()
            .Where(p => p.ManufacturerId == mfrId && p.ArchivedAt == null && p.Status != OrderStatus.ToShip)
            .Select(SummaryProjection)
            .ToListAsync(cancellationToken);
    }

    private IQueryable<Product> OrdersOf(string userId, bool asSeller)
        => _context.Products.AsNoTracking().Where(p => (asSeller ? p.SellerId : p.ManufacturerId) == userId);

    /// <summary>Kullanıcının sekmelerinde görünen siparişler; geri kalanların hepsi arşivdedir.</summary>
    private IQueryable<Product> ActiveOrdersOf(string userId, bool asSeller)
    {
        var closed = OrderTabs.ClosedStatuses(asSeller);
        return OrdersOf(userId, asSeller).Where(p => p.ArchivedAt == null && !closed.Contains(p.Status));
    }

    public async Task<(List<ProductResponseDto> Items, int TotalCount)> GetActivePageAsync(ActiveOrderQuery query, CancellationToken cancellationToken = default)
    {
        var statuses = OrderTabs.StatusesOf(query.Tab, query.AsSeller);
        var orders = ActiveOrdersOf(query.UserId, query.AsSeller).Where(p => statuses.Contains(p.Status));
        // Aynı andaki siparişler id ile sıralanır; yoksa sayfalar arasında kayıt tekrarlanır veya atlanırdı.
        var sorted = query.Descending
            ? orders.OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id)
            : orders.OrderBy(p => p.CreatedAt).ThenBy(p => p.Id);
        var skip = (query.Page - 1) * query.PageSize;

        if (string.IsNullOrWhiteSpace(query.Search))
        {
            var totalCount = await orders.CountAsync(cancellationToken);
            var items = await sorted.Skip(skip).Take(query.PageSize).Select(SummaryProjection).ToListAsync(cancellationToken);
            return (items, totalCount);
        }

        var matches = await FindMatchesAsync(sorted, query, cancellationToken);
        var pageIds = matches.Skip(skip).Take(query.PageSize).ToList();
        var page = await orders.Where(p => pageIds.Contains(p.Id)).Select(SummaryProjection).ToListAsync(cancellationToken);
        return (page.OrderBy(o => pageIds.IndexOf(o.Id)).ToList(), matches.Count);
    }

    /// <summary>
    /// Aramaya uyan siparişlerin id'leri, verilen sırayla. Türkçe harfler ve ek alanlar veritabanında güvenilir biçimde
    /// eşleştirilemediği için yalnız aranan alanlar (görseller hariç) okunup burada karşılaştırılır.
    /// </summary>
    private static async Task<List<string>> FindMatchesAsync(IQueryable<Product> orders, ActiveOrderQuery query, CancellationToken cancellationToken)
    {
        var search = TextFolding.Fold(query.Search!.Trim());
        var candidates = await orders
            .Select(p => new { p.Id, p.Code, p.Text, p.CustomerName, p.ManufacturerName, p.SellerName, p.EtsyReceiptId, p.Extras })
            .ToListAsync(cancellationToken);

        return candidates
            .Where(p => new[]
                {
                    p.Code, p.Text, p.ManufacturerName, p.SellerName, p.EtsyReceiptId?.ToString(),
                    // Üretici müşteri adını göremez; arayarak da öğrenememelidir.
                    query.AsSeller ? p.CustomerName : null
                }
                .Concat(p.Extras?.Values.Select(field => field.Value) ?? Enumerable.Empty<string?>())
                .Any(value => !string.IsNullOrEmpty(value) && TextFolding.Fold(value).Contains(search, StringComparison.Ordinal)))
            .Select(p => p.Id)
            .ToList();
    }

    public async Task<ActiveOrderCountsDto> GetActiveCountsAsync(string userId, bool asSeller, CancellationToken cancellationToken = default)
    {
        var groups = await ActiveOrdersOf(userId, asSeller)
            .GroupBy(p => new { p.Status, IsRead = asSeller ? p.IsReadBySeller : p.IsReadByMfr })
            .Select(g => new { g.Key.Status, g.Key.IsRead, Count = g.Count() })
            .ToListAsync(cancellationToken);

        return new ActiveOrderCountsDto
        {
            Total = groups.Sum(g => g.Count),
            Unread = groups
                .Where(g => !g.IsRead)
                .GroupBy(g => OrderTabs.TabOf(g.Status, asSeller))
                .ToDictionary(tab => tab.Key, tab => tab.Sum(g => g.Count))
        };
    }

    public Task<ProductResponseDto?> GetSummaryAsync(string id, string userId, bool asSeller, CancellationToken cancellationToken = default)
    {
        return ActiveOrdersOf(userId, asSeller)
            .Where(p => p.Id == id)
            .Select(SummaryProjection)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<(List<ProductResponseDto> Items, int TotalCount)> GetArchivedSummariesPageAsync(
        string userId, bool asSeller, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        // Arşiv, etkin listenin tam tersidir. ArchivedAt boş olabilir: üreticide biten to_ship siparişlerinde
        // ve arşiv alanı eklenmeden önce kapanmış eski siparişlerde.
        var closed = OrderTabs.ClosedStatuses(asSeller);
        var query = OrdersOf(userId, asSeller).Where(p => p.ArchivedAt != null || closed.Contains(p.Status));

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(p => p.ArchivedAt ?? p.CreatedAt)
            .ThenByDescending(p => p.Id) // Aynı andaki kayıtlar için deterministik sıra.
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(SummaryProjection)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    public Task<HashSet<long>> GetExistingEtsyTransactionsAsync(string sellerId, IReadOnlyCollection<long> transactionKeys, CancellationToken cancellationToken = default)
    {
        return _context.Products
            .AsNoTracking()
            .Where(p => p.SellerId == sellerId && p.EtsyTransactionId != null && transactionKeys.Contains(p.EtsyTransactionId.Value))
            .Select(p => p.EtsyTransactionId!.Value)
            .ToHashSetAsync(cancellationToken);
    }

    public Task<List<string>> GetIdsByEtsyReceiptAsync(string sellerId, long receiptId, CancellationToken cancellationToken = default)
    {
        return _context.Products
            .AsNoTracking()
            .Where(p => p.SellerId == sellerId && p.EtsyReceiptId == receiptId)
            .Select(p => p.Id)
            .ToListAsync(cancellationToken);
    }

    public Task KeepCatalogImageAsync(string sellerId, string catalogProductId, string image, CancellationToken cancellationToken = default)
        => _context.Products
            .Where(p => p.SellerId == sellerId && p.CatalogProductId == catalogProductId && p.Image == null && p.SlimmedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(p => p.Image, image), cancellationToken);

    public Task AddAsync(Product product, CancellationToken cancellationToken = default)
    {
        _context.Products.Add(product);
        return _context.SaveChangesAsync(cancellationToken);
    }

    public async Task SaveAsync(Product product, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(product.Id))
        {
            product.Id = Guid.NewGuid().ToString();
            await _context.Products.AddAsync(product, cancellationToken);
        }
        else
        {
            MarkForUpdate(product);
        }

        await _context.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Görseller yüzlerce KB'tır; değişmediyse yeniden yazılmaz. Diğer alanların tamamı yazılır,
    /// çünkü yerinde eklenen <see cref="Product.Logs"/> kaydını EF kendiliğinden fark etmez.
    /// </summary>
    private void MarkForUpdate(Product product)
    {
        var entry = _context.Entry(product);
        var unchangedImages = entry.State == EntityState.Detached
            ? new List<PropertyEntry>()
            : ImageColumns.Select(column => entry.Property(column)).Where(image => !image.IsModified).ToList();

        _context.Products.Update(product);
        unchangedImages.ForEach(image => image.IsModified = false);
    }

    public async Task<List<string>> MarkProductsAsReadAsync(string userId, string role, string status, CancellationToken cancellationToken = default)
    {
        var asSeller = role == Roles.Seller;
        var statuses = OrderTabs.StatusesOf(status, asSeller);
        var ids = await OrdersOf(userId, asSeller)
            .Where(p => !(asSeller ? p.IsReadBySeller : p.IsReadByMfr) && statuses.Contains(p.Status))
            .Select(p => p.Id)
            .ToListAsync(cancellationToken);
        if (ids.Count == 0)
        {
            return ids;
        }

        // Yalnız okunan id'ler güncellenir: bu sırada gelen sipariş görülmeden okundu sayılmaz.
        var marked = _context.Products.Where(p => ids.Contains(p.Id));
        await (asSeller
            ? marked.ExecuteUpdateAsync(setters => setters.SetProperty(p => p.IsReadBySeller, true), cancellationToken)
            : marked.ExecuteUpdateAsync(setters => setters.SetProperty(p => p.IsReadByMfr, true), cancellationToken));
        return ids;
    }

    public async Task<int> SlimOrdersArchivedBeforeAsync(DateTime cutoffUtc, CancellationToken cancellationToken = default)
    {
        // "Başkalaşım": ağır alanlar (base64 görseller, katalog referansı) ve müşteri PII'ı
        // (ad, adres) kalıcı temizlenir; satır minimum veriyle arşivde görünmeye devam eder.
        // ExecuteUpdate ile ağır base64 belleğe yüklenmeden doğrudan DB'de boşaltılır.
        return await _context.Products
            .Where(p => p.ArchivedAt != null && p.ArchivedAt < cutoffUtc && p.SlimmedAt == null)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(p => p.Image, (string?)null)
                .SetProperty(p => p.ThumbnailImage, (string?)null)
                .SetProperty(p => p.DefectImage, (string?)null)
                .SetProperty(p => p.CatalogProductId, (string?)null)
                .SetProperty(p => p.CustomerName, (string?)null)
                .SetProperty(p => p.ShippingAddress, (string?)null)
                .SetProperty(p => p.SlimmedAt, DateTime.UtcNow), cancellationToken);
    }
}
