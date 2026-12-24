using System.Collections.Generic;
using System.Text.Json.Serialization;
using GoodTrack.API.Models;

namespace GoodTrack.API.DTOs.Etsy;

/// <summary>
/// Etsy sipariş senkronunun sonucu. Özellikle kredi yetersizliğinden atlanan siparişler
/// kullanıcıya bildirilir (önceden sessizce log'a yazılıp "başarılı" mesajı dönüyordu).
/// Atlanan siparişler kaybolmaz: duplicate kontrolü idempotent olduğundan kredi
/// yüklendikten sonraki senkron aynı siparişleri oluşturur.
/// </summary>
public sealed class EtsyOrderSyncResult
{
    /// <summary>Bu çalıştırmada oluşturulan sipariş sayısı.</summary>
    public int Created { get; set; }

    /// <summary>Kredi yetersizliğinden oluşturulamayan sipariş sayısı.</summary>
    public int SkippedInsufficientCredits { get; set; }

    /// <summary>Kredi yetersizliğinden oluşturulamayan siparişler; satıcıya kalıcı uyarı göstermek için saklanır.</summary>
    [JsonIgnore]
    public List<SkippedEtsyOrder> SkippedOrders { get; } = new();

    /// <summary>Katalogda bulunmadığı veya üreticisi seçilmediği için oluşturulamayan sipariş sayısı.</summary>
    public int SkippedUnassigned { get; set; }

    /// <summary>Etsy'deki iptali bu çalıştırmada işlenen sipariş sayısı.</summary>
    public int Cancelled { get; set; }

    /// <summary>Beklenmedik hata nedeniyle işlenemeyen sipariş sayısı.</summary>
    public int Failed { get; set; }

    /// <summary>Etsy'den okunamayan mağaza sayısı; diğer mağazaların siparişleri yine işlenir.</summary>
    public int FailedShops { get; set; }

    public void Add(EtsyOrderSyncResult other)
    {
        Created += other.Created;
        SkippedInsufficientCredits += other.SkippedInsufficientCredits;
        SkippedOrders.AddRange(other.SkippedOrders);
        SkippedUnassigned += other.SkippedUnassigned;
        Cancelled += other.Cancelled;
        Failed += other.Failed;
        FailedShops += other.FailedShops;
    }
}
