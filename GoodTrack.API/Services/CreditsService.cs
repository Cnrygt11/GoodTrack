using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using GoodTrack.API.Abstractions.Repositories;
using GoodTrack.API.Abstractions.Services;
using GoodTrack.API.Constants;
using GoodTrack.API.Models;

namespace GoodTrack.API.Services;

/// <summary>
/// Service managing user credits and subscription plan actions.
/// </summary>
public sealed class CreditsService : ICreditsService
{
    private readonly ICreditsRepository _creditsRepository;

    /// <summary>
    /// Initializes a new instance of the <see cref="CreditsService"/> class.
    /// </summary>
    /// <param name="creditsRepository">The credits data repository.</param>
    public CreditsService(ICreditsRepository creditsRepository)
    {
        _creditsRepository = creditsRepository;
    }

    /// <inheritdoc />
    public async Task<UserCredit> GetOrCreateCreditsAsync(string userId, CancellationToken cancellationToken = default)
    {
        var record = await _creditsRepository.GetByUserIdAsync(userId, cancellationToken);
        if (record != null)
        {
            return record;
        }

        record = CreateFreeCredits(userId);
        try
        {
            await _creditsRepository.SaveAsync(record, cancellationToken);
            return record;
        }
        catch (DbUpdateException)
        {
            // Aynı kullanıcının eşzamanlı başka bir isteği kaydı önce oluşturmuş olabilir (UserId unique):
            // o kaydı kullan. Kayıt yoksa hata başka bir nedendendir, yutulmaz.
            var existing = await _creditsRepository.GetByUserIdAsync(userId, cancellationToken);
            if (existing == null)
            {
                throw;
            }

            return existing;
        }
    }

    private static UserCredit CreateFreeCredits(string userId)
    {
        var now = DateTime.UtcNow;
        return new UserCredit
        {
            UserId = userId,
            Plan = SubscriptionPlan.Free,
            Credits = SubscriptionPlanCatalog.ResolveOrFree(SubscriptionPlan.Free).MonthlyCredits,
            PlanStartedAt = now,
            RenewsAt = now.AddMonths(1)
        };
    }

    /// <inheritdoc />
    public async Task<bool> DeductForOrderAsync(string userId, CancellationToken cancellationToken = default)
    {
        // Krediler xmin (RowVersion) ile optimistic-lock'landığından, aynı kullanıcının
        // eşzamanlı sipariş oluşturması çakışmaya yol açabilir. Böyle bir durumda güncel
        // bakiyeyi yeniden okuyup işlemi sınırlı sayıda tekrar deneriz.
        const int maxAttempts = 3;

        var record = await GetOrCreateCreditsAsync(userId, cancellationToken);

        for (int attempt = 1; ; attempt++)
        {
            // Vade geçmiş ama yenileme taraması henüz çalışmamışsa sipariş yeni dönemin kredisinden düşülür.
            RenewIfDue(record);

            if (record.Credits < CreditCost.OrderCreation)
            {
                throw new InsufficientCreditsException("Krediniz yetersiz! Lütfen sipariş oluşturabilmek için planınızı yükseltin.");
            }

            // Önce yenilemede zaten sıfırlanacak aylık kredi harcanır; satın alınanlar sona kalır.
            bool usesPurchased = record.Credits - record.PurchasedCredits < CreditCost.OrderCreation;
            record.Credits -= CreditCost.OrderCreation;
            if (usesPurchased)
            {
                record.PurchasedCredits -= CreditCost.OrderCreation;
            }

            try
            {
                await _creditsRepository.SaveAsync(record, cancellationToken);
                return usesPurchased;
            }
            catch (DbUpdateConcurrencyException ex) when (attempt < maxAttempts)
            {
                // Başka bir işlem bakiyeyi bu arada değiştirdi: güncel değerleri (Credits + xmin)
                // veritabanından yeniden yükle ve döngüde tekrar dene.
                foreach (var entry in ex.Entries)
                {
                    await entry.ReloadAsync(cancellationToken);
                }
            }
        }
    }

    /// <inheritdoc />
    public async Task<UserCredit> UpgradePlanAsync(string userId, string plan, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(plan))
        {
            throw new ArgumentException("Plan seçimi boş olamaz!");
        }

        var targetPlan = SubscriptionPlanCatalog.FindPlan(plan)
            ?? throw new ArgumentException("Geçersiz abonelik planı seçimi!");

        var record = await GetOrCreateCreditsAsync(userId, cancellationToken);

        if (record.Plan.Equals(targetPlan.Plan, StringComparison.OrdinalIgnoreCase))
        {
            throw new BusinessRuleException($"Zaten '{plan}' planına sahipsiniz! Aynı plana tekrar yükseltme yapamazsınız.");
        }

