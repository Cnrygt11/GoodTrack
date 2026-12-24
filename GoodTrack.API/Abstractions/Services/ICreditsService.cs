using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using GoodTrack.API.Constants;
using GoodTrack.API.DTOs.Common;
using GoodTrack.API.DTOs.Credits;
using GoodTrack.API.Models;

namespace GoodTrack.API.Abstractions.Services;

/// <summary>
/// Service interface managing subscription plans and user credits.
/// </summary>
public interface ICreditsService
{
    /// <summary>
    /// Grants a seller additional credits and returns the resulting balance. Repeating a request with the same
    /// <paramref name="requestId"/> (for example after a lost response) does not add the credits again.
    /// </summary>
    Task<int> GrantCreditsAsync(User user, int amount, Guid requestId, CancellationToken cancellationToken = default);

    /// <summary>Admin assignment permits downgrades. Monthly credits become the new plan's; purchased and granted credits are kept.</summary>
    Task AssignPlanAsync(User user, string plan, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves or initializes a user's credit profile. A period that has already ended is renewed first.
    /// </summary>
    /// <param name="userId">The ID of the user.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The UserCredit record.</returns>
    Task<UserCredit> GetOrCreateCreditsAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deducts credits for a seller when submitting a production order.
    /// </summary>
    /// <param name="order">The order being created; its seller pays and its code is kept in the credit history.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>True when a purchased credit was spent; false when a monthly plan credit was.</returns>
    Task<bool> DeductForOrderAsync(Product order, CancellationToken cancellationToken = default);

    /// <summary>
    /// Upgrades a user's subscription plan.
    /// </summary>
    /// <param name="userId">The ID of the user.</param>
    /// <param name="plan">The plan to upgrade to.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The updated UserCredit record.</returns>
    Task<UserCredit> UpgradePlanAsync(string userId, string plan, CancellationToken cancellationToken = default);

    /// <summary>
    /// Refunds the credit of a cancelled order. A monthly plan credit spent before the current period has expired
    /// and is not returned, because plan credits do not accumulate. Either outcome is written to the credit history.
    /// </summary>
    /// <param name="order">The cancelled order.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    Task RefundCreditAsync(Product order, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves all available subscription plans.
    /// </summary>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A list of SubscriptionPlanDetail.</returns>
    Task<List<SubscriptionPlanDetail>> GetPlansAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Tek seferlik kredi paketi satın alımını uygular: paket kredisi bakiyeye eklenir.
    /// </summary>
    /// <param name="userId">Kullanıcı ID.</param>
    /// <param name="packageId">Paket kimliği (bkz. SubscriptionPlanCatalog.Packages).</param>
    /// <returns>Güncel UserCredit kaydı.</returns>
    Task<UserCredit> TopUpAsync(string userId, string packageId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Cancels the paid plan at the end of the current period, or withdraws that cancellation.
    /// </summary>
    /// <param name="userId">The ID of the user.</param>
    /// <param name="cancelAtPeriodEnd">True to cancel, false to keep the plan.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The updated UserCredit record.</returns>
    Task<UserCredit> SetPlanCancellationAsync(string userId, bool cancelAtPeriodEnd, CancellationToken cancellationToken = default);

    /// <summary>Kredi hareketleri, en yeni önce. Sayfa 1'den başlar.</summary>
    Task<PagedResult<CreditUsageDto>> GetUsageHistoryAsync(string userId, int page, CancellationToken cancellationToken = default);

    /// <summary>Satın alınan planlar, plan yenilemeleri ve kredi paketleri, en yeni önce. Sayfa 1'den başlar.</summary>
    Task<PagedResult<CreditPaymentDto>> GetPaymentHistoryAsync(string userId, int page, CancellationToken cancellationToken = default);

    /// <summary>Satın alınabilir kredi paketlerini döner.</summary>
    Task<List<CreditPackage>> GetPackagesAsync(CancellationToken cancellationToken = default);
}
