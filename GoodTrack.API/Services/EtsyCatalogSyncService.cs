using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using GoodTrack.API.Abstractions.Repositories;
using GoodTrack.API.Abstractions.Services;
using GoodTrack.API.Configuration;
using GoodTrack.API.Constants;
using GoodTrack.API.Models;
using GoodTrack.API.Services.Etsy;

namespace GoodTrack.API.Services;

/// <summary>
/// Etsy mağazası bağlı satıcıların kataloğunu düzenli aralıklarla eşitler (varsayılan 5 dakika). Siparişlere
/// dokunmaz: sipariş aktarımı kredi harcadığından satıcının düğmesiyle yapılır.
///
/// Advisory lock kullanılmaz: iş tekrarlanabilir ve iki instance çakışırsa unique indeks yinelenen ürünü
/// reddeder, sonraki tur düzeltir.
/// </summary>
public sealed class EtsyCatalogSyncService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<EtsyCatalogSyncService> _logger;

    public EtsyCatalogSyncService(IServiceScopeFactory scopeFactory, IConfiguration configuration, ILogger<EtsyCatalogSyncService> logger)
    {
        _scopeFactory = scopeFactory;
        _configuration = configuration;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (EtsySettings.ResolveCatalogSyncInterval(_configuration) is not { } interval)
        {
            _logger.LogInformation("Automatic Etsy catalog sync is disabled.");
            return;
        }

        using var timer = new PeriodicTimer(interval);
        do
        {
            try
            {
                await SyncAllAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // Job hataları uygulamayı düşürmez; bir sonraki turda tekrar denenir.
                _logger.LogError(ex, "Automatic Etsy catalog sync round failed.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    internal async Task SyncAllAsync(CancellationToken cancellationToken)
    {
        using var listScope = _scopeFactory.CreateScope();
        var userIds = await listScope.ServiceProvider.GetRequiredService<IEtsyConnectionRepository>()
            .GetUserIdsWithActiveConnectionAsync(cancellationToken);

        foreach (var userId in userIds)
        {
            if (!EtsyRateLimitingHandler.HasQuotaForAutomaticCalls)
            {
                _logger.LogWarning("Automatic Etsy catalog sync paused: the daily Etsy quota is running low.");
                return;
            }

            await SyncUserAsync(userId, cancellationToken);
        }
    }

    /// <summary>Her satıcı kendi scope'unda işlenir; birinin hatası diğerlerini etkilemez.</summary>
    private async Task SyncUserAsync(string userId, CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        try
        {
            if (await scope.ServiceProvider.GetRequiredService<IEtsyService>().SyncCatalogAsync(userId, cancellationToken))
            {
                await scope.ServiceProvider.GetRequiredService<INotificationService>()
                    .NotifyUsersAsync(new[] { userId }, SignalRMethods.ReceiveCatalogUpdate, cancellationToken: cancellationToken);
            }
        }
        catch (BusinessRuleException ex)
        {
            // Ücretsiz plana dönmüş satıcı, kesilen izin veya geçici Etsy hatası; ayrıntıyı EtsyService yazar.
            _logger.LogInformation("Automatic Etsy catalog sync skipped for user {UserId}: {Reason}", userId, ex.Message);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogError(ex, "Automatic Etsy catalog sync failed for user {UserId}.", userId);
        }
    }
}
