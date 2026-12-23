using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using GoodTrack.API.Abstractions.Repositories;
using GoodTrack.API.Abstractions.Services;
using GoodTrack.API.Constants;
using GoodTrack.API.Infrastructure;
using GoodTrack.API.Infrastructure.Repositories;
using GoodTrack.API.Models;
using GoodTrack.API.Services;

namespace GoodTrack.API.Tests;

/// <summary>Bağlantı kurma ve kesmenin veritabanındaki sonuçları.</summary>
public class ConnectionLifecycleTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext _context;

    public ConnectionLifecycleTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _context = NewContext();
        _context.Database.EnsureCreated();
        _context.Users.AddRange(
            new User { Id = "s1", Username = "seller", Email = "s@x", Role = Roles.Seller },
            new User { Id = "m1", Username = "mfr", Email = "m@x", Role = Roles.Mfr },
            new User { Id = "m2", Username = "other", Email = "o@x", Role = Roles.Mfr });
        _context.SaveChanges();
    }

    private AppDbContext NewContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options, Mock.Of<IHttpContextAccessor>());

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private ConnectionService BuildService(IUserConnectionRepository? connections = null) => new(
        new PostgresUserRepository(_context),
        new PostgresConnectionRequestRepository(_context),
        connections ?? new PostgresUserConnectionRepository(_context),
        new PostgresCatalogRepository(_context),
        Mock.Of<INotificationService>(),
        NullLogger<ConnectionService>.Instance);

    private async Task ConnectAsync(string manufacturerId)
    {
        _context.UserConnections.Add(new UserConnection { Id = "c-" + manufacturerId, SellerId = "s1", ManufacturerId = manufacturerId });
        await _context.SaveChangesAsync();
    }

    private void AddCatalogProduct(string id, string manufacturerId)
        => _context.CatalogProducts.Add(new CatalogProduct
        {
            Id = id,
            SellerId = "s1",
            ProductCode = id,
            ManufacturerId = manufacturerId,
            ManufacturerName = manufacturerId,
            CreatedAt = DateTime.UtcNow.ToString("o")
        });

    [Theory]
    [InlineData("s1", "m1")]
    [InlineData("m1", "s1")]
    public async Task RemoveConnection_ClearsOnlyThatManufacturerFromCatalog(string remover, string target)
    {
        await ConnectAsync("m1");
        await ConnectAsync("m2");
        AddCatalogProduct("ring", "m1");
        AddCatalogProduct("box", "m2");
        await _context.SaveChangesAsync();

        await BuildService().RemoveConnectionAsync(remover, target);

        var products = await _context.CatalogProducts.AsNoTracking().ToDictionaryAsync(p => p.Id);
        products["ring"].ManufacturerId.Should().BeEmpty();
        products["ring"].ManufacturerName.Should().BeEmpty();
        products["box"].ManufacturerId.Should().Be("m2");
    }

    [Fact]
    public async Task AcceptRequest_Repeated_IsNotAnError()
    {
        await BuildService().SendConnectionRequestAsync("m1", "mfr", Roles.Mfr, "seller");
        var requestId = _context.ConnectionRequests.Single().Id;

        await BuildService().AcceptConnectionRequestAsync("s1", requestId);
        var again = () => BuildService().AcceptConnectionRequestAsync("s1", requestId);

        await again.Should().NotThrowAsync();
        _context.UserConnections.Should().ContainSingle();
    }

    [Fact]
    public async Task AcceptRequest_AnotherClickConnectsFirst_Succeeds()
    {
        await BuildService().SendConnectionRequestAsync("m1", "mfr", Roles.Mfr, "seller");
        var requestId = _context.ConnectionRequests.Single().Id;
        var racing = new CompetingConnectRepository(new PostgresUserConnectionRepository(_context), NewContext);

        var act = () => BuildService(racing).AcceptConnectionRequestAsync("s1", requestId);

        await act.Should().NotThrowAsync();
        using var check = NewContext();
        check.UserConnections.Should().ContainSingle();
        check.ConnectionRequests.Single().Status.Should().Be(ConnectionRequestStatus.Accepted);
    }

    [Fact]
    public async Task GetConnections_LeavesOutClosedAccounts()
    {
        await ConnectAsync("m1");
        await ConnectAsync("m2");
        _context.Users.Single(u => u.Id == "m2").DeactivatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();

        var connections = await BuildService().GetConnectionsAsync("s1");

        connections.Select(c => c.Username).Should().Equal("mfr");
    }

    /// <summary>Kayıttan hemen önce çift tıklamanın ikinci isteği aynı bağlantıyı kurar.</summary>
    private sealed class CompetingConnectRepository(IUserConnectionRepository inner, Func<AppDbContext> newContext) : IUserConnectionRepository
    {
        public Task<System.Collections.Generic.List<UserConnection>> GetConnectionsByUserIdAsync(string userId, CancellationToken cancellationToken = default)
            => inner.GetConnectionsByUserIdAsync(userId, cancellationToken);

        public Task<bool> AreConnectedAsync(string sellerId, string manufacturerId, CancellationToken cancellationToken = default)
            => inner.AreConnectedAsync(sellerId, manufacturerId, cancellationToken);

        public async Task SaveAsync(UserConnection connection, CancellationToken cancellationToken = default)
        {
            using var competitor = newContext();
            competitor.UserConnections.Add(new UserConnection { Id = "first", SellerId = connection.SellerId, ManufacturerId = connection.ManufacturerId });
            await competitor.SaveChangesAsync(cancellationToken);
            await inner.SaveAsync(connection, cancellationToken);
        }

        public Task DeleteAsync(string sellerId, string manufacturerId, CancellationToken cancellationToken = default)
            => inner.DeleteAsync(sellerId, manufacturerId, cancellationToken);
    }
}