        // Alt plana geçiş yok: bakiye/özellik kaybına yol açar ve iade akışı bulunmuyor.
        var currentPlan = SubscriptionPlanCatalog.ResolveOrFree(record.Plan);
        if (targetPlan.Rank < currentPlan.Rank)
        {
            throw new BusinessRuleException("Alt plana geçiş yapılamaz.");
        }

        await ApplyPlanAsync(record, targetPlan, cancellationToken);
        return record;
    }

    /// <inheritdoc />
    public async Task AssignPlanAsync(User user, string plan, CancellationToken cancellationToken = default)
    {
        if (user.Role != Roles.Seller)
        {
            throw new BusinessRuleException("Kredi planı yalnızca satıcılara atanabilir.");
        }

        var target = SubscriptionPlanCatalog.FindPlan(plan)
            ?? throw new ArgumentException("Geçersiz abonelik planı seçimi!");
        var record = await _creditsRepository.GetByUserIdAsync(user.Id, cancellationToken)
            ?? new UserCredit { UserId = user.Id, Plan = SubscriptionPlan.Free };

        if (!record.Plan.Equals(target.Plan, StringComparison.OrdinalIgnoreCase))
        {
            await ApplyPlanAsync(record, target, cancellationToken);
        }
    }

    /// <inheritdoc />
    public async Task<UserCredit> SetPlanCancellationAsync(string userId, bool cancelAtPeriodEnd, CancellationToken cancellationToken = default)
    {
        const int maxAttempts = 3;
        var record = await GetOrCreateCreditsAsync(userId, cancellationToken);

        for (int attempt = 1; ; attempt++)
        {
            // Vadesi geçmiş dönem önce kapanır; iptal yeni başlayan dönemin sonunda geçerli olur.
            RenewIfDue(record);

            if (SubscriptionPlanCatalog.ResolveOrFree(record.Plan).Plan == SubscriptionPlan.Free)
            {
                throw new BusinessRuleException(Messages.Credits.NoPaidPlan);
            }

            record.CancelAtPeriodEnd = cancelAtPeriodEnd;

            try
            {
                await _creditsRepository.SaveAsync(record, cancellationToken);
                return record;
            }
            catch (DbUpdateConcurrencyException) when (attempt < maxAttempts)
            {
                await _creditsRepository.ReloadAsync(record, cancellationToken);
            }
        }
    }

    private static void RenewIfDue(UserCredit record)
    {
        var now = DateTime.UtcNow;
        if (record.RenewsAt <= now)
        {
            CreditRenewalService.ApplyRenewal(record, now);
        }
    }

    private Task ApplyPlanAsync(UserCredit record, PlanDefinition targetPlan, CancellationToken cancellationToken)
    {
        // Plan değişiminde bakiye asla azalmaz: yeni planın aylık kredisi, satın alınanlardan
        // ayrı olarak tabandır (yenileme semantiğiyle aynı — bkz. TopUpMonthlyCredits).
        record.Plan = targetPlan.Plan;
        record.CancelAtPeriodEnd = false;
        TopUpMonthlyCredits(record, targetPlan);
        record.PlanStartedAt = DateTime.UtcNow;
        record.RenewsAt = record.PlanStartedAt.AddMonths(1);
        return _creditsRepository.SaveAsync(record, cancellationToken);
    }

    /// <summary>
    /// Bakiyenin aylık kısmını planın aylık kredisine TAMAMLAR (birikmez); satın alınan
    /// krediler bunun üzerine aynen korunur.
    /// </summary>
    internal static void TopUpMonthlyCredits(UserCredit record, PlanDefinition plan)
    {
        long monthly = Math.Max(record.Credits - record.PurchasedCredits, plan.MonthlyCredits);
        record.Credits = (int)Math.Min(int.MaxValue, monthly + record.PurchasedCredits);
    }

    /// <inheritdoc />
    public async Task<int> GrantCreditsAsync(User user, int amount, CancellationToken cancellationToken = default)
    {
        if (user.Role != Roles.Seller)
        {
            throw new BusinessRuleException("Yalnızca satıcılara kredi eklenebilir.");
        }

        if (amount <= 0)
        {
            throw new ArgumentException("Kredi miktarı pozitif bir tam sayı olmalıdır.");
        }

        var record = await AddCreditsAsync(user.Id, amount, cancellationToken);
        return record.Credits;
    }

    /// <inheritdoc />
    public Task<UserCredit> TopUpAsync(string userId, string packageId, CancellationToken cancellationToken = default)
    {
        var package = SubscriptionPlanCatalog.FindPackage(packageId)
            ?? throw new ArgumentException("Geçersiz kredi paketi seçimi!");

        return AddCreditsAsync(userId, package.Credits, cancellationToken);
    }

    private async Task<UserCredit> AddCreditsAsync(string userId, int amount, CancellationToken cancellationToken)
    {
        // Bakiye xmin ile optimistic-lock'lu; eşzamanlı sipariş düşümüyle çakışırsa
        // güncel değeri yükleyip sınırlı sayıda tekrar dene (DeductForOrderAsync ile aynı desen).
        const int maxAttempts = 3;
        var record = await GetOrCreateCreditsAsync(userId, cancellationToken);

        for (int attempt = 1; ; attempt++)
        {
            if (record.Credits > int.MaxValue - amount)
            {
                throw new BusinessRuleException("Bu miktar kredi bakiyesi sınırını aşıyor.");
            }

            record.Credits += amount;
            record.PurchasedCredits += amount;

            try
            {
                await _creditsRepository.SaveAsync(record, cancellationToken);
                return record;
            }
            catch (DbUpdateConcurrencyException ex) when (attempt < maxAttempts)
            {
                foreach (var entry in ex.Entries)
                {
                    await entry.ReloadAsync(cancellationToken);
                }
            }
        }
    }

    /// <inheritdoc />
    public Task<List<CreditPackage>> GetPackagesAsync(CancellationToken cancellationToken = default)
    {
        return Task.FromResult(SubscriptionPlanCatalog.Packages.ToList());
    }

    /// <inheritdoc />
    public async Task RefundCreditAsync(string userId, DateTime orderCreatedAt, bool toPurchased, CancellationToken cancellationToken = default)
    {
        // Bakiye xmin ile optimistic-lock'lu; eşzamanlı sipariş düşümüyle çakışırsa güncel değeri
        // yükleyip sınırlı sayıda tekrar dene (DeductForOrderAsync/TopUpAsync ile aynı desen).
        // Retry olmadan çakışma DbUpdateConcurrencyException fırlatır ve iade sessizce kaybolurdu.
        const int maxAttempts = 3;
        var record = await GetOrCreateCreditsAsync(userId, cancellationToken);

        for (int attempt = 1; ; attempt++)
        {
            // Önceki dönemde harcanan aylık kredi, kullanılmasa da yenilemede silinecekti; iade edilirse birikirdi.
            if (!toPurchased && orderCreatedAt < CurrentPeriodStart(record))
            {
                return;
            }

            record.Credits += CreditCost.OrderCreation;
            if (toPurchased)
            {
                record.PurchasedCredits += CreditCost.OrderCreation;
            }

            try
            {
                await _creditsRepository.SaveAsync(record, cancellationToken);
                return;
            }
            catch (DbUpdateConcurrencyException ex) when (ex.Entries.Any(e => e.Entity is not UserCredit))
            {
                // Aynı SaveChanges'teki sipariş başka bir istekçe değiştirilmiş (ör. zaten iptal edilmiş):
                // iade tekrarlanmaz. Bellekteki artış da geri alınır ki sonraki bir kayıtta sızmasın.
                foreach (var entry in ex.Entries)
                {
                    await entry.ReloadAsync(cancellationToken);
                }

                await _creditsRepository.ReloadAsync(record, cancellationToken);
                throw;
            }
            catch (DbUpdateConcurrencyException ex) when (attempt < maxAttempts)
            {
                // Reload eski bakiyeyi geri yükler; artış döngü başında yeniden uygulanır.
                foreach (var entry in ex.Entries)
                {
                    await entry.ReloadAsync(cancellationToken);
                }
            }
        }
    }

    /// <summary>Aylık kredinin son tamamlandığı an: son yenileme vadesi veya sonrasındaki plan değişikliği.</summary>
    private static DateTime CurrentPeriodStart(UserCredit record)
    {
        var lastRenewal = record.RenewsAt.AddMonths(-1);
        return record.PlanStartedAt > lastRenewal ? record.PlanStartedAt : lastRenewal;
    }

    /// <inheritdoc />
    public Task<List<SubscriptionPlanDetail>> GetPlansAsync(CancellationToken cancellationToken = default)
    {
        // Tek kaynak SubscriptionPlanCatalog; fiyat/kredi/özellik değişikliği orada yapılır.
        var plans = SubscriptionPlanCatalog.Plans
            .Select(p => new SubscriptionPlanDetail
            {
                Plan = p.Plan,
                Credits = p.MonthlyCredits,
                Price = p.Price,
                Features = p.FeatureKeys.ToList()
            })
            .ToList();

        return Task.FromResult(plans);
    }
}
