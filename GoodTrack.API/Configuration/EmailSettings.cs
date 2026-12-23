using System;
using Microsoft.Extensions.Configuration;

namespace GoodTrack.API.Configuration;

public static class EmailSettings
{
    public static bool IsConfigured(IConfiguration configuration)
        => !string.IsNullOrWhiteSpace(configuration["EmailSettings:SmtpServer"])
            && !string.IsNullOrWhiteSpace(configuration["EmailSettings:SenderEmail"]);

    /// <summary>
    /// E-postalardaki bağlantıların kök adresi. İsteğin Host başlığından türetilmez: saldırgan sahte
    /// Host ile sıfırlama token'ını kendi sitesine yönlendirebilirdi.
    /// </summary>
    public static string? ResolvePublicUrl(IConfiguration configuration)
    {
        var value = configuration["App:PublicUrl"]?.Trim().TrimEnd('/');
        return Uri.TryCreate(value, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttps || uri.IsLoopback)
            ? value
            : null;
    }
}
