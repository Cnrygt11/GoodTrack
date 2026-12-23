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
                await _context.SaveChangesAsync(cancellationToken);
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
        await _context.SaveChangesAsync(cancellationToken);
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
