using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using GoodTrack.API.Infrastructure;

namespace GoodTrack.API.Configuration;

public static class DatabaseStartupCheck
{
    /// <summary>
    /// Uygulanmamış migration varsa başlatmayı durdurur. Migration'lar canlıya bilerek otomatik uygulanmaz;
    /// eksik şemayla açılıp her isteği 500'lemek yerine yeni sürüm hiç yayına girmez, eskisi çalışmaya devam eder.
    /// </summary>
    public static async Task EnsureDatabaseIsUpToDateAsync(this WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<AppDbContext>().Database;
        var pending = (await database.GetPendingMigrationsAsync()).ToList();
        if (pending.Count > 0)
        {
            throw new InvalidOperationException(
                "FATAL: Database schema is out of date. Apply these migrations before deploying: " + string.Join(", ", pending));
        }
    }
}
