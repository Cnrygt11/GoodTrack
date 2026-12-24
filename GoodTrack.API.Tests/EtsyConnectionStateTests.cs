using System;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;
using GoodTrack.API.Constants;
using GoodTrack.API.Infrastructure;
using GoodTrack.API.Infrastructure.Repositories;
using GoodTrack.API.Models;

namespace GoodTrack.API.Tests;

/// <summary>Bağlantının izni ile hesabın durumu ayrıdır: ikisi de uygunsa mağaza çalışır.</summary>
public class EtsyConnectionStateTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext _context;
    private readonly PostgresEtsyConnectionRepository _repository;

    public EtsyConnectionStateTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options, Mock.Of<IHttpContextAccessor>());
        _context.Database.EnsureCreated();
        AddSeller("open");
        AddSeller("closed", deactivatedAt: DateTime.UtcNow);
        AddSeller("suspended", isActive: false);
        AddSeller("revoked", permission: false);
        _context.SaveChanges();
        _repository = new PostgresEtsyConnectionRepository(_context);
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private void AddSeller(string id, bool isActive = true, DateTime? deactivatedAt = null, bool permission = true)
    {
        _context.Users.Add(new User { Id = id, Username = id, Email = id + "@x", Role = Roles.Seller, IsActive = isActive, DeactivatedAt = deactivatedAt });
        _context.EtsyConnections.Add(new EtsyConnection { UserId = id, EtsyShopId = "1", EtsyShopName = id, IsActive = permission });
    }

    [Fact]
    public async Task ShopConnections_OnlyOpenAccountsWithPermission()
    {
        var connections = await _repository.GetActiveByShopIdAsync("1");

        connections.Select(c => c.UserId).Should().Equal("open");
    }

    [Theory]
    [InlineData("open", 1)]
    [InlineData("closed", 0)]
    [InlineData("suspended", 0)]
    [InlineData("revoked", 0)]
    public async Task UserConnections_DependOnAccountAndPermission(string userId, int expected)
        => (await _repository.GetActiveForUserAsync(userId)).Should().HaveCount(expected);
}
