using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using GoodTrack.API.DTOs.Etsy;
using GoodTrack.API.Models;

namespace GoodTrack.API.Abstractions.Services;

public interface IEtsyService
{
    Task<string> GenerateOAuthUrlAsync(string userId, string keystring, string callbackUrl, string frontendUrl, CancellationToken cancellationToken = default);
    Task<EtsyConnection> ExchangeCodeForTokensAsync(string userId, string keystring, string sharedSecret, string authorizationCode, string codeVerifier, string redirectUri, CancellationToken cancellationToken = default);

    /// <summary>Bekleyen OAuth state'ini tek kullanımlık olarak tüketir; yoksa/süresi dolmuşsa null.</summary>
    Task<PendingConnectionState?> ConsumeOAuthStateAsync(string state, CancellationToken cancellationToken = default);
    Task<EtsyConnection> RefreshAccessTokenAsync(string userId, string shopId, CancellationToken cancellationToken = default);
    Task<List<EtsyConnection>> GetConnectionsAsync(string userId, CancellationToken cancellationToken = default);
    Task<EtsyConnection?> GetConnectionAsync(string userId, string shopId, CancellationToken cancellationToken = default);
    Task<List<CatalogProduct>> FetchAndImportEtsyListingsAsync(string userId, CancellationToken cancellationToken = default);
    /// <summary>Kataloğu Etsy ile eşitler; katalogda bir şey değiştiyse true döner (otomatik eşitleme).</summary>
    Task<bool> SyncCatalogAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>Tek receipt'i işler; oluşturulan/kredi yetersizliğinden atlanan sipariş sayılarını döner.</summary>
    Task<EtsyOrderSyncResult> ProcessEtsyOrderSyncAsync(string userId, string shopId, string receiptId, CancellationToken cancellationToken = default);
    Task<EtsyOrderSyncResult> ProcessEtsyOrderCancellationAsync(string userId, string shopId, string receiptId, CancellationToken cancellationToken = default);

    /// <summary>Mağaza bağlanmadan önce verilmiş, kargolanmamış siparişlerin sayısını ve kredi karşılığını hesaplar; hiçbir şey kaydetmez.</summary>
    Task<EtsyOlderOrdersPreview> PreviewOlderOrdersAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>Mağaza bağlanmadan önceki siparişleri aktarır. Yalnız satıcı kredi tutarını görüp onayladığında çağrılır.</summary>
    Task<EtsyOrderSyncResult> ImportOlderOrdersAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>Aktif mağazaların bağlantıdan sonraki siparişlerini ve son iptalleri tarar; toplam sonuç sayaçlarını döner.</summary>
    Task<EtsyOrderSyncResult> SyncRecentOrdersAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>Kredi yetmediği için aktarılamayan ve hâlâ bekleyen sipariş sayısı. Etsy'yi kapsamayan planda 0'dır.</summary>
    Task<int> CountOrdersWaitingForCreditsAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>Mağaza-başı webhook imza anahtarını günceller; bağlantı yoksa false döner.</summary>
    Task<bool> UpdateWebhookSecretAsync(string userId, string shopId, string? webhookSigningSecret, CancellationToken cancellationToken = default);

    /// <summary>Mağaza bağlantısını siler (yoksa sessizce geçer — idempotent).</summary>
    Task DisconnectShopAsync(string userId, string shopId, CancellationToken cancellationToken = default);
}
