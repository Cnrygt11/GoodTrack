using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using GoodTrack.API.Abstractions.Repositories;
using GoodTrack.API.Abstractions.Services;
using GoodTrack.API.Models;

namespace GoodTrack.API.Services;

/// <summary>
/// Veritabanında bekleyen e-postaları gönderir. Gönderilemeyen e-posta, süresi dolana kadar giderek uzayan aralıklarla
/// yeniden denenir. Gönderim ile silme arasında sunucu kapanırsa e-posta ikinci kez gidebilir, ama hiç kaybolmaz.
/// </summary>
public sealed class EmailDispatchService : BackgroundService
{
    /// <summary>Çok-instance'ta yalnız tek çalıştırıcı için advisory-lock anahtarı (diğer job'lardan farklı).</summary>
    private const long JobLockKey = 481004;

    /// <summary>Tur başarısız olduysa veya gönderimi o an başka bir sunucu yapıyorsa yeniden bakma süresi.</summary>
    private static readonly TimeSpan RecheckDelay = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromMinutes(15);

    private readonly IEmailOutboxSignal _signal;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<EmailDispatchService> _logger;

    public EmailDispatchService(IEmailOutboxSignal signal, IServiceScopeFactory scopeFactory, ILogger<EmailDispatchService> logger)
    {
        _signal = signal;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // İlk tur hemen çalışır: önceki sunucudan kalan e-postalar açılışta gönderilir.
        while (!stoppingToken.IsCancellationRequested)
        {
            TimeSpan? delay;
            try
            {
                delay = await DispatchDueAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                _logger.LogError(ex, "Bekleyen e-postalar işlenemedi.");
                delay = RecheckDelay;
            }

            await _signal.WaitAsync(delay, stoppingToken);
        }
    }

    /// <summary>Zamanı gelen e-postaları gönderir ve sonraki tura kadar beklenecek süreyi döner; bekleyen yoksa null.</summary>
    internal async Task<TimeSpan?> DispatchDueAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var outbox = scope.ServiceProvider.GetRequiredService<IEmailOutboxRepository>();
        var emailService = scope.ServiceProvider.GetRequiredService<IEmailService>();

        TimeSpan? delay = RecheckDelay;
        await scope.ServiceProvider.GetRequiredService<IJobLock>().RunExclusiveAsync(JobLockKey, async ct =>
        {
            var expired = await outbox.RemoveExpiredAsync(DateTime.UtcNow, ct);
            if (expired > 0)
            {
                _logger.LogError("{Count} e-posta, süresi dolana kadar gönderilemediği için silindi.", expired);
            }

            foreach (var email in await outbox.GetDueAsync(DateTime.UtcNow, ct))
            {
                await SendAsync(outbox, emailService, email, ct);
            }

            var next = await outbox.GetNextAttemptAtAsync(ct);
            delay = next == null ? null : Max(next.Value - DateTime.UtcNow, TimeSpan.Zero);
        }, cancellationToken);
        return delay;
    }

    private async Task SendAsync(IEmailOutboxRepository outbox, IEmailService emailService, OutboxEmail email, CancellationToken cancellationToken)
    {
        try
        {
            await emailService.SendEmailAsync(email.Recipient, email.Subject, email.HtmlBody);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            var attempts = email.Attempts + 1;
            _logger.LogError(ex, "Bekleyen e-posta gönderilemedi. EmailId: {EmailId}, deneme: {Attempts}", email.Id, attempts);
            await outbox.RescheduleAsync(email.Id, attempts, DateTime.UtcNow.Add(RetryDelay(attempts)), cancellationToken);
            return;
        }

        await outbox.RemoveAsync(email.Id, cancellationToken);
    }

    /// <summary>1, 2, 4, 8 ve sonrasında 15 dakika.</summary>
    internal static TimeSpan RetryDelay(int attempts)
        => attempts > 4 ? MaxRetryDelay : TimeSpan.FromMinutes(1 << (attempts - 1));

    private static TimeSpan Max(TimeSpan first, TimeSpan second) => first > second ? first : second;
}
