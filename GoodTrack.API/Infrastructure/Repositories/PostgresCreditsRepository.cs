using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using GoodTrack.API.Abstractions.Repositories;
using GoodTrack.API.Models;

namespace GoodTrack.API.Infrastructure.Repositories;

/// <summary>
/// PostgreSQL implementation of the ICreditsRepository.
/// </summary>
public sealed class PostgresCreditsRepository : ICreditsRepository
{
    private readonly AppDbContext _context;

    /// <summary>
    /// Initializes a new instance of the <see cref="PostgresCreditsRepository"/> class.
    /// </summary>
    /// <param name="context">The database context.</param>
    public PostgresCreditsRepository(AppDbContext context)
    {
        _context = context;
    }

    /// <inheritdoc />
    public async Task<UserCredit?> GetByUserIdAsync(string userId, CancellationToken cancellationToken = default)
    {
        return await _context.UserCredits
            .FirstOrDefaultAsync(c => c.UserId == userId, cancellationToken);
    }

    /// <inheritdoc />
    public async Task SaveAsync(UserCredit userCredit, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(userCredit.Id))
        {
            userCredit.Id = Guid.NewGuid().ToString();
            await _context.UserCredits.AddAsync(userCredit, cancellationToken);
            try
            {
                await SaveWithHistoryAsync(cancellationToken);
            }
            catch (DbUpdateException)
            {
                // Eklenemeyen kayıt izlenmeye devam ederse sonraki her SaveChanges onu yeniden eklemeyi dener.
                _context.Entry(userCredit).State = EntityState.Detached;
                throw;
            }

            return;
        }

        _context.UserCredits.Update(userCredit);
        await SaveWithHistoryAsync(cancellationToken);
    }

    private async Task SaveWithHistoryAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            // Kaydedilemeyen bakiyenin hareketi de bırakılır; yoksa sonraki kayıtta geçmişe yanlış satır yazılır.
            foreach (var entry in _context.ChangeTracker.Entries<CreditTransaction>().Where(e => e.State == EntityState.Added).ToList())
            {
                entry.State = EntityState.Detached;
            }

            throw;
        }
    }

    /// <inheritdoc />
    public void AddTransaction(CreditTransaction transaction) => _context.CreditTransactions.Add(transaction);

    /// <inheritdoc />
    public Task<CreditTransaction?> GetTransactionByRequestIdAsync(Guid requestId, CancellationToken cancellationToken = default)
        => _context.CreditTransactions.AsNoTracking().FirstOrDefaultAsync(t => t.RequestId == requestId, cancellationToken);

    /// <inheritdoc />
    public async Task EndPlanPeriodAsync(string userId, DateTime endedAt, CancellationToken cancellationToken = default)
    {
        var running = await _context.CreditTransactions
            .Where(t => t.UserId == userId && t.Price != null && t.PeriodEnd > endedAt)
            .ToListAsync(cancellationToken);
        foreach (var payment in running)
        {
            payment.PeriodEnd = endedAt;
        }
    }

    /// <inheritdoc />
    public async Task<(List<CreditTransaction> Items, int TotalCount)> GetTransactionsAsync(
        string userId, bool paymentsOnly, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        var query = _context.CreditTransactions.AsNoTracking().Where(t => t.UserId == userId);
        if (paymentsOnly)
        {
            query = query.Where(t => t.Price != null);
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(t => t.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);
        return (items, totalCount);
    }

    /// <inheritdoc />
    public async Task LockAsync(UserCredit userCredit, CancellationToken cancellationToken = default)
    {
        if (_context.Database.IsNpgsql()) // Testlerdeki SQLite satır kilidi bilmez, yazmaları zaten sıraya koyar.
        {
            await _context.Database.ExecuteSqlAsync(
                $"SELECT 1 FROM user_credits WHERE user_id = {userCredit.UserId} FOR UPDATE", cancellationToken);
        }

        await ReloadAsync(userCredit, cancellationToken);
    }

    /// <inheritdoc />
    public Task ReloadAsync(UserCredit userCredit, CancellationToken cancellationToken = default)
    {
        return _context.Entry(userCredit).ReloadAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<List<UserCredit>> GetDueForRenewalAsync(DateTime nowUtc, CancellationToken cancellationToken = default)
    {
        return await _context.UserCredits
            .Where(c => c.RenewsAt <= nowUtc)
            .ToListAsync(cancellationToken);
    }
}
