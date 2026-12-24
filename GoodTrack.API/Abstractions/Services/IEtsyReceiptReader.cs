using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using GoodTrack.API.DTOs.Etsy;
using GoodTrack.API.Models;

namespace GoodTrack.API.Abstractions.Services;

/// <summary>Bir eşitlemede hangi Etsy siparişlerinin ele alınacağını belirler; sipariş oluşturmaz.</summary>
public interface IEtsyReceiptReader
{
    /// <summary>Verilen andan (yoksa tarama süresinin başından) sonra iptal edilen siparişler.</summary>
    Task<List<EtsyReceipt>> GetCanceledAsync(string shopId, EtsyCredentials credentials, DateTimeOffset? modifiedAfter, CancellationToken cancellationToken = default);

    /// <summary>Mağaza bağlandıktan sonra gelen kargolanmamış siparişler ile daha önce kredi yetmediği için bekleyenler.</summary>
    Task<EtsyReceiptSelection> GetOpenAsync(EtsyConnection shop, EtsyCredentials credentials, CancellationToken cancellationToken = default);

    /// <summary>Tarama süresi içinde olup mağaza bağlanmadan önce verilmiş, kargolanmamış siparişler.</summary>
    Task<List<EtsyReceipt>> GetOlderAsync(EtsyConnection shop, EtsyCredentials credentials, CancellationToken cancellationToken = default);
}

/// <param name="Receipts">Aktarılacak siparişler.</param>
/// <param name="Failed">Etsy'den doğrulanamadığı için beklemede kalan sipariş sayısı.</param>
public sealed record EtsyReceiptSelection(List<EtsyReceipt> Receipts, int Failed);
