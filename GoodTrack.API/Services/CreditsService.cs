using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using GoodTrack.API.Abstractions.Repositories;
using GoodTrack.API.Abstractions.Services;
using GoodTrack.API.Constants;
using GoodTrack.API.DTOs.Common;
using GoodTrack.API.DTOs.Credits;
using GoodTrack.API.Models;

namespace GoodTrack.API.Services;

/// <summary>
/// Service managing user credits and subscription plan actions.
/// </summary>
public sealed class CreditsService : ICreditsService
{
    private const int HistoryPageSize = 10;

    /// <summary>Sayfa numarası istemciden gelir; atlanacak satır sayısı taşmasın diye sınırlanır.</summary>
    private const int MaxHistoryPage = 100_000;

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
        => await RenewAndSaveIfDueAsync(await LoadOrCreateAsync(userId, cancellationToken), cancellationToken);

    /// <summary>Vadesi gelmiş dönemi kapatır; ekran, plan denetimi ve sipariş aynı güncel planı ve bakiyeyi görür.</summary>
    private async Task<UserCredit> RenewAndSaveIfDueAsync(UserCredit record, CancellationToken cancellationToken)
    {
        const int maxAttempts = 3;

        for (int attempt = 1; RenewIfDue(record); attempt++)
        {
            try
            {
                await _creditsRepository.SaveAsync(record, cancellationToken);
                return record;
            }
            catch (DbUpdateConcurrencyException) when (attempt < maxAttempts)
            {
                // Başka bir istek yenilemiş veya bakiyeyi değiştirmiş olabilir; güncel kayıt yeniden değerlendirilir.
                await _creditsRepository.ReloadAsync(record, cancellationToken);
            }
        }

        return record;
    }

