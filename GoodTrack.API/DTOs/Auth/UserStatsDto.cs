namespace GoodTrack.API.DTOs.Auth;

/// <summary>Yönetici panelindeki kullanıcı sayıları.</summary>
public class UserStatsDto
{
    public int Total { get; set; }

    public int Sellers { get; set; }

    public int Manufacturers { get; set; }

    public int Admins { get; set; }
}
