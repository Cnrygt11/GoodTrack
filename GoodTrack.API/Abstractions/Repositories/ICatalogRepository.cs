using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using GoodTrack.API.Models;
using GoodTrack.API.DTOs.Product;

namespace GoodTrack.API.Abstractions.Repositories;

public interface ICatalogRepository
{
    Task<CatalogProduct?> GetByIdAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Katalog listesi için hafif projeksiyon: tam <c>Image</c> DB'den çekilmez (yalnız
    /// <c>ThumbnailImage</c> taşınır). Tam görsel için <see cref="GetByIdAsync"/> üzerinden
    /// detay ucu kullanılır (bkz. sipariş listesindeki aynı desen: IProductRepository).
    /// </summary>
    Task<List<CatalogProductResponseDto>> GetCatalogSummariesBySellerAsync(string sellerId, CancellationToken cancellationToken = default);
    Task<bool> HasProductCodeAsync(string sellerId, string code);

    /// <summary>
    /// Görselin (URL) satıcının başka bir katalog ürününde kullanılıp kullanılmadığını DB'de
    /// kontrol eder (satırlar belleğe yüklenmez). <paramref name="excludeCatalogProductId"/>
    /// null ise hiçbir katalog ürünü hariç tutulmaz. Yalnız data-URI OLMAYAN (legacy/harici URL)
    /// görsellerde çağrılır.
    /// </summary>
    Task<bool> IsImageUsedBySellerAsync(string sellerId, string imageUrl, string? excludeCatalogProductId, CancellationToken cancellationToken = default);
    Task SaveAsync(CatalogProduct product, CancellationToken cancellationToken = default);

    /// <summary>Ürünü siler. Etsy'den gelen ürünse aynı işlemde <see cref="HiddenEtsyListing"/> kaydı da yazılır.</summary>
    Task DeleteAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>Satıcının sildiği Etsy ürünlerini İZLENEN entity olarak döner.</summary>
    Task<List<HiddenEtsyListing>> GetHiddenEtsyListingsAsync(string sellerId, CancellationToken cancellationToken = default);

    /// <summary>Kaydı kaldırılmak üzere işaretler (<see cref="SaveChangesAsync"/> ile kalıcılaşır).</summary>
    void Unhide(HiddenEtsyListing hiddenListing);

    /// <summary>
    /// Etsy eşleştirmesi için satıcının ürünlerini yalnız kod, Extras, üretici ve ölçü alanlarıyla döner.
    /// Görseller (base64) okunmaz; otomatik eşitleme sık çalıştığından bu, veritabanı trafiğini belirler.
    /// </summary>
    Task<List<CatalogProduct>> GetMatchKeysBySellerAsync(string sellerId, CancellationToken cancellationToken = default);

    /// <summary>Verilen ürünleri İZLENEN entity olarak döner; değişiklikler <see cref="SaveChangesAsync"/> ile kaydedilir.</summary>
    Task<List<CatalogProduct>> GetTrackedByIdsAsync(string sellerId, IReadOnlyCollection<string> ids, CancellationToken cancellationToken = default);

    /// <summary>İki kullanıcının bağlantısı kesilirken satıcının kataloğundaki üretici atamalarını boşaltır; hangisinin satıcı olduğu fark etmez.</summary>
    Task ClearManufacturerAsync(string userId, string otherUserId, CancellationToken cancellationToken = default);

    /// <summary>Yeni ürünü context'e ekler (SaveChangesAsync çağrılana kadar kalıcı olmaz).</summary>
    Task AddAsync(CatalogProduct product, CancellationToken cancellationToken = default);

    /// <summary>Bekleyen değişiklikleri (toplu Etsy içe aktarımı) kalıcı hale getirir; değişen satır sayısını döner.</summary>
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