    /// <summary>Kaydı yenilemeden getirir. Bakiyeyi kendi değiştirecek işlemler yenilemeyi aynı kayıtta kendileri yapar.</summary>
    private async Task<UserCredit> LoadOrCreateAsync(string userId, CancellationToken cancellationToken)
    {
        var record = await _creditsRepository.GetByUserIdAsync(userId, cancellationToken);
        if (record != null)
        {
            return record;
        }

        record = CreateFreeCredits(userId);
        AddHistory(record, CreditTransactionType.Welcome, record.Credits, t => t.Plan = record.Plan);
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
    public async Task<bool> DeductForOrderAsync(Product order, CancellationToken cancellationToken = default)
    {
        // Aynı satıcının siparişleri (ör. Etsy'den aynı anda gelen bildirimler) kilitte sıraya girer. Kilit almayan
        // işlemler (iade, kredi satın alma) araya girebilir; o zaman güncel bakiyeyle yeniden denenir (xmin).
        const int maxAttempts = 3;

        var record = await LoadOrCreateAsync(order.SellerId, cancellationToken);
        await _creditsRepository.LockAsync(record, cancellationToken);

        for (int attempt = 1; ; attempt++)
        {
            // Vade geçmiş ama yenileme taraması henüz çalışmamışsa sipariş yeni dönemin kredisinden düşülür.
            RenewIfDue(record);

            if (record.Credits < CreditCost.OrderCreation)
            {
                throw new InsufficientCreditsException(Messages.Credits.Insufficient);
            }

            // Önce yenilemede zaten sıfırlanacak aylık kredi harcanır; satın alınanlar sona kalır.
            bool usesPurchased = record.Credits - record.PurchasedCredits < CreditCost.OrderCreation;
            record.Credits -= CreditCost.OrderCreation;
            if (usesPurchased)
            {
                record.PurchasedCredits -= CreditCost.OrderCreation;
            }

            AddOrderHistory(record, CreditTransactionType.Order, -CreditCost.OrderCreation, order);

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

        await ApplyPlanAsync(record, targetPlan, purchased: true, cancellationToken);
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
        var existing = await _creditsRepository.GetByUserIdAsync(user.Id, cancellationToken);
        // Vadesi gelmiş plan (ör. iptal edilmiş Pro) önce kapanır; yoksa aynı planı yeniden atamak hiçbir şey yapmazdı.
        var record = existing != null
            ? await RenewAndSaveIfDueAsync(existing, cancellationToken)
            : new UserCredit { UserId = user.Id, Plan = SubscriptionPlan.Free };

        if (!record.Plan.Equals(target.Plan, StringComparison.OrdinalIgnoreCase))
        {
            await ApplyPlanAsync(record, target, purchased: false, cancellationToken);
        }
    }

    /// <inheritdoc />
    public async Task<UserCredit> SetPlanCancellationAsync(string userId, bool cancelAtPeriodEnd, CancellationToken cancellationToken = default)
    {
        const int maxAttempts = 3;
        var record = await LoadOrCreateAsync(userId, cancellationToken);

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

    private bool RenewIfDue(UserCredit record)
    {
        var now = DateTime.UtcNow;
        if (record.RenewsAt > now) return false;

        _creditsRepository.AddTransaction(CreditRenewalService.ApplyRenewal(record, now));
        return true;
    }

    private async Task ApplyPlanAsync(UserCredit record, PlanDefinition targetPlan, bool purchased, CancellationToken cancellationToken)
    {
        int previousBalance = record.Credits;
        record.Plan = targetPlan.Plan;
        record.CancelAtPeriodEnd = false;
        ResetMonthlyCredits(record, targetPlan);
        record.PlanStartedAt = DateTime.UtcNow;
        record.RenewsAt = record.PlanStartedAt.AddMonths(1);

        await _creditsRepository.EndPlanPeriodAsync(record.UserId, record.PlanStartedAt, cancellationToken);
        AddHistory(
            record,
            purchased ? CreditTransactionType.Plan : CreditTransactionType.PlanAssigned,
            record.Credits - previousBalance,
            t =>
            {
                t.Plan = targetPlan.Plan;
                // Yöneticinin atadığı plan satın alma değildir; ödeme geçmişine girmez.
                if (purchased) SetPayment(t, targetPlan.Price, record.PlanStartedAt, record.RenewsAt);
            });
        await _creditsRepository.SaveAsync(record, cancellationToken);
    }

    /// <summary>
    /// Bakiyenin aylık kısmını planın aylık kredisine eşitler: kalan aylık kredi ne yenilemede ne plan
    /// değişiminde devreder. Satın alınan ve yöneticinin eklediği krediler aynen korunur.
    /// </summary>
    internal static void ResetMonthlyCredits(UserCredit record, PlanDefinition plan)
    {
        record.Credits = (int)Math.Min(int.MaxValue, (long)plan.MonthlyCredits + record.PurchasedCredits);
    }

    /// <inheritdoc />
    public async Task<int> GrantCreditsAsync(User user, int amount, Guid requestId, CancellationToken cancellationToken = default)
    {
        if (user.Role != Roles.Seller)
        {
            throw new BusinessRuleException("Yalnızca satıcılara kredi eklenebilir.");
        }

        if (amount <= 0)
        {
            throw new ArgumentException("Kredi miktarı pozitif bir tam sayı olmalıdır.");
        }

        if (requestId == Guid.Empty)
        {
            throw new ArgumentException(Messages.Common.MissingRequestData);
        }

        if (!await IsRepeatedGrantAsync(user.Id, amount, requestId, cancellationToken))
        {
            try
            {
                return (await AddCreditsAsync(user.Id, amount, CreditTransactionType.Grant, price: null, requestId, cancellationToken)).Credits;
            }
            catch (DbUpdateException)
            {
                // Aynı istek eşzamanlı iki kez geldiyse krediyi diğeri eklemiştir (kimlik tekildir). Başka bir hata yutulmaz.
                if (!await IsRepeatedGrantAsync(user.Id, amount, requestId, cancellationToken)) throw;
                var record = await LoadOrCreateAsync(user.Id, cancellationToken);
                await _creditsRepository.ReloadAsync(record, cancellationToken);
                return record.Credits;
            }
        }

        return (await GetOrCreateCreditsAsync(user.Id, cancellationToken)).Credits;
    }

    /// <summary>Bu istek daha önce işlendi mi? Kimlik başka bir kredi hareketinde kullanıldıysa hata verir.</summary>
    private async Task<bool> IsRepeatedGrantAsync(string userId, int amount, Guid requestId, CancellationToken cancellationToken)
    {
        var existing = await _creditsRepository.GetTransactionByRequestIdAsync(requestId, cancellationToken);
        if (existing == null) return false;

        return existing.UserId == userId && existing.Amount == amount
            ? true
            : throw new ConflictException(Messages.Credits.RequestAlreadyUsed);
    }

    /// <inheritdoc />
    public Task<UserCredit> TopUpAsync(string userId, string packageId, CancellationToken cancellationToken = default)
    {
        var package = SubscriptionPlanCatalog.FindPackage(packageId)
            ?? throw new ArgumentException("Geçersiz kredi paketi seçimi!");

        return AddCreditsAsync(userId, package.Credits, CreditTransactionType.Package, package.Price, requestId: null, cancellationToken);
    }

    private async Task<UserCredit> AddCreditsAsync(string userId, int amount, string type, decimal? price, Guid? requestId, CancellationToken cancellationToken)
    {
        // Bakiye xmin ile optimistic-lock'lu; eşzamanlı sipariş düşümüyle çakışırsa
        // güncel değeri yükleyip sınırlı sayıda tekrar dene (DeductForOrderAsync ile aynı desen).
        const int maxAttempts = 3;
        var record = await GetOrCreateCreditsAsync(userId, cancellationToken);

        for (int attempt = 1; ; attempt++)
        {
            if (record.Credits > CreditCost.MaxBalance - amount)
            {
                throw new BusinessRuleException(Messages.Credits.LimitExceeded);
            }

            record.Credits += amount;
            record.PurchasedCredits += amount;
            AddHistory(record, type, amount, t =>
            {
                t.RequestId = requestId;
                if (price != null) SetPayment(t, price.Value, t.CreatedAt, periodEnd: null);
            });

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
    public async Task RefundCreditAsync(Product order, CancellationToken cancellationToken = default)
    {
        // Bakiye xmin ile optimistic-lock'lu; eşzamanlı sipariş düşümüyle çakışırsa güncel değeri
        // yükleyip sınırlı sayıda tekrar dene (DeductForOrderAsync/TopUpAsync ile aynı desen).
        // Retry olmadan çakışma DbUpdateConcurrencyException fırlatır ve iade sessizce kaybolurdu.
        const int maxAttempts = 3;
        bool toPurchased = order.PaidWithPurchasedCredit;
        var record = await LoadOrCreateAsync(order.SellerId, cancellationToken);

        for (int attempt = 1; ; attempt++)
        {
            // Önceki dönemde harcanan aylık kredi, kullanılmasa da yenilemede silinecekti; iade edilirse birikirdi.
            if (!toPurchased && order.CreatedAt < CurrentPeriodStart(record))
            {
                AddOrderHistory(record, CreditTransactionType.RefundExpired, 0, order);
            }
            else
            {
                record.Credits += CreditCost.OrderCreation;
                if (toPurchased)
                {
                    record.PurchasedCredits += CreditCost.OrderCreation;
                }

                AddOrderHistory(record, CreditTransactionType.Refund, CreditCost.OrderCreation, order);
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

    private void AddOrderHistory(UserCredit record, string type, int amount, Product order)
        => AddHistory(record, type, amount, t =>
        {
            t.OrderCode = order.Code;
            t.EtsyReceiptId = order.EtsyReceiptId;
        });

    private void AddHistory(UserCredit record, string type, int amount, Action<CreditTransaction>? describe = null)
        => _creditsRepository.AddTransaction(CreateTransaction(record, type, amount, describe));

    /// <summary>Bakiye değiştikten SONRA çağrılır: BalanceAfter kaydın güncel bakiyesidir.</summary>
    internal static CreditTransaction CreateTransaction(
        UserCredit record, string type, int amount, Action<CreditTransaction>? describe = null)
    {
        var transaction = new CreditTransaction
        {
            UserId = record.UserId,
            Type = type,
            Amount = amount,
            BalanceAfter = record.Credits,
            CreatedAt = DateTime.UtcNow
        };
        describe?.Invoke(transaction);
        return transaction;
    }

    internal static void SetPayment(CreditTransaction transaction, decimal price, DateTime periodStart, DateTime? periodEnd)
    {
        transaction.Price = price;
        transaction.PeriodStart = periodStart;
        transaction.PeriodEnd = periodEnd;
        // Ödeme simülasyonu: hiçbir tutar tahsil edilmiyor. Gerçek ödeme bağlanınca sonuç buradan işlenmeli.
        transaction.IsTestPayment = true;
    }

    /// <inheritdoc />
    public async Task<PagedResult<CreditUsageDto>> GetUsageHistoryAsync(string userId, int page, CancellationToken cancellationToken = default)
    {
        page = Math.Clamp(page, 1, MaxHistoryPage);
        var (items, total) = await _creditsRepository.GetTransactionsAsync(userId, paymentsOnly: false, page, HistoryPageSize, cancellationToken);
        var rows = items
            .Select(t => new CreditUsageDto(t.Id, t.Type, t.Amount, t.BalanceAfter, t.OrderCode, t.EtsyReceiptId, t.Plan, t.CreatedAt))
            .ToList();
        return new PagedResult<CreditUsageDto>(rows, total, page, HistoryPageSize);
    }

    /// <inheritdoc />
    public async Task<PagedResult<CreditPaymentDto>> GetPaymentHistoryAsync(string userId, int page, CancellationToken cancellationToken = default)
    {
        page = Math.Clamp(page, 1, MaxHistoryPage);
        var (items, total) = await _creditsRepository.GetTransactionsAsync(userId, paymentsOnly: true, page, HistoryPageSize, cancellationToken);
        var rows = items
            .Select(t => new CreditPaymentDto(
                t.Id, t.Type, SubscriptionPlanCatalog.FindPlan(t.Plan)?.MonthlyCredits ?? t.Amount, t.Plan,
                t.Price ?? 0, t.IsTestPayment, t.PeriodStart ?? t.CreatedAt, t.PeriodEnd, t.CreatedAt))
            .ToList();
        return new PagedResult<CreditPaymentDto>(rows, total, page, HistoryPageSize);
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
