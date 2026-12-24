using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using GoodTrack.API.Constants;
using GoodTrack.API.Infrastructure;
using GoodTrack.API.Infrastructure.Repositories;
using GoodTrack.API.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;

namespace GoodTrack.API.Tests;

/// <summary>Yönetici panelindeki kullanıcı listesinin sunucuda aranması ve sayfalanması.</summary>
public sealed class AdminUserListTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _context;
    private readonly PostgresUserRepository _repository;

    public AdminUserListTests()
    {
        _connection.Open();
        _context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options, Mock.Of<IHttpContextAccessor>());
        _context.Database.EnsureCreated();
        _repository = new PostgresUserRepository(_context);
        for (var i = 1; i <= 5; i++) Add($"user{i}", Roles.Seller, createdAt: "2026-01-01T00:00:00.0000000Z");
        Add("newest", Roles.Mfr, createdAt: "2026-02-01T00:00:00.0000000Z", firstName: "Işıl", lastName: "Çınar");
        Add("boss", Roles.Admin, createdAt: "2025-01-01T00:00:00Z");
        Add("gone", Roles.Seller, createdAt: "2026-03-01T00:00:00.0000000Z", deletedAt: DateTime.UtcNow);
        _context.SaveChanges();
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private void Add(string id, string role, string createdAt, string firstName = "", string lastName = "", DateTime? deletedAt = null)
        => _context.Users.Add(new User { Id = id, Username = id, Email = $"{id}@mail.test", Role = role, CreatedAt = createdAt, FirstName = firstName, LastName = lastName, DeletedAt = deletedAt });

    [Fact]
    public async Task Pages_NewestFirst_WithoutRepeats()
    {
        var names = new List<string>();
        for (var page = 1; page <= 3; page++)
        {
            var (items, totalCount) = await _repository.GetAdminUsersPageAsync(null, page, 3);
            totalCount.Should().Be(7);
            names.AddRange(items.Select(u => u.Username));
        }

        names.Should().Equal("newest", "user1", "user2", "user3", "user4", "user5", "boss");
    }

    [Theory]
    [InlineData("isil cinar", "newest")]
    [InlineData("BOSS@", "boss")]
    [InlineData("gone")]
    public async Task Search_FindsByNameOrEmail(string search, params string[] expected)
    {
        var (items, totalCount) = await _repository.GetAdminUsersPageAsync(search, 1, 20);

        items.Select(u => u.Username).Should().Equal(expected);
        totalCount.Should().Be(expected.Length);
    }

    [Fact]
    public async Task Stats_CountEveryoneExceptDeletedAccounts()
        => (await _repository.GetUserStatsAsync()).Should().BeEquivalentTo(new { Total = 7, Sellers = 5, Manufacturers = 1, Admins = 1 });
}
