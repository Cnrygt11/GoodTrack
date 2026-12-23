using System;

namespace GoodTrack.API.Constants;

/// <summary>Oturum token'ı ömürlerinin tek kaynağı.</summary>
public static class AuthTokenDefaults
{
    /// <summary>JWT access token ömrü.</summary>
    public static readonly TimeSpan AccessTokenLifetime = TimeSpan.FromHours(3);

    /// <summary>Access token'daki oturum sürümü claim'i (bkz. User.TokenVersion).</summary>
    public const string TokenVersionClaim = "token_version";

    /// <summary>Şifre sıfırlama bağlantısının ömrü.</summary>
    public static readonly TimeSpan PasswordResetLifetime = TimeSpan.FromHours(1);

    /// <summary>Refresh token ömrü.</summary>
    public static readonly TimeSpan RefreshTokenLifetime = TimeSpan.FromDays(7);
}
