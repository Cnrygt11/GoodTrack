using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using GoodTrack.API.Abstractions.Repositories;
using GoodTrack.API.Abstractions.Services;
using GoodTrack.API.DTOs.Etsy;
using GoodTrack.API.Models;

namespace GoodTrack.API.Services.Etsy;

/// <summary>Bir eşitlemede hangi Etsy siparişlerinin ele alınacağını belirler.</summary>
public sealed class EtsyReceiptReader : IEtsyReceiptReader
{
    /// <summary>Eşitlemede geriye dönük taranan süre.</summary>
    private static readonly TimeSpan SyncWindow = TimeSpan.FromDays(60);

    private readonly IEtsyApiClient _apiClient;
    private readonly ISkippedEtsyOrderRepository _skippedOrderRepository;
    private readonly ILogger<EtsyReceiptReader> _logger;

    public EtsyReceiptReader(IEtsyApiClient apiClient, ISkippedEtsyOrderRepository skippedOrderRepository, ILogger<EtsyReceiptReader> logger)
    {
        _apiClient = apiClient;
        _skippedOrderRepository = skippedOrderRepository;
        _logger = logger;
    }

    public Task<List<EtsyReceipt>> GetCanceledAsync(string shopId, EtsyCredentials credentials, DateTimeOffset? modifiedAfter, CancellationToken cancellationToken = default)
        => _apiClient.GetCanceledReceiptsAsync(shopId, credentials, modifiedAfter ?? DateTimeOffset.UtcNow - SyncWindow, cancellationToken);

    public async Task<EtsyReceiptSelection> GetOpenAsync(EtsyConnection shop, EtsyCredentials credentials, CancellationToken cancellationToken = default)
    {
        // Bağlantıdan önceki siparişler üreticiye zaten iletilmiş olabilir; satıcı onları ayrıca seçer.
        var windowStart = DateTimeOffset.UtcNow - SyncWindow;
        var connectedAt = ConnectedAt(shop);
        var since = connectedAt > windowStart ? connectedAt : windowStart;
        var recent = await _apiClient.GetUnshippedPaidReceiptsAsync(shop.EtsyShopId, credentials, since, null, cancellationToken);
        var (waiting, failed) = await GetWaitingAsync(shop, credentials, recent, cancellationToken);
        return new EtsyReceiptSelection(recent.Concat(waiting).ToList(), failed);
    }

    private static DateTimeOffset ConnectedAt(EtsyConnection shop) => new(DateTime.SpecifyKind(shop.ConnectedAt, DateTimeKind.Utc));

    public async Task<List<EtsyReceipt>> GetOlderAsync(EtsyConnection shop, EtsyCredentials credentials, CancellationToken cancellationToken = default)
    {
        var windowStart = DateTimeOffset.UtcNow - SyncWindow;
        var connectedAt = ConnectedAt(shop);
        return connectedAt <= windowStart
            ? new List<EtsyReceipt>()
            : await _apiClient.GetUnshippedPaidReceiptsAsync(shop.EtsyShopId, credentials, windowStart, connectedAt, cancellationToken);
    }

    /// <summary>
    /// Kredi beklerken taranan listenin dışında kalan siparişler: bağlantıdan önce verilmiş, kargolanmış veya 60 günü
    /// geçmiş olabilir. Etsy'den tek tek doğrulanır; doğrulanamayan sipariş beklemede kalır.
    /// </summary>
    private async Task<EtsyReceiptSelection> GetWaitingAsync(EtsyConnection shop, EtsyCredentials credentials, List<EtsyReceipt> scanned, CancellationToken cancellationToken)
    {
        var waitingIds = (await _skippedOrderRepository.GetReceiptIdsForShopAsync(shop.UserId, shop.EtsyShopId, cancellationToken))
            .Except(scanned.Select(r => r.ReceiptId))
            .ToHashSet();
        if (waitingIds.Count == 0)
        {
            return new EtsyReceiptSelection(new List<EtsyReceipt>(), 0);
        }

        var failed = 0;
        var receipts = (await GetOlderAsync(shop, credentials, cancellationToken)).FindAll(r => waitingIds.Contains(r.ReceiptId));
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
                failed++;
            }
        }

        return new EtsyReceiptSelection(receipts, failed);
    }
}
