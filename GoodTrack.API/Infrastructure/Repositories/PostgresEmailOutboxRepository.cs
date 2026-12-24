using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using GoodTrack.API.Abstractions.Repositories;
using GoodTrack.API.Models;

namespace GoodTrack.API.Infrastructure.Repositories;

public sealed class PostgresEmailOutboxRepository : IEmailOutboxRepository
{
    private readonly AppDbContext _context;

    public PostgresEmailOutboxRepository(AppDbContext context)
    {
        _context = context;
    }

    public void Add(OutboxEmail email) => _context.OutboxEmails.Add(email);

    public Task RemoveForUserAsync(string userId, CancellationToken cancellationToken = default)
        => _context.OutboxEmails.Where(e => e.UserId == userId).ExecuteDeleteAsync(cancellationToken);

    public Task RemoveAsync(Guid id, CancellationToken cancellationToken = default)
        => _context.OutboxEmails.Where(e => e.Id == id).ExecuteDeleteAsync(cancellationToken);

    public Task<int> RemoveExpiredAsync(DateTime nowUtc, CancellationToken cancellationToken = default)
        => _context.OutboxEmails.Where(e => e.ExpiresAt <= nowUtc).ExecuteDeleteAsync(cancellationToken);

    public Task<List<OutboxEmail>> GetDueAsync(DateTime nowUtc, CancellationToken cancellationToken = default)
        => _context.OutboxEmails
            .AsNoTracking()
            .Where(e => e.NextAttemptAt <= nowUtc)
            .OrderBy(e => e.CreatedAt)
            .ToListAsync(cancellationToken);

    public Task<DateTime?> GetNextAttemptAtAsync(CancellationToken cancellationToken = default)
        => _context.OutboxEmails.MinAsync(e => (DateTime?)e.NextAttemptAt, cancellationToken);

    public Task RescheduleAsync(Guid id, int attempts, DateTime nextAttemptAt, CancellationToken cancellationToken = default)
        => _context.OutboxEmails
            .Where(e => e.Id == id)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(e => e.Attempts, attempts).SetProperty(e => e.NextAttemptAt, nextAttemptAt),
                cancellationToken);
}
