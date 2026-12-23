using System;

namespace GoodTrack.API.Models;

/// <summary>
/// Kredi yetmediği için aktarılamayan Etsy siparişi. Satıcıya gösterilen uyarının kaynağıdır; sipariş
/// aktarılınca, Etsy'de iptal edilince veya eşitlemede artık bulunmayınca silinir.
/// </summary>
public class SkippedEtsyOrder
{
    public string SellerId { get; set; } = string.Empty;

    public long TransactionId { get; set; }

    public long ReceiptId { get; set; }

    public string ShopId { get; set; } = string.Empty;

    public DateTime SkippedAt { get; set; }
}
