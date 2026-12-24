namespace GoodTrack.API.DTOs.Etsy;

/// <summary>Mağaza bağlanmadan önceki siparişler aktarılırsa ne olacağı. Aktarılan her sipariş 1 kredi harcar.</summary>
public sealed class EtsyOlderOrdersPreview
{
    /// <summary>Aktarılabilecek sipariş sayısı; harcanacak kredi sayısıdır.</summary>
    public int Importable { get; set; }

    /// <summary>Ürünü katalogda olmadığı veya üreticisi seçilmediği için aktarılamayacak sipariş sayısı.</summary>
    public int Unassigned { get; set; }

    /// <summary>Satıcının mevcut kredi bakiyesi.</summary>
    public int Credits { get; set; }

    /// <summary>Etsy'den okunamayan mağaza sayısı; sayılar bu mağazaları içermez.</summary>
    public int FailedShops { get; set; }
}
