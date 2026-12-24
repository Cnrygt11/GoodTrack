using System;
using GoodTrack.API.DTOs.Etsy;

namespace GoodTrack.API.Services;

/// <summary>Etsy siparişinin üretime gönderilip gönderilemeyeceği.</summary>
internal enum EtsyReceiptState
{
    /// <summary>Ödenmiş ve kargolanmamış; sipariş oluşturulabilir.</summary>
    Open,

    /// <summary>Ödeme henüz tamamlanmamış; sonra yeniden bakılır.</summary>
    AwaitingPayment,

    /// <summary>İptal edilmiş, tamamen iade edilmiş veya kargolanmış; sipariş oluşturulmaz.</summary>
    Closed
}

/// <summary>
/// Sipariş oluşturan bütün yollar (bildirim, eşitleme, eski siparişler) aynı kurala uyar. Geç gelen veya yeniden
/// gönderilen bir ödeme bildirimi, bu arada iptal edilmiş siparişi üretime sokmaz.
/// </summary>
internal static class EtsyReceiptRules
{
    private const string Canceled = "canceled";
    private const string FullyRefunded = "fully refunded";
    private const string Completed = "completed";

    public static EtsyReceiptState GetState(EtsyReceipt receipt)
    {
        if (receipt.IsShipped == true || HasStatus(receipt, Canceled) || HasStatus(receipt, FullyRefunded) || HasStatus(receipt, Completed))
        {
            return EtsyReceiptState.Closed;
        }

        return receipt.IsPaid == false ? EtsyReceiptState.AwaitingPayment : EtsyReceiptState.Open;
    }

    private static bool HasStatus(EtsyReceipt receipt, string status)
        => string.Equals(receipt.Status, status, StringComparison.OrdinalIgnoreCase);
}
