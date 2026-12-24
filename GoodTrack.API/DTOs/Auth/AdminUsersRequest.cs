using System.ComponentModel.DataAnnotations;

namespace GoodTrack.API.DTOs.Auth;

/// <summary>Yönetici kullanıcı listesinin istenen sayfası (sorgu parametreleri).</summary>
public class AdminUsersRequest
{
    [MaxLength(100)]
    public string? Search { get; set; }

    [Range(1, 100_000)]
    public int Page { get; set; } = 1;

    [Range(1, 100)]
    public int PageSize { get; set; } = 20;
}
