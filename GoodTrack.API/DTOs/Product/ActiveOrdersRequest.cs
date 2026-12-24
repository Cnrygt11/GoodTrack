using System.ComponentModel.DataAnnotations;
using GoodTrack.API.Constants;

namespace GoodTrack.API.DTOs.Product;

/// <summary>Etkin sipariş listesinin istenen görünümü (sorgu parametreleri).</summary>
public class ActiveOrdersRequest
{
    public const string OldestFirst = "asc";

    [Required]
    [MaxLength(20)]
    public string Tab { get; set; } = OrderStatus.Awaiting;

    [MaxLength(100)]
    public string? Search { get; set; }

    /// <summary>"asc" eskiden yeniye; diğer değerler yeniden eskiye.</summary>
    [MaxLength(4)]
    public string? Sort { get; set; }

    [Range(1, 100_000)]
    public int Page { get; set; } = 1;

    [Range(1, 100)]
    public int PageSize { get; set; } = 20;
}
