using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using GoodTrack.API.DTOs.Etsy;

namespace GoodTrack.API.Abstractions.Services;

/// <summary>Etsy siparişlerini GoodTrack siparişine çevirir.</summary>
public interface IEtsyReceiptImporter
{
    /// <summary>Siparişleri tek tek aktarır; birinin hatası diğerlerini durdurmaz, sayaca yazılır.</summary>
    Task<EtsyOrderSyncResult> ImportAsync(string userId, string shopId, IReadOnlyList<EtsyReceipt> receipts, CancellationToken cancellationToken = default);

    /// <summary>Kilidi çağıranda olan tek siparişi aktarır; hata çağırana iletilir.</summary>
    Task<EtsyOrderSyncResult> ImportLockedAsync(string userId, string shopId, EtsyReceipt receipt, CancellationToken cancellationToken = default);

    /// <summary>Aktarmadan sayar: aktarılabilecek satırlar ile katalogda üreticisi seçilmemiş olanlar.</summary>
    Task<(int Importable, int Unassigned)> PreviewAsync(string userId, IReadOnlyList<EtsyReceipt> receipts, CancellationToken cancellationToken = default);
}
