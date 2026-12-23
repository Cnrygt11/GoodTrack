using System;
using Microsoft.Extensions.Configuration;

namespace GoodTrack.API.Configuration;

/// <summary>Etsy platform (uygulama) düzeyi yapılandırma çözümlemelerinin tek kaynağı.</summary>
public static class EtsySettings
{
    /// <summary>
    /// Platform düzeyi webhook signing secret (commercial mod). Tanımlı değilse null döner;
    /// çağıranlar bu durumda mağaza-başı secret'a düşer.
    /// </summary>
    public static string? ResolvePlatformSigningSecret(IConfiguration configuration)
    {
        var secret = configuration["Etsy:WebhookSigningSecret"]
            ?? Environment.GetEnvironmentVariable("ETSY_WEBHOOK_SIGNING_SECRET");
        return string.IsNullOrWhiteSpace(secret) ? null : secret;
    }

    private const int DefaultCatalogSyncMinutes = 5;

    /// <summary>
    /// Otomatik katalog eşitleme aralığı (<c>Etsy:CatalogSyncMinutes</c>). 0 otomatik eşitlemeyi kapatır (null döner);
    /// değer yoksa veya geçersizse 5 dakikadır.
    /// </summary>
    public static TimeSpan? ResolveCatalogSyncInterval(IConfiguration configuration)
    {
        if (!int.TryParse(configuration["Etsy:CatalogSyncMinutes"], out var minutes) || minutes < 0)
        {
            minutes = DefaultCatalogSyncMinutes;
        }

        return minutes == 0 ? null : TimeSpan.FromMinutes(minutes);
    }
}
