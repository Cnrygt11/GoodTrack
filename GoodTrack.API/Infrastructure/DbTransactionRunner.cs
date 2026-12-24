using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using GoodTrack.API.Abstractions.Services;

namespace GoodTrack.API.Infrastructure;

public sealed class DbTransactionRunner : ITransactionRunner
{
    /// <summary>Kayıt okunduktan sonra başkası değiştirdiyse iş, güncel kayıtla bir kez daha denenir.</summary>
    private const int MaxAttempts = 2;

    private readonly AppDbContext _context;

    public DbTransactionRunner(AppDbContext context)
    {
        _context = context;
    }

    public async Task<T> RunAsync<T>(Func<Task<T>> work, CancellationToken cancellationToken = default)
    {
        var strategy = _context.Database.CreateExecutionStrategy();
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await strategy.ExecuteAsync(() => RunOnceAsync(work, cancellationToken));
            }
            catch (DbUpdateConcurrencyException) when (attempt < MaxAttempts)
            {
                // Bir sonraki deneme kaydı yeniden okur ve iş kurallarını güncel duruma göre uygular.
            }
        }
    }

    private async Task<T> RunOnceAsync<T>(Func<Task<T>> work, CancellationToken cancellationToken)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var result = await work();
            await transaction.CommitAsync(cancellationToken);
            return result;
        }
        catch
        {
            // Geri alınan değişiklikler bellekte de kalmamalı; aksi halde aynı istekteki sonraki kayda karışır.
            _context.ChangeTracker.Clear();
            throw;
        }
    }
}
