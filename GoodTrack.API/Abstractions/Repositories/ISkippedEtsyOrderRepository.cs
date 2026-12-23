using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using GoodTrack.API.Models;

namespace GoodTrack.API.Abstractions.Repositories;

/// <summary>Kredi yetmediği için aktarılamayan Etsy siparişlerinin kaydı.</summary>
public interface ISkippedEtsyOrderRepository
{
    Task<int> CountAsync(string sellerId, CancellationToken cancellationToken = default);

    /// <summary>Bekleyenleri ekler; zaten kayıtlı olanlara dokunmaz.</summary>
    Task AddMissingAsync(string sellerId, IReadOnlyCollection<SkippedEtsyOrder> orders, CancellationToken cancellationToken = default);

    /// <summary>Etsy siparişinin (receipt), <paramref name="stillSkipped"/> dışındaki kayıtlarını siler.</summary>
    Task RemoveResolvedForReceiptAsync(string sellerId, long receiptId, IReadOnlyCollection<SkippedEtsyOrder> stillSkipped, CancellationToken cancellationToken = default);

    /// <summary>Mağazanın, <paramref name="stillSkipped"/> dışındaki kayıtlarını siler.</summary>
    Task RemoveResolvedForShopAsync(string sellerId, string shopId, IReadOnlyCollection<SkippedEtsyOrder> stillSkipped, CancellationToken cancellationToken = default);
}
