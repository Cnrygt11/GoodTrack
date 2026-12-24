using System.Collections.Generic;

namespace GoodTrack.API.DTOs.Product;

/// <summary>Sipariş sayfasındaki sekme rozetleri.</summary>
public class ActiveOrderCountsDto
{
    /// <summary>Bütün sekmelerdeki etkin siparişler.</summary>
    public int Total { get; set; }

    /// <summary>Sekme başına okunmamış sipariş; okunmamışı olmayan sekme yer almaz.</summary>
    public Dictionary<string, int> Unread { get; set; } = new();
}
