using System;

namespace GoodTrack.API.Models;

/// <summary>
/// Kredi bakiyesindeki tek bir hareket. Bakiye değişikliğiyle aynı SaveChanges'te yazılır; ikisi ya birlikte
/// kalıcı olur ya hiç olmaz. <see cref="Price"/> doluysa hareket ödeme geçmişinde de görünür.
/// </summary>
public class CreditTransaction
{
    /// <summary>Artan sıra numarası: aynı anda oluşan hareketlerin sırası da korunur.</summary>
    public long Id { get; set; }

    public string UserId { get; set; } = string.Empty;

    /// <summary>Bkz. <see cref="Constants.CreditTransactionType"/>.</summary>
    public string Type { get; set; } = string.Empty;

    /// <summary>Bakiyedeki net değişim; harcamada negatif.</summary>
    public int Amount { get; set; }

    public int BalanceAfter { get; set; }

    /// <summary>Siparişe bağlı hareketlerde siparişin o anki kodu.</summary>
    public string? OrderCode { get; set; }

    /// <summary>Aynı ürün koduyla gelen Etsy siparişlerini ayırt etmek için.</summary>
    public long? EtsyReceiptId { get; set; }

    /// <summary>Plan hareketlerinde planın adı.</summary>
    public string? Plan { get; set; }

    /// <summary>Satın alma ve yenilemede fiyat (USD); diğer hareketlerde null.</summary>
    public decimal? Price { get; set; }

    /// <summary>
    /// Gerçek tahsilat yapılmadı (kapalı beta ödeme simülasyonu). Gerçek ödeme bağlandığında yeni kayıtlar false olur,
    /// beta kayıtları tahsil edilmiş para gibi görünmez.
    /// </summary>
    public bool IsTestPayment { get; set; }

    public DateTime? PeriodStart { get; set; }

    /// <summary>Planın bitiş tarihi. Kredi paketlerinde null: süresizdir.</summary>
    public DateTime? PeriodEnd { get; set; }

    /// <summary>Yöneticinin kredi ekleme isteğinin kimliği (tekil); diğer hareketlerde null.</summary>
    public Guid? RequestId { get; set; }

    public DateTime CreatedAt { get; set; }
}
