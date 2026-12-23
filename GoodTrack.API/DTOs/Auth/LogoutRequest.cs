namespace GoodTrack.API.DTOs.Auth;

public class LogoutRequest
{
    /// <summary>Kapatılan cihazın refresh token'ı; başka cihazın oturumu yanlışlıkla kapanmasın diye gönderilir.</summary>
    public string? RefreshToken { get; set; }
}
