using System;
using System.Collections.Generic;
using GoodTrack.API.Models;

namespace GoodTrack.API.Services;

/// <summary>
/// Etsy içe aktarımında "bu listing kataloğumda zaten var mı?" sorusunu O(1) yanıtlayan indeks.
/// Eskiden her listing için tüm katalog listesi taranıyordu (O(listing × katalog)); satıcı
/// büyüdükçe senkron süresi karesel artıyordu.
///
/// Eşleşme önceliği, taranan listedeki SIRA ile belirlenir (eski doğrusal aramanın
/// FirstOrDefault davranışı birebir korunur): birden çok aday varsa katalogda önce gelen kazanır.
/// (Pratikte (SellerId, ProductCode) üzerindeki unique indeks çoklu adayı zaten engeller;
/// sıra kuralı yalnız davranış eşdeğerliği için vardır.)
/// </summary>
internal sealed class CatalogMatchIndex
{
    private const string EtsyListingIdField = "etsy_listing_id";
    private const string FallbackCodePrefix = "etsy-";

    /// <summary>Extras["etsy_listing_id"] değerine göre (listing id → katalogdaki ilk ürün).</summary>
    private readonly Dictionary<string, (int Order, CatalogProduct Product)> _byListingId = new();

    /// <summary>ProductCode'a göre (kod → katalogdaki ilk ürün).</summary>
    private readonly Dictionary<string, (int Order, CatalogProduct Product)> _byProductCode = new();

    private int _count;

    public static CatalogMatchIndex Build(IReadOnlyList<CatalogProduct> products)
    {
        var index = new CatalogMatchIndex();
        foreach (var product in products)
        {
            index.Add(product);
        }

        return index;
    }

    /// <summary>Ürünü sona ekler. Bu turda eklenen ürün de kaydedilir ki aynı SKU'yu taşıyan ikinci listing yinelenen kod üretmesin.</summary>
    public void Add(CatalogProduct product)
    {
        var order = _count++;

        if (product.Extras != null &&
            product.Extras.TryGetValue(EtsyListingIdField, out var listingIdValue) &&
            !string.IsNullOrEmpty(listingIdValue.Value))
        {
            _byListingId.TryAdd(listingIdValue.Value, (order, product));
        }

        if (!string.IsNullOrEmpty(product.ProductCode))
        {
            _byProductCode.TryAdd(product.ProductCode, (order, product));
        }
    }

    /// <summary>Ürünün Etsy listing numarası: önce etiket, yoksa "etsy-{id}" biçimindeki ürün kodu. Etsy ürünü değilse null.</summary>
    public static long? GetListingId(CatalogProduct product)
    {
        if (product.Extras != null &&
            product.Extras.TryGetValue(EtsyListingIdField, out var tag) &&
            long.TryParse(tag.Value, out var taggedId))
        {
            return taggedId;
        }

        return product.ProductCode.StartsWith(FallbackCodePrefix, StringComparison.Ordinal) &&
            long.TryParse(product.ProductCode.AsSpan(FallbackCodePrefix.Length), out var codeId)
            ? codeId
            : null;
    }

    /// <summary>
    /// Listing için katalog karşılığını bulur: listing id etiketi, "etsy-{id}" fallback kodu
    /// veya hedef ürün kodu (SKU) üzerinden. Birden çok aday varsa katalogda önce gelen döner.
    /// </summary>
    public CatalogProduct? Find(long listingId, string targetProductCode)
    {
        (int Order, CatalogProduct Product)? best = null;

        void Consider((int Order, CatalogProduct Product) candidate)
        {
            if (best == null || candidate.Order < best.Value.Order)
            {
                best = candidate;
            }
        }

        if (_byListingId.TryGetValue(listingId.ToString(), out var byListing)) Consider(byListing);
        if (_byProductCode.TryGetValue($"{FallbackCodePrefix}{listingId}", out var byFallbackCode)) Consider(byFallbackCode);
        if (_byProductCode.TryGetValue(targetProductCode, out var byTargetCode)) Consider(byTargetCode);

        return best?.Product;
    }
}
