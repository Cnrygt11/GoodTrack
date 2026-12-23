using System;

namespace GoodTrack.API.DTOs.Auth;

/// <summary>Bağlantının adresini arayüz kendi kök adresinden kurar; sunucu yalnız token'ı verir.</summary>
public sealed record PasswordResetLinkResponse(string Username, string Token, DateTime ExpiresAt);
