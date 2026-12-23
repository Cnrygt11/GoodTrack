using System;

namespace GoodTrack.API.Models;

/// <summary>
/// Satıcının katalogdan sildiği Etsy ürünü. Otomatik eşitleme bu ürünü geri getirmez;
/// satıcı kataloğu düğmeyle eşitlerse ürün geri gelir ve kayıt silinir.
/// </summary>
public class HiddenEtsyListing
{
    public string SellerId { get; set; } = string.Empty;

    public long ListingId { get; set; }

    /// <summary>Aynı SKU'yu paylaşan listing'ler katalogda tek üründür; silme hepsini kapsasın diye saklanır.</summary>
    public string ProductCode { get; set; } = string.Empty;

    public DateTime DeletedAt { get; set; }
}
