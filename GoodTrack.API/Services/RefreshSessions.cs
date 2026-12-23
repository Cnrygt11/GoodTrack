using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GoodTrack.API.Models;

namespace GoodTrack.API.Services;

/// <summary>
/// Kullanıcının açık oturumları. <c>users.refresh_token</c> sütununda "ÖZET:bitiş" girdileri olarak tutulur; böylece
/// telefon ile bilgisayar birbirinin oturumunu kapatmaz. Token'ların kendisi saklanmaz.
/// </summary>
internal static class RefreshSessions
{
    /// <summary>Sütuna (500 karakter) sığan cihaz sayısı. Yeni cihaz, en uzun süredir kullanılmayanın yerini alır.</summary>
    private const int MaxDevices = 5;

    private const char EntrySeparator = ';';
    private const char ExpirySeparator = ':';

    private sealed record Session(string TokenHash, DateTime ExpiresAt);

    public static void Open(User user, string tokenHash, DateTime expiresAt)
        => Write(user, Read(user).Append(new Session(tokenHash, expiresAt)).TakeLast(MaxDevices).ToList());

    /// <summary>
    /// Cihazın token'ını yenisiyle değiştirir. Yenisi zaten kayıtlıysa aynı yenileme önceden yapılmış, ama yanıtı sayfaya
    /// ulaşmamıştır; o zaman da true döner. Token tanınmıyorsa veya süresi dolmuşsa false döner.
    /// </summary>
    public static bool Renew(User user, string tokenHash, string newTokenHash, DateTime expiresAt)
    {
        var sessions = Read(user);
        if (sessions.RemoveAll(s => s.TokenHash == tokenHash || s.TokenHash == newTokenHash) == 0)
        {
            return false;
        }

        sessions.Add(new Session(newTokenHash, expiresAt));
        Write(user, sessions);
        return true;
    }

    /// <summary>Oturumu kapatır. Token tanınmıyorsa veya süresi dolmuşsa false döner.</summary>
    public static bool Close(User user, string tokenHash)
    {
        var sessions = Read(user);
        if (sessions.RemoveAll(s => s.TokenHash == tokenHash) == 0)
        {
            return false;
        }

        Write(user, sessions);
        return true;
    }

    public static void CloseAll(User user) => Write(user, new List<Session>());

    /// <summary>Süresi dolmamış oturumlar, en son kullanılan sonda.</summary>
    private static List<Session> Read(User user)
        => user.RefreshToken
            .Split(EntrySeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(entry => Parse(entry, user.RefreshTokenExpiryTime))
            .OfType<Session>()
            .Where(s => s.ExpiresAt > DateTime.UtcNow)
            .ToList();

    private static Session? Parse(string entry, DateTime? columnExpiry)
    {
        var parts = entry.Split(ExpirySeparator);
        if (parts.Length == 1)
        {
            // Tek oturum saklayan önceki sürümün kaydı: bitiş zamanı kendi sütunundadır.
            return columnExpiry is { } expiry ? new Session(entry, expiry) : null;
        }

        return long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
            ? new Session(parts[0], DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime)
            : null;
    }

    private static void Write(User user, List<Session> sessions)
    {
        user.RefreshToken = string.Join(EntrySeparator, sessions.Select(s =>
            string.Create(CultureInfo.InvariantCulture, $"{s.TokenHash}{ExpirySeparator}{new DateTimeOffset(s.ExpiresAt).ToUnixTimeSeconds()}")));
        user.RefreshTokenExpiryTime = sessions.Count == 0 ? null : sessions.Max(s => s.ExpiresAt);
    }
}
