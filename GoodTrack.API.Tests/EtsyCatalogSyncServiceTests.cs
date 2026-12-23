using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using GoodTrack.API.Abstractions.Repositories;
using GoodTrack.API.Abstractions.Services;
using GoodTrack.API.Configuration;
using GoodTrack.API.Constants;
using GoodTrack.API.Services;

namespace GoodTrack.API.Tests;

public class EtsyCatalogSyncServiceTests
{
    [Fact]
    public async Task SyncAll_OneSellerFails_OthersStillSync_AndOnlyChangedCatalogIsAnnounced()
    {
        var connections = new Mock<IEtsyConnectionRepository>();
        connections.Setup(r => r.GetUserIdsWithActiveConnectionAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<string> { "broken", "unchanged", "changed" });
        var etsy = new Mock<IEtsyService>();
        etsy.Setup(e => e.SyncCatalogAsync("broken", It.IsAny<CancellationToken>())).ThrowsAsync(new HttpRequestException("down"));
        etsy.Setup(e => e.SyncCatalogAsync("unchanged", It.IsAny<CancellationToken>())).ReturnsAsync(false);
        etsy.Setup(e => e.SyncCatalogAsync("changed", It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var notifications = new Mock<INotificationService>();
        await using var provider = new ServiceCollection()
            .AddSingleton(connections.Object).AddSingleton(etsy.Object).AddSingleton(notifications.Object)
            .BuildServiceProvider();
        var service = new EtsyCatalogSyncService(
            provider.GetRequiredService<IServiceScopeFactory>(), new ConfigurationBuilder().Build(), Mock.Of<ILogger<EtsyCatalogSyncService>>());

        await service.SyncAllAsync(CancellationToken.None);

        notifications.Verify(n => n.NotifyUsersAsync(
            It.Is<IReadOnlyList<string>>(ids => ids.Count == 1 && ids[0] == "changed"),
            SignalRMethods.ReceiveCatalogUpdate, null, It.IsAny<CancellationToken>()), Times.Once);
        notifications.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(null, 5)]
    [InlineData("abc", 5)]
    [InlineData("-1", 5)]
    [InlineData("15", 15)]
    [InlineData("0", null)]
    public void Interval_DefaultsToFiveMinutes_AndZeroDisables(string? value, int? minutes)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Etsy:CatalogSyncMinutes"] = value }).Build();

        EtsySettings.ResolveCatalogSyncInterval(configuration)?.TotalMinutes.Should().Be(minutes);
        (EtsySettings.ResolveCatalogSyncInterval(configuration) == null).Should().Be(minutes == null);
    }
}
