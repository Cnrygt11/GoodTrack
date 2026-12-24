using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using GoodTrack.API.DTOs.Auth;
using GoodTrack.API.DTOs.Product;

namespace GoodTrack.API.Abstractions.Services;

public interface IProductService
{
    /// <summary>
    /// Bütün etkin siparişler. Arayüz artık <see cref="GetActiveOrdersAsync"/> ile sayfa sayfa okur; bu yol yalnız
    /// yayından önce açılmış sekmeler çalışmaya devam etsin diye durur.
    /// </summary>
    Task<List<ProductResponseDto>> GetUserProductsAsync(string userId, string role, CancellationToken cancellationToken = default);

    /// <summary>Etkin siparişlerin bir sekmesi: arama, sıralama ve sayfalama sunucuda yapılır. Üreticiye müşteri bilgisi maskelenir.</summary>
    Task<PagedResultDto<ProductResponseDto>> GetActiveOrdersAsync(string userId, string role, ActiveOrdersRequest request, CancellationToken cancellationToken = default);

    /// <summary>Sekme rozetleri: okunmamış sayıları ve etkin sipariş toplamı.</summary>
    Task<ActiveOrderCountsDto> GetActiveOrderCountsAsync(string userId, string role, CancellationToken cancellationToken = default);

    /// <summary>Arşivlenmiş siparişlerin sayfalı listesi (yeniden eskiye). Üreticiye müşteri bilgisi maskelenir.</summary>
    Task<PagedResultDto<ProductResponseDto>> GetArchivedProductsAsync(string userId, string role, int page, int pageSize, CancellationToken cancellationToken = default);
    Task<ProductResponseDto> CreateOrderAsync(string sellerId, string userName, CreateProductDto orderDto, CancellationToken cancellationToken = default);
    Task<ProductResponseDto> UpdateProductAsync(string sellerId, string orderId, UpdateProductDto updatedOrderDto, CancellationToken cancellationToken = default);
    Task<ProductResponseDto?> GetProductByIdAsync(string userId, string role, string orderId, CancellationToken cancellationToken = default);

    /// <summary>Siparişin listedeki hâli: tam görsel taşımaz. Canlı bildirim gelince kart bununla yenilenir.</summary>
    Task<ProductResponseDto?> GetProductSummaryAsync(string userId, string role, string orderId, CancellationToken cancellationToken = default);

    /// <summary>Sekmedeki siparişleri okundu yapar; yeni okunanların id'lerini döner.</summary>
    Task<List<string>> MarkStatusAsReadAsync(string userId, string role, string status);
}
