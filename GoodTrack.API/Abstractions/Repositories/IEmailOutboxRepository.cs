using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using GoodTrack.API.Models;

namespace GoodTrack.API.Abstractions.Repositories;

/// <summary>Gönderilmeyi bekleyen e-postalar.</summary>
public interface IEmailOutboxRepository
{
    /// <summary>E-postayı ekler; aynı istekteki bir sonraki kayıtla (ör. sıfırlama anahtarıyla) birlikte kalıcı olur.</summary>
    void Add(OutboxEmail email);

    /// <summary>Kullanıcının bekleyen e-postalarını hemen siler: yeni bağlantı üretilince eskisi geçersizdir.</summary>
    Task RemoveForUserAsync(string userId, CancellationToken cancellationToken = default);

    Task RemoveAsync(Guid id, CancellationToken cancellationToken = default);
    Task<int> RemoveExpiredAsync(DateTime nowUtc, CancellationToken cancellationToken = default);
    Task<List<OutboxEmail>> GetDueAsync(DateTime nowUtc, CancellationToken cancellationToken = default);

    /// <summary>Sıradaki denemenin zamanı; bekleyen e-posta yoksa null.</summary>
    Task<DateTime?> GetNextAttemptAtAsync(CancellationToken cancellationToken = default);

    Task RescheduleAsync(Guid id, int attempts, DateTime nextAttemptAt, CancellationToken cancellationToken = default);
}
