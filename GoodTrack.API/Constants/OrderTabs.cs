using System;
using System.Collections.Generic;
using System.Linq;

namespace GoodTrack.API.Constants;

/// <summary>Sipariş sayfalarındaki sekmeler ile durumların eşlemesi (istemcideki orderStatus.ts ile aynı olmalı).</summary>
public static class OrderTabs
{
    private static readonly string[] Closed = { OrderStatus.Shipped, OrderStatus.Cancelled };

    /// <summary>Satıcı "doğru" dediğinde sipariş üretici için biter, satıcı için kargolanana kadar sürer.</summary>
    private static readonly string[] ClosedForManufacturer = { OrderStatus.Shipped, OrderStatus.Cancelled, OrderStatus.ToShip };

    /// <summary>Etkin listeden çıkıp arşivde görünen durumlar.</summary>
    public static IReadOnlyList<string> ClosedStatuses(bool asSeller) => asSeller ? Closed : ClosedForManufacturer;

    /// <summary>Sekmede birlikte görünen durumlar.</summary>
    public static IReadOnlyList<string> StatusesOf(string tab, bool asSeller) => tab.ToLowerInvariant() switch
    {
        OrderStatus.Defective => new[] { OrderStatus.Defective, OrderStatus.Missing },
        // Düzeltilen siparişler üreticide ayrı sekmededir; satıcıda bekleyenlerle birlikte görünür.
        OrderStatus.Awaiting when asSeller => new[] { OrderStatus.Awaiting, OrderStatus.Corrected },
        OrderStatus.Shipped => ClosedStatuses(asSeller),
        var status => new[] { status }
    };

    /// <summary>Durumun göründüğü sekme.</summary>
    public static string TabOf(string status, bool asSeller) => status switch
    {
        OrderStatus.Missing => OrderStatus.Defective,
        OrderStatus.Corrected when asSeller => OrderStatus.Awaiting,
        _ => ClosedStatuses(asSeller).Contains(status) ? OrderStatus.Shipped : status
    };
}
