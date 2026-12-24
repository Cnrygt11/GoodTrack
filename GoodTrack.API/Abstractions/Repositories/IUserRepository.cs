using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using GoodTrack.API.Models;
using GoodTrack.API.DTOs.Auth;

namespace GoodTrack.API.Abstractions.Repositories;

public interface IUserRepository
{
    Task<User?> GetByIdAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>Açık (deaktive edilmemiş) hesapları yalnız {Id, Username, Role} ile döner; görsel sütunları okunmaz.</summary>
    Task<List<UserDto>> GetActiveSummariesAsync(IReadOnlyCollection<string> ids, CancellationToken cancellationToken = default);

    Task<User?> GetByUsernameAsync(string username, CancellationToken cancellationToken = default);
    Task<User?> GetByEmailAsync(string email, CancellationToken cancellationToken = default);

    /// <summary>
    /// Görünür üreticileri offset ile sayfalı arar. Sonuç DB projeksiyonuyla döner: ağır
    /// <c>ProductImages</c> galerisi çekilmez (yalnız <see cref="UserProfileDto.GalleryCount"/>),
    /// avatar thumbnail'e düşer. <paramref name="name"/> isim/kullanıcı-adı araması (kasa-duyarsız),
    /// <paramref name="sort"/> sıralama ("completeness" | "name" | "city"). Toplam eşleşme sayısı da döner.
    /// </summary>
    Task<(List<UserProfileDto> Items, int TotalCount)> SearchManufacturersAsync(string? city, string? keyword, string? name, string? sort, int page, int pageSize, bool mustHaveGallery = false, bool mustHaveAvatar = false, CancellationToken cancellationToken = default);
    Task SaveAsync(User user, CancellationToken cancellationToken = default);
    /// <summary>Yönetici listesinin bir sayfası, en yeni kayıt üstte. Arama boşsa bütün kullanıcılar listelenir.</summary>
    Task<(List<UserAdminDto> Items, int TotalCount)> GetAdminUsersPageAsync(string? search, int page, int pageSize, CancellationToken cancellationToken = default);

    Task<UserStatsDto> GetUserStatsAsync(CancellationToken cancellationToken = default);
    Task<User?> GetByPasswordResetTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default);

    /// <summary>Access token'daki rol ve oturum sürümü hâlâ geçerli mi ve hesap aktif mi? (Görsel sütunları okunmaz.)</summary>
    Task<bool> IsSessionValidAsync(string userId, string role, int tokenVersion, CancellationToken cancellationToken = default);

    /// <summary>Kullanıcının taraf olduğu, karşı tarafı bekletecek (arşivlenmemiş) sipariş var mı?</summary>
    Task<bool> HasOpenOrdersAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Kullanıcının bağlantılarını, bağlantı isteklerini ve başka satıcıların kataloğundaki üretici atamalarını
    /// kaldırılmak üzere işaretler; bir sonraki <see cref="SaveAsync"/> ile birlikte kalıcı olur.
    /// </summary>
    Task RemoveTradeRelationsAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>Siparişi yoksa kullanıcıyı fiziksel siler, varsa anonimleştirir; siparişler her durumda korunur.</summary>
    Task DeleteUserAsync(string id, CancellationToken cancellationToken = default);
}
