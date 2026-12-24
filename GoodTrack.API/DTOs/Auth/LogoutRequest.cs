namespace GoodTrack.API.DTOs.Auth;

public class LogoutRequest
{
    /// <summary>Süresi dolmuş olabilen access token; geçerli oturum başlığı yoksa kullanıcı bundan bulunur.</summary>
    public string? Token { get; set; }

    /// <summary>Kapatılan cihazın refresh token'ı; başka cihazın oturumu yanlışlıkla kapanmasın diye gönderilir.</summary>
    public string? RefreshToken { get; set; }
}
