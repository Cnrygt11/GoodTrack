using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using GoodTrack.API.Models;

namespace GoodTrack.API.Abstractions.Repositories;

/// <summary>
/// Defines data access operations for user credit records.
/// </summary>
public interface ICreditsRepository
{
    /// <summary>
    /// Retrieves the credit record for a specific user.
    /// </summary>
    /// <param name="userId">The ID of the user.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The UserCredit record if found; otherwise, null.</returns>
    Task<UserCredit?> GetByUserIdAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves or updates the credit record.
    /// </summary>
    /// <param name="userCredit">The user credit record to save.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    Task SaveAsync(UserCredit userCredit, CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds a history entry that is stored by the next <see cref="SaveAsync"/>, together with the balance it describes.
    /// If that save fails the entry is dropped, so a retry has to add it again.
    /// </summary>
    void AddTransaction(CreditTransaction transaction);

    /// <summary>
    /// Ends the seller's running plan payment period at <paramref name="endedAt"/> because another plan replaces it.
    /// Stored by the next <see cref="SaveAsync"/>.
    /// </summary>
    Task EndPlanPeriodAsync(string userId, DateTime endedAt, CancellationToken cancellationToken = default);

    /// <summary>Returns the entry created by the given admin request, or null.</summary>
    Task<CreditTransaction?> GetTransactionByRequestIdAsync(Guid requestId, CancellationToken cancellationToken = default);

    /// <summary>Returns a page of the user's credit history, newest first, and the total number of entries.</summary>
    /// <param name="paymentsOnly">True to return only purchases and plan renewals.</param>
    Task<(List<CreditTransaction> Items, int TotalCount)> GetTransactionsAsync(
        string userId, bool paymentsOnly, int page, int pageSize, CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes other requests that spend this user's credits wait until the current transaction ends, then reloads the
    /// balance. Call it inside a transaction.
    /// </summary>
    Task LockAsync(UserCredit userCredit, CancellationToken cancellationToken = default);

    /// <summary>
    /// Discards unsaved changes to the record and reloads its current values from the database.
    /// </summary>
    Task ReloadAsync(UserCredit userCredit, CancellationToken cancellationToken = default);

    /// <summary>
    /// Yenileme vadesi gelmiş (RenewsAt &lt;= <paramref name="nowUtc"/>) kredi kayıtlarını döner.
    /// Aylık yenileme job'ı (CreditRenewalService) kullanır.
    /// </summary>
    Task<List<UserCredit>> GetDueForRenewalAsync(DateTime nowUtc, CancellationToken cancellationToken = default);
}
