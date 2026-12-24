namespace GoodTrack.API.DTOs.Etsy;

/// <summary>Katalog eşitlemesinin sonucu.</summary>
/// <param name="Count">Eklenen veya güncellenen ürün sayısı.</param>
/// <param name="FailedShops">Okunamayan mağaza sayısı; diğer mağazaların ürünleri yine alınır.</param>
public sealed record EtsyListingSyncResult(int Count, int FailedShops);
