using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using GoodTrack.API.Abstractions.Repositories;
using GoodTrack.API.Models;

namespace GoodTrack.API.Infrastructure.Repositories;

public sealed class PostgresSkippedEtsyOrderRepository : ISkippedEtsyOrderRepository
{
    private readonly AppDbContext _context;

    public PostgresSkippedEtsyOrderRepository(AppDbContext context)
    {
        _context = context;
    }

    public Task<int> CountAsync(string sellerId, CancellationToken cancellationToken = default)
        => _context.SkippedEtsyOrders.CountAsync(s => s.SellerId == sellerId, cancellationToken);

    public Task<List<long>> GetReceiptIdsForShopAsync(string sellerId, string shopId, CancellationToken cancellationToken = default)
        => _context.SkippedEtsyOrders
            .Where(s => s.SellerId == sellerId && s.ShopId == shopId)
            .Select(s => s.ReceiptId)
            .Distinct()
            .ToListAsync(cancellationToken);

    public async Task AddMissingAsync(string sellerId, IReadOnlyCollection<SkippedEtsyOrder> orders, CancellationToken cancellationToken = default)
    {
        if (orders.Count == 0) return;

        var ids = TransactionIds(orders);
        var known = await _context.SkippedEtsyOrders
            .Where(s => s.SellerId == sellerId && ids.Contains(s.TransactionId))
            .Select(s => s.TransactionId)
            .ToListAsync(cancellationToken);
        var missing = orders.Where(o => !known.Contains(o.TransactionId)).DistinctBy(o => o.TransactionId).ToList();
        if (missing.Count == 0) return;

        _context.SkippedEtsyOrders.AddRange(missing);
        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException) when (!cancellationToken.IsCancellationRequested)
        {
            // Etsy aynı bildirimi eşzamanlı iki kez gönderdiyse kaydı diğeri eklemiştir. Başka bir hata yutulmaz.
            Detach(missing);
            var saved = await _context.SkippedEtsyOrders
                .CountAsync(s => s.SellerId == sellerId && ids.Contains(s.TransactionId), cancellationToken);
            if (saved < ids.Count) throw;
        }

        // Silme ExecuteDelete ile yapılır; izlenen kopya kalırsa aynı kayıt yeniden eklenemez.
        Detach(missing);
    }

    public Task RemoveResolvedForReceiptAsync(string sellerId, long receiptId, IReadOnlyCollection<SkippedEtsyOrder> stillSkipped, CancellationToken cancellationToken = default)
    {
        var ids = TransactionIds(stillSkipped);
        return _context.SkippedEtsyOrders
            .Where(s => s.SellerId == sellerId && s.ReceiptId == receiptId && !ids.Contains(s.TransactionId))
            .ExecuteDeleteAsync(cancellationToken);
    }

    public Task RemoveForShopAsync(string sellerId, string shopId, CancellationToken cancellationToken = default)
        => _context.SkippedEtsyOrders
            .Where(s => s.SellerId == sellerId && s.ShopId == shopId)
            .ExecuteDeleteAsync(cancellationToken);

    private static List<long> TransactionIds(IEnumerable<SkippedEtsyOrder> orders)
        => orders.Select(o => o.TransactionId).Distinct().ToList();

    private void Detach(List<SkippedEtsyOrder> orders)
    {
        foreach (var order in orders)
        {
            _context.Entry(order).State = EntityState.Detached;
        }
    }
}
