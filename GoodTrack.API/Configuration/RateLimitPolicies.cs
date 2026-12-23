namespace GoodTrack.API.Configuration;

public static class RateLimitPolicies
{
    /// <summary>Kimliksiz giriş/kayıt/sıfırlama uçları: istemci IP'si başına.</summary>
    public const string AuthStrict = "auth-strict";
    /// <summary>Oturum yenileme: istemci IP'si başına, girişten ayrı ve daha geniş kota.</summary>
    public const string AuthRefresh = "auth-refresh";
    /// <summary>Oturum açıkken şifre doğrulama/değiştirme: kullanıcı başına.</summary>
    public const string AuthUser = "auth-user";
}
