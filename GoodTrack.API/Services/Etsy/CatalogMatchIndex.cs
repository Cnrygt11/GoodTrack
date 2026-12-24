using System;
using System.Collections.Generic;
using GoodTrack.API.Models;

namespace GoodTrack.API.Services;

/// <summary>
/// Etsy içe aktarımında "bu listing kataloğumda zaten var mı?" sorusunu O(1) yanıtlayan indeks.
/// Eskiden her listing için tüm katalog listesi taranıyordu (O(listing × katalog)); satıcı
/// büyüdükçe senkron süresi karesel artıyordu.
///
/// Listing numarası ürünü kesin tanımlar, bu yüzden SKU'dan önce gelir: Etsy'de iki ürüne aynı SKU
/// verilebilir. Aynı anahtarı taşıyan birden çok ürün varsa katalogda önce gelen kazanır.
/// </summary>
internal sealed class CatalogMatchIndex
{
    /// <summary>Ürünün Etsy listing numarasını taşıyan Extras alanı.</summary>
    public const string ListingIdField = "etsy_listing_id";

    private const string FallbackCodePrefix = "etsy-";

    /// <summary>Listing etiketine göre (listing id → katalogdaki ilk ürün).</summary>
    private readonly Dictionary<string, CatalogProduct> _byListingId = new();

    /// <summary>ProductCode'a göre (kod → katalogdaki ilk ürün).</summary>
    private readonly Dictionary<string, CatalogProduct> _byProductCode = new();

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
        if (product.Extras != null &&
            product.Extras.TryGetValue(ListingIdField, out var listingIdValue) &&
            !string.IsNullOrEmpty(listingIdValue.Value))
        {
            _byListingId.TryAdd(listingIdValue.Value, product);
        }

        if (!string.IsNullOrEmpty(product.ProductCode))
        {
            _byProductCode.TryAdd(product.ProductCode, product);
        }
    }

    /// <summary>Ürünün Etsy listing numarası: önce etiket, yoksa "etsy-{id}" biçimindeki ürün kodu. Etsy ürünü değilse null.</summary>
    public static long? GetListingId(CatalogProduct product)
    {
        if (product.Extras != null &&
            product.Extras.TryGetValue(ListingIdField, out var tag) &&
            long.TryParse(tag.Value, out var taggedId))
        {
            return taggedId;
        }

        return product.ProductCode.StartsWith(FallbackCodePrefix, StringComparison.Ordinal) &&
            long.TryParse(product.ProductCode.AsSpan(FallbackCodePrefix.Length), out var codeId)
            ? codeId
            : null;
    }

    /// <summary>SKU'su olmayan veya SKU'su başka üründe kullanılan listing'in ürün kodu.</summary>
    public static string FallbackCode(long listingId) => $"{FallbackCodePrefix}{listingId}";

    public bool HasCode(string productCode) => _byProductCode.ContainsKey(productCode);

    /// <summary>
    /// Listing'leri katalog ürünleriyle eşleştirir; karşılığı olmayan listing sonuçta yer almaz. En kesin bilgi önce
    /// kullanılır: listing etiketi, "etsy-{id}" kodu, son olarak SKU. Bir ürün yalnız bir listing'e verilir, çünkü
    /// Etsy'de iki ürüne aynı SKU verilebilir.
    /// </summary>
    public Dictionary<long, CatalogProduct> Match(IReadOnlyCollection<(long ListingId, string ProductCode)> listings)
    {
        var lookups = new Func<(long ListingId, string ProductCode), CatalogProduct?>[]
        {
            l => _byListingId.GetValueOrDefault(l.ListingId.ToString()),
            l => _byProductCode.GetValueOrDefault(FallbackCode(l.ListingId)),
            l => _byProductCode.GetValueOrDefault(l.ProductCode)
        };

        var matches = new Dictionary<long, CatalogProduct>();
        var takenProductIds = new HashSet<string>();
        foreach (var lookup in lookups)
        {
            foreach (var listing in listings)
            {
                if (!matches.ContainsKey(listing.ListingId) && lookup(listing) is { } product && takenProductIds.Add(product.Id))
                {
                    matches[listing.ListingId] = product;
                }
            }
        }

        return matches;
    }

    /// <summary>
    /// Siparişteki satırın katalog karşılığı. Varyantın kendi SKU'suyla açılmış ürün önce gelir; o SKU başka bir
    /// listing'e aitse veya katalogda yoksa (katalog listing başına tek SKU tutar) listing'in ürünü kullanılır.
    /// </summary>
    public CatalogProduct? FindForOrder(long listingId, string? sku)
    {
        var bySku = string.IsNullOrEmpty(sku) ? null : _byProductCode.GetValueOrDefault(sku);
        if (bySku != null && (GetListingId(bySku) is not { } ownerId || ownerId == listingId))
        {
            return bySku;
        }

        // Listing katalogda hiç yoksa (ör. yeniden açılan ilan henüz eşitlenmemiş) aynı SKU'lu ürün son çaredir:
        // aksi halde sipariş üreticiye hiç ulaşmaz.
        return FindByListing(listingId) ?? bySku;
    }

    /// <summary>Kodu ürüne ayırır. Kod başka bir üründeyse false: (SellerId, ProductCode) tekildir, ikinci kayıt tüm eşitlemeyi durdurur.</summary>
    public bool TryClaimCode(CatalogProduct product, string productCode)
        => _byProductCode.TryAdd(productCode, product) || _byProductCode[productCode].Id == product.Id;

    private CatalogProduct? FindByListing(long listingId)
        => _byListingId.GetValueOrDefault(listingId.ToString()) ?? _byProductCode.GetValueOrDefault(FallbackCode(listingId));
}
