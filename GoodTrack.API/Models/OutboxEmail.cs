using System;

namespace GoodTrack.API.Models;

/// <summary>
/// Gönderilmeyi bekleyen e-posta. İlgili kayıtla aynı SaveChanges'te yazılır; sunucu yeniden başlasa da kaybolmaz.
/// Gönderilince veya süresi dolunca satır silinir.
/// </summary>
public class OutboxEmail
{
    public Guid Id { get; set; }

    public string UserId { get; set; } = string.Empty;

    public string Recipient { get; set; } = string.Empty;

    public string Subject { get; set; } = string.Empty;

    /// <summary>Sıfırlama bağlantısını taşıdığından veritabanında şifreli saklanır.</summary>
    public string HtmlBody { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }

    /// <summary>Bu andan sonra içerik işe yaramaz (ör. bağlantının süresi dolmuştur); gönderilmez.</summary>
    public DateTime ExpiresAt { get; set; }

    public int Attempts { get; set; }

    public DateTime NextAttemptAt { get; set; }
}
