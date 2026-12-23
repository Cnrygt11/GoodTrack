using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using GoodTrack.API.Abstractions.Repositories;
using GoodTrack.API.Abstractions.Services;
using GoodTrack.API.Constants;

namespace GoodTrack.API.Services;

/// <summary>
/// Aylık kredi yenileme job'ı: vadesi gelen (RenewsAt &lt;= şimdi) kayıtlarda bakiyenin aylık
/// kısmını planın aylık kredisine eşitler — <c>Credits = planAylık + satın alınan</c>.
/// Böylece satın alınan krediler olduğu gibi devreder, kullanılmayan aylık krediler birikmez. RenewsAt, vade
/// yakalanana kadar birer ay ilerletilir (uzun kapalılıkta tek turda güncel vadeye gelir).
///
/// Kayıt sayısı küçük olduğundan (kullanıcı başına 1 satır) tek tek yükleyip kaydetmek
/// yeterlidir; xmin çakışmasında kayıt güncel değeriyle yeniden yüklenip aynı turda tekrar denenir.
/// </summary>
public sealed class CreditRenewalService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<CreditRenewalService> _logger;

    /// <summary>Çok-instance'ta yalnız tek çalıştırıcı için advisory-lock anahtarı (diğer job'lardan farklı).</summary>
    private const long JobLockKey = 481003;

    /// <summary>Vade günün hangi saatinde olursa olsun aynı gün yakalansın diye 6 saatte bir taranır.</summary>
    private static readonly TimeSpan Interval = TimeSpan.FromHours(6);

    public CreditRenewalService(IServiceScopeFactory scopeFactory, ILogger<CreditRenewalService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // İlk tur hemen çalışır (deploy sonrası bekletmeden), sonra periyodik.
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                await RenewDueCreditsAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // Job hataları uygulamayı düşürmez; bir sonraki turda tekrar denenir.
                _logger.LogError(ex, "Kredi yenileme taraması başarısız oldu.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    internal async Task RenewDueCreditsAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var jobLock = scope.ServiceProvider.GetRequiredService<IJobLock>();
        var creditsRepository = scope.ServiceProvider.GetRequiredService<ICreditsRepository>();

        await jobLock.RunExclusiveAsync(JobLockKey, async ct =>
        {
            var now = DateTime.UtcNow;
            var due = await creditsRepository.GetDueForRenewalAsync(now, ct);
            if (due.Count == 0) return;

            int renewed = 0;
            foreach (var record in due)
            {
                if (await TryRenewAsync(creditsRepository, record, now, ct))
                {
                    renewed++;
                }
            }

            if (renewed > 0)
            {
                _logger.LogInformation("Kredi yenileme: {Count} kullanıcının aylık kredisi tazelendi.", renewed);
            }
        }, cancellationToken);
    }

    private async Task<bool> TryRenewAsync(
        ICreditsRepository creditsRepository, Models.UserCredit record, DateTime now, CancellationToken ct)
    {
        const int maxAttempts = 3;

        // Yeniden yüklenen kaydın vadesi ilerlemişse başka bir işlem yenilemiştir; ikinci kez yenilenmez.
        for (int attempt = 1; attempt <= maxAttempts && record.RenewsAt <= now; attempt++)
        {
            creditsRepository.AddTransaction(ApplyRenewal(record, now));

            try
            {
                await creditsRepository.SaveAsync(record, ct);
                return true;
            }
            catch (DbUpdateConcurrencyException)
            {
                // Eşzamanlı sipariş düşümü/dolum kaydı değiştirdi: güncel değeri yükle. Yüklenmezse kayıt
                // context'te "değişmiş" kalır ve sıradaki kullanıcıların kaydını da başarısız kılar.
                await creditsRepository.ReloadAsync(record, ct);
            }
        }

        if (record.RenewsAt <= now)
        {
            _logger.LogWarning("Kredi yenileme çakışması, sonraki turda denenecek. UserId: {UserId}", record.UserId);
        }

        return false;
    }

    /// <summary>
    /// Yenileme semantiği (test edilebilir): bakiyenin aylık kısmı planın aylık kredisine
    /// eşitlenir (aylık krediler birikmez), satın alınan krediler üzerine eklenir; RenewsAt vade yakalanana
    /// kadar birer ay ilerletilir. İptal edilmiş plan önce Free'ye düşürülür. Kredi geçmişine yazılacak hareketi döner.
    /// </summary>
    internal static Models.CreditTransaction ApplyRenewal(Models.UserCredit record, DateTime nowUtc)
    {
        int previousBalance = record.Credits;
        if (record.CancelAtPeriodEnd)
        {
            // İptal edilen plan burada biter.
            record.Plan = SubscriptionPlan.Free;
            record.CancelAtPeriodEnd = false;
            record.PlanStartedAt = record.RenewsAt;
        }

        var plan = SubscriptionPlanCatalog.ResolveOrFree(record.Plan);
        CreditsService.ResetMonthlyCredits(record, plan);

        var periodStart = record.RenewsAt;
        while (record.RenewsAt <= nowUtc)
        {
            periodStart = record.RenewsAt;
            record.RenewsAt = record.RenewsAt.AddMonths(1);
        }

        return CreditsService.CreateTransaction(record, CreditTransactionType.Renewal, record.Credits - previousBalance, t =>
        {
            t.Plan = plan.Plan;
            if (plan.Price > 0) CreditsService.SetPayment(t, plan.Price, periodStart, record.RenewsAt);
        });
    }
}
