using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using GoodTrack.API.Models;

namespace GoodTrack.API.Abstractions.Repositories;

/// <summary>
/// EtsyConnection kalıcılığı için repository. Diğer entity'lerle tutarlı olsun diye
/// Etsy akışları AppDbContext'e doğrudan erişmek yerine bunu kullanır.
/// </summary>
public interface IEtsyConnectionRepository
{
    Task<EtsyConnection?> GetAsync(string userId, string shopId, CancellationToken cancellationToken = default);
    Task<List<EtsyConnection>> GetAllForUserAsync(string userId, CancellationToken cancellationToken = default);
    Task<List<EtsyConnection>> GetActiveForUserAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>Mağazanın AKTİF bağlantıları (webhook için). Aynı mağazayı birden çok GoodTrack hesabı bağlamış olabilir.</summary>
    Task<List<EtsyConnection>> GetActiveByShopIdAsync(string shopId, CancellationToken cancellationToken = default);

    /// <summary>Aktif Etsy bağlantısı olan aktif kullanıcıların id'leri (otomatik eşitleme için).</summary>
    Task<List<string>> GetUserIdsWithActiveConnectionAsync(CancellationToken cancellationToken = default);

    /// <summary>İzlenen bağlantıyı veritabanındaki güncel değerlerle yeniler.</summary>
    Task ReloadAsync(EtsyConnection connection, CancellationToken cancellationToken = default);

    /// <summary>Bağlantıyı silinmek üzere işaretler (SaveChangesAsync çağrılana kadar kalıcı olmaz).</summary>
    void Remove(EtsyConnection connection);

    /// <summary>Yeni bir bağlantıyı context'e ekler (SaveChangesAsync çağrılana kadar kalıcı olmaz).</summary>
    Task AddAsync(EtsyConnection connection, CancellationToken cancellationToken = default);

    /// <summary>Bekleyen değişiklikleri (yeni eklenen veya izlenen entity mutasyonları) kalıcı hale getirir.</summary>
    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
