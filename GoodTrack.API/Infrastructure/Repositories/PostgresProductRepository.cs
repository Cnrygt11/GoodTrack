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

    public Task<ProductResponseDto?> GetSummaryAsync(string id, string userId, bool asSeller, CancellationToken cancellationToken = default)
    {
        return _context.Products
            .AsNoTracking()
            .Where(p => p.Id == id && (asSeller ? p.SellerId : p.ManufacturerId) == userId)
            .Select(SummaryProjection)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<(List<ProductResponseDto> Items, int TotalCount)> GetArchivedSummariesPageAsync(
        string userId, bool asSeller, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        IQueryable<Product> query;

        if (asSeller)
        {
            // Satıcı arşivi: yalnız ArchivedAt set edilmiş (shipped/cancelled) siparişler.
            query = _context.Products.AsNoTracking()
                .Where(p => p.SellerId == userId && p.ArchivedAt != null);
        }
        else
        {
            // Üretici arşivi: ArchivedAt set edilmiş VEYA to_ship statüsündeki siparişler.
            // to_ship üretici için terminal sayılır ancak ArchivedAt henüz null'dur
            // (satıcı kargolayana kadar set edilmez).
            query = _context.Products.AsNoTracking()
                .Where(p => p.ManufacturerId == userId &&
                    (p.ArchivedAt != null || p.Status == OrderStatus.ToShip));
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(p => p.ArchivedAt ?? p.CreatedAt) // to_ship'lerde ArchivedAt null; CreatedAt'e düş.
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

    public async Task MarkProductsAsReadAsync(string userId, string role, string status, CancellationToken cancellationToken = default)
    {
        var query = _context.Products.AsQueryable();

        // 1. Filter by role ownership
        if (role == Roles.Seller)
        {
            query = query.Where(p => p.SellerId == userId && !p.IsReadBySeller);
        }
        else
        {
            query = query.Where(p => p.ManufacturerId == userId && !p.IsReadByMfr);
        }

        // 2. Sekmede birlikte görünen durumlar (istemcideki statusesOfTab ile aynı olmalı)
        if (status.Equals("defective", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(p => p.Status == OrderStatus.Defective || p.Status == OrderStatus.Missing);
        }
        else if (status.Equals("shipped", StringComparison.OrdinalIgnoreCase))
        {
            if (role == Roles.Mfr)
            {
                query = query.Where(p => p.Status == OrderStatus.Shipped || p.Status == OrderStatus.Cancelled || p.Status == OrderStatus.ToShip);
            }
            else
            {
                query = query.Where(p => p.Status == OrderStatus.Shipped || p.Status == OrderStatus.Cancelled);
            }
        }
        else if (role == Roles.Seller && status.Equals("awaiting", StringComparison.OrdinalIgnoreCase))
        {
            // Düzeltilen siparişler üreticide ayrı sekmededir; satıcıda bekleyenlerle birlikte görünür.
            query = query.Where(p => p.Status == OrderStatus.Awaiting || p.Status == OrderStatus.Corrected);
        }
        else
        {
            query = query.Where(p => p.Status == status);
        }

        // 3. Execute bulk update
        if (role == Roles.Seller)
        {
            await query.ExecuteUpdateAsync(setters => setters.SetProperty(p => p.IsReadBySeller, true), cancellationToken);
        }
        else
        {
            await query.ExecuteUpdateAsync(setters => setters.SetProperty(p => p.IsReadByMfr, true), cancellationToken);
        }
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
