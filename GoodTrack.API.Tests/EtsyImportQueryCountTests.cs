using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using Xunit.Abstractions;
using GoodTrack.API.Abstractions.Services;
using GoodTrack.API.Constants;
using GoodTrack.API.DTOs.Etsy;
using GoodTrack.API.Infrastructure;
using GoodTrack.API.Infrastructure.Repositories;
using GoodTrack.API.Models;
using GoodTrack.API.Services;

namespace GoodTrack.API.Tests;

/// <summary>Toplu Etsy aktarımında sipariş başına yapılan veritabanı sorguları gerçek depolarla sayılır.</summary>
public class EtsyImportQueryCountTests : IDisposable
{
    /// <summary>İzin, bakiye (okuma, kilitli okuma, yazma), hareket, sipariş, iki denetim kaydı ve bekleyen kaydın silinmesi.</summary>
    private const int MaxQueriesPerOrder = 9;

    private const int SharedQueries = 10;

    private readonly SqliteConnection _connection;
    private readonly AppDbContext _context;
    private readonly CommandCounter _commands = new();
    private readonly Mock<IEtsyApiClient> _etsy = new();
    private readonly EtsyService _service;
    private readonly ITestOutputHelper _output;

    public EtsyImportQueryCountTests(ITestOutputHelper output)
    {
        _output = output;
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _context = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).AddInterceptors(_commands).Options,
            Mock.Of<IHttpContextAccessor>());
        _context.Database.EnsureCreated();
        _context.Users.AddRange(
            new User { Id = "s1", Username = "seller", Email = "s@x", Role = Roles.Seller },
            new User { Id = "m1", Username = "maker", Email = "m@x", Role = Roles.Mfr });
        _context.UserConnections.Add(new UserConnection { Id = "c1", SellerId = "s1", ManufacturerId = "m1" });
        _context.UserCredits.Add(new UserCredit { Id = "uc", UserId = "s1", Plan = SubscriptionPlan.Enterprise, Credits = 500, RenewsAt = DateTime.UtcNow.AddDays(10) });
        _context.EtsyConnections.Add(new EtsyConnection { UserId = "s1", EtsyShopId = "7", EtsyShopName = "shop", IsActive = true, TokenExpiresAt = DateTime.UtcNow.AddHours(1), ConnectedAt = DateTime.UtcNow.AddDays(-5) });
        _context.CatalogProducts.Add(new CatalogProduct { Id = "p1", SellerId = "s1", ProductCode = "RING", ManufacturerId = "m1", ManufacturerName = "maker", CreatedAt = "2026-01-01" });
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        var orders = new PostgresProductRepository(_context);
        var catalog = new PostgresCatalogRepository(_context);
        var users = new PostgresUserRepository(_context);
        var credits = new CreditsService(new PostgresCreditsRepository(_context));
        var storage = new Mock<IImageStorageService>();
        storage.Setup(s => s.StoreImageAsync(It.IsAny<string?>())).ReturnsAsync((string? image) => image);
        var products = new ProductService(
            orders, catalog, new PostgresUserConnectionRepository(_context), Mock.Of<INotificationService>(),
            storage.Object, Mock.Of<IImageCleanupService>(), credits, new DbTransactionRunner(_context));
        _service = new EtsyService(
            _etsy.Object, Mock.Of<IEtsyOAuthService>(), new PostgresEtsyConnectionRepository(_context), catalog, orders,
            EtsyReceiptServices.Reader(_context, _etsy.Object), EtsyReceiptServices.Importer(_context, products), Mock.Of<IOrderWorkflowService>(), credits, new PostgresSkippedEtsyOrderRepository(_context),
            Mock.Of<INotificationService>(), Mock.Of<ILogger<EtsyService>>());
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private void SetReceipts(int count)
    {
        var receipts = Enumerable.Range(1, count).Select(i => new EtsyReceipt
        {
            ReceiptId = i,
            Status = "paid",
            Transactions = new List<EtsyTransaction> { new() { TransactionId = 1000 + i, ListingId = 5, Sku = "RING", Quantity = 1 } }
        }).ToList();
        _etsy.Setup(e => e.GetCanceledReceiptsAsync(It.IsAny<string>(), It.IsAny<EtsyCredentials>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<EtsyReceipt>());
        _etsy.Setup(e => e.GetUnshippedPaidReceiptsAsync(It.IsAny<string>(), It.IsAny<EtsyCredentials>(), It.IsAny<DateTimeOffset>(), It.IsAny<DateTimeOffset?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(receipts);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(20)]
    [InlineData(100)]
    public async Task Sync_ReadsSharedDataOnce(int receipts)
    {
        SetReceipts(receipts);
        _commands.Texts.Clear();

        var result = await _service.SyncRecentOrdersAsync("s1");

        result.Created.Should().Be(receipts);
        _context.Products.Count().Should().Be(receipts);
        _output.WriteLine($"{receipts}: {_commands.Texts.Count}");
        _commands.Texts.Count(t => t.Contains("FROM \"users\"")).Should().BeLessThanOrEqualTo(receipts + 2, "satıcı ve mağaza bir kez, üretici izni sipariş başına bir kez okunur");
        _commands.Texts.Count(t => t.Contains("FROM \"catalog_products\"")).Should().BeLessThanOrEqualTo(2, "aynı katalog ürünü her siparişte yeniden okunmaz");
        _commands.Texts.Count.Should().BeLessThanOrEqualTo((receipts * MaxQueriesPerOrder) + SharedQueries);

        // İkinci eşitleme hiçbir şeyi yeniden oluşturmaz.
        (await _service.SyncRecentOrdersAsync("s1")).Created.Should().Be(0);
        _context.Products.Count().Should().Be(receipts);
    }

    private sealed class CommandCounter : DbCommandInterceptor
    {
        public List<string> Texts { get; } = new();

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Texts.Add(command.CommandText);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            Texts.Add(command.CommandText);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
