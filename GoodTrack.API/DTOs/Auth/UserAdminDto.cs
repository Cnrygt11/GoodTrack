namespace GoodTrack.API.DTOs.Auth;

/// <summary>Yönetim panelindeki kullanıcı satırı. Yalnız ekranda gösterilen alanlar taşınır; profil görseli okunmaz.</summary>
public class UserAdminDto
{
    public string Id { get; set; } = string.Empty;

    public string Username { get; set; } = string.Empty;

    public string Role { get; set; } = string.Empty;

    public string? Plan { get; set; }

    public int? Credits { get; set; }

    public string FirstName { get; set; } = string.Empty;

    public string LastName { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;

    public string PhoneNumber { get; set; } = string.Empty;

    public string CreatedAt { get; set; } = string.Empty;

    public bool IsActive { get; set; }
}
