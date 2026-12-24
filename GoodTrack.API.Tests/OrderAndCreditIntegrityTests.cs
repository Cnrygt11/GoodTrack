using System;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.AspNetCore.Identity;
using Moq;
using GoodTrack.API.Abstractions.Services;
using GoodTrack.API.Constants;
using GoodTrack.API.DTOs.Product;
using GoodTrack.API.Infrastructure;
using GoodTrack.API.Infrastructure.Repositories;
using GoodTrack.API.Models;
using GoodTrack.API.Services;
using Xunit;

namespace GoodTrack.API.Tests;

/// <summary>Tekrarlanan istek, eski ekrandan kayıt, dönem sonu ve silinen ilişkiler gerçek depolarla denenir.</summary>
public class OrderAndCreditIntegrityTests : IDisposable
{
    private const string OldImage = "https://img.example/old.jpg";
    private const string NewImage = "https://img.example/new.jpg";

    private readonly SqliteConnection _connection;
    private readonly AppDbContext _context;
    private readonly CreditsService _credits;
    private readonly ProductService _products;
    private readonly CatalogService _catalog;
    private readonly User _seller = new() { Id = "s1", Username = "seller", Email = "s@x", Role = Roles.Seller };

    public OrderAndCreditIntegrityTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options, Mock.Of<IHttpContextAccessor>());
        _context.Database.EnsureCreated();
        _context.Users.AddRange(
            _seller,
            new User { Id = "s2", Username = "other", Email = "o@x", Role = Roles.Seller },
            new User { Id = "m1", Username = "maker", Email = "m@x", Role = Roles.Mfr });
        _context.UserConnections.AddRange(
            new UserConnection { Id = "c1", SellerId = "s1", ManufacturerId = "m1" },
            new UserConnection { Id = "c2", SellerId = "s2", ManufacturerId = "m1" });
        _context.SaveChanges();

        var storage = new Mock<IImageStorageService>();
        storage.Setup(s => s.StoreImageAsync(It.IsAny<string?>())).ReturnsAsync((string? image) => image);
        var orders = new PostgresProductRepository(_context);
        var catalog = new PostgresCatalogRepository(_context);
        _credits = new CreditsService(new PostgresCreditsRepository(_context));
        _catalog = new CatalogService(catalog, orders, storage.Object, Mock.Of<IImageCleanupService>());
        _products = new ProductService(
            orders, catalog, new PostgresUserConnectionRepository(_context),
            Mock.Of<INotificationService>(), storage.Object, Mock.Of<IImageCleanupService>(),
            _credits, new DbTransactionRunner(_context));
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public async Task CreateOrder_ManufacturerClosedOrDisconnected_SpendsNoCredit()
    {
        await SeedCreditsAsync(SubscriptionPlan.Pro, cancelled: false, DateTime.UtcNow.AddDays(10));
        _context.UserConnections.Remove(_context.UserConnections.Single(c => c.Id == "c1"));
        await _context.SaveChangesAsync();

        await _products.Invoking(p => p.CreateOrderAsync("s1", "seller", NewOrder())).Should().ThrowAsync<UnauthorizedAccessException>();

        _context.Users.Single(u => u.Id == "m1").DeactivatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();

        await _products.Invoking(p => p.CreateOrderAsync("s1", "seller", NewOrder())).Should().ThrowAsync<ArgumentException>();
        _context.Products.Should().BeEmpty();
        _context.UserCredits.AsNoTracking().Single().Credits.Should().Be(100);
    }

    private static CreateProductDto NewOrder(Guid? requestId = null, string code = "RING-1")
        => new() { RequestId = requestId, Code = code, ManufacturerId = "m1", Length = "50cm" };

    private async Task SeedCreditsAsync(string plan, bool cancelled, DateTime renewsAt)
    {
        _context.UserCredits.Add(new UserCredit
        {
            Id = "uc1",
            UserId = "s1",
            Plan = plan,
            Credits = 100,
            CancelAtPeriodEnd = cancelled,
            PlanStartedAt = renewsAt.AddMonths(-1),
            RenewsAt = renewsAt
        });
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();
    }

    private async Task SeedCatalogAsync()
    {
        _context.CatalogProducts.Add(new CatalogProduct { Id = "cat1", SellerId = "s1", ProductCode = "RING-1", Image = OldImage, ThumbnailImage = OldImage, ManufacturerId = "m1", ManufacturerName = "maker" });
        _context.Products.AddRange(
            new Product { Id = "o1", Code = "RING-1", SellerId = "s1", ManufacturerId = "m1", CatalogProductId = "cat1", ThumbnailImage = OldImage, Status = OrderStatus.Awaiting, CreatedAt = DateTime.UtcNow },
            new Product { Id = "slim", Code = "RING-1", SellerId = "s1", ManufacturerId = "m1", CatalogProductId = "cat1", Status = OrderStatus.Shipped, SlimmedAt = DateTime.UtcNow, CreatedAt = DateTime.UtcNow });
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();
    }

    private Task<string?> ImageOfAsync(string orderId)
        => _context.Products.AsNoTracking().Where(p => p.Id == orderId).Select(p => p.Image).SingleAsync();

    [Fact]
    public async Task GetCredits_CancelledPlanHasEnded_ClosesThePlanBeforeAnswering()
    {
        await SeedCreditsAsync(SubscriptionPlan.Pro, cancelled: true, DateTime.UtcNow.AddMinutes(-1));

        var shown = await _credits.GetOrCreateCreditsAsync("s1");

        shown.Plan.Should().Be(SubscriptionPlan.Free);
        var stored = await _context.UserCredits.AsNoTracking().SingleAsync();
        (stored.Plan, stored.Credits).Should().Be((SubscriptionPlan.Free, 5));
        stored.RenewsAt.Should().BeAfter(DateTime.UtcNow);

        await _credits.GetOrCreateCreditsAsync("s1");
        (await _context.CreditTransactions.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task AssignPlan_SamePlanAlreadyEnded_StartsItAgain()
    {
        await SeedCreditsAsync(SubscriptionPlan.Pro, cancelled: true, DateTime.UtcNow.AddMinutes(-1));

        await _credits.AssignPlanAsync(_seller, SubscriptionPlan.Pro);

        var stored = await _context.UserCredits.AsNoTracking().SingleAsync();
        (stored.Plan, stored.Credits, stored.CancelAtPeriodEnd).Should().Be((SubscriptionPlan.Pro, 150, false));
    }

    [Fact]
    public async Task GrantCredits_SameRequestTwice_AddsOnce()
    {
        var requestId = Guid.NewGuid();
        var first = await _credits.GrantCreditsAsync(_seller, 20, requestId);
        var second = await _credits.GrantCreditsAsync(_seller, 20, requestId);

        second.Should().Be(first).And.Be(25);
        (await _credits.GrantCreditsAsync(_seller, 20, Guid.NewGuid())).Should().Be(45);
    }

    [Fact]
    public async Task GrantCredits_SameRequestWithAnotherAmount_IsRejected()
    {
        var requestId = Guid.NewGuid();
        await _credits.GrantCreditsAsync(_seller, 20, requestId);

        await Assert.ThrowsAsync<ConflictException>(() => _credits.GrantCreditsAsync(_seller, 30, requestId));
    }

    [Fact]
    public async Task CreateOrder_SameRequestTwice_CreatesOneOrderAndSpendsOneCredit()
    {
        var requestId = Guid.NewGuid();
        var first = await _products.CreateOrderAsync("s1", "seller", NewOrder(requestId));
        _context.ChangeTracker.Clear();
        var second = await _products.CreateOrderAsync("s1", "seller", NewOrder(requestId));

        second.Id.Should().Be(first.Id).And.Be(requestId.ToString());
        (await _context.Products.CountAsync()).Should().Be(1);
        (await _context.UserCredits.AsNoTracking().SingleAsync()).Credits.Should().Be(4);
    }

    [Fact]
    public async Task CreateOrder_RequestIdOfAnotherOrder_IsRejectedWithoutSpendingCredit()
    {
        var requestId = Guid.NewGuid();
        await _products.CreateOrderAsync("s1", "seller", NewOrder(requestId));

        await Assert.ThrowsAsync<ConflictException>(() => _products.CreateOrderAsync("s1", "seller", NewOrder(requestId, "RING-2")));
        await Assert.ThrowsAsync<ConflictException>(() => _products.CreateOrderAsync("s2", "other", NewOrder(requestId)));

        (await _context.UserCredits.AsNoTracking().SingleAsync()).Credits.Should().Be(4);
    }

    [Fact]
    public async Task UpdateOrder_OpenedBeforeAnotherChange_IsRejected()
    {
        var order = await _products.CreateOrderAsync("s1", "seller", NewOrder());
        var edit = new UpdateProductDto { Code = "A", ManufacturerId = "m1", Revision = order.Revision };

        var saved = await _products.UpdateProductAsync("s1", order.Id, edit);
        saved.Revision.Should().Be(order.Revision + 1);

        edit.Code = "B";
        (await Assert.ThrowsAsync<ConflictException>(() => _products.UpdateProductAsync("s1", order.Id, edit)))
            .Message.Should().Be(Messages.Order.ChangedMeanwhile);
        (await _context.Products.AsNoTracking().SingleAsync()).Code.Should().Be("A");
    }

    [Fact]
    public async Task ReplaceCatalogImage_ExistingOrderKeepsTheImageItWasPlacedWith()
    {
        await SeedCatalogAsync();

        await _catalog.UpdateCatalogProductAsync("s1", "cat1", new CreateCatalogProductDto
        {
            ProductCode = "RING-1",
            Image = NewImage,
            ThumbnailImage = NewImage,
            ManufacturerId = "m1",
            ManufacturerName = "maker"
        });

        (await ImageOfAsync("o1")).Should().Be(OldImage);
        (await ImageOfAsync("slim")).Should().BeNull();
    }

    [Fact]
    public async Task DeleteCatalogProduct_ExistingOrderKeepsItsImage()
    {
        await SeedCatalogAsync();
        await _catalog.DeleteCatalogProductAsync("s1", "cat1");
        (await ImageOfAsync("o1")).Should().Be(OldImage);
    }

    [Theory]
    [InlineData(OldImage, OldImage)] // Görsele dokunulmadı: siparişin kendi kopyası kalır.
    [InlineData(NewImage, null)] // Satıcı ürünü yeniden seçti: katalogdaki güncel görsel gösterilir.
    public async Task UpdateOrder_AfterCatalogImageChanged_KeepsTheCopyUnlessTheImageWasPickedAgain(string thumbnail, string? expected)
    {
        await SeedCatalogAsync();
        await new PostgresProductRepository(_context).KeepCatalogImageAsync("s1", "cat1", OldImage);

        await _products.UpdateProductAsync("s1", "o1", new UpdateProductDto { Code = "RING-1", ManufacturerId = "m1", CatalogProductId = "cat1", ThumbnailImage = thumbnail });

        (await ImageOfAsync("o1")).Should().Be(expected);
    }

    [Fact]
    public async Task Transaction_LaterStepFails_NothingIsKept()
    {
        var runner = new DbTransactionRunner(_context);

        var act = () => runner.RunAsync<int>(async () =>
        {
            await _credits.GetOrCreateCreditsAsync("s1");
            throw new InvalidOperationException("sonraki adım");
        });

        await act.Should().ThrowAsync<InvalidOperationException>();
        (await _context.UserCredits.CountAsync()).Should().Be(0);
        _context.ChangeTracker.Entries().Should().BeEmpty();
    }

    [Fact]
    public async Task Transaction_RowChangedMeanwhile_RunsOnceMore()
    {
        var attempts = 0;
        var result = await new DbTransactionRunner(_context).RunAsync(() =>
            ++attempts == 1 ? throw new DbUpdateConcurrencyException() : Task.FromResult("tamam"));

        (result, attempts).Should().Be(("tamam", 2));
    }

    [Fact]
    public async Task PromoteToAdmin_RemovesEveryTradeRelation()
    {
        _context.CatalogProducts.Add(new CatalogProduct { Id = "cat1", SellerId = "s1", ProductCode = "A", ManufacturerId = "m1", ManufacturerName = "maker" });
        _context.ConnectionRequests.Add(new ConnectionRequest { Id = "r1", SenderId = "s1", ReceiverId = "m1" });
        _context.EtsyConnections.Add(new EtsyConnection { UserId = "m1", EtsyShopId = "9", IsActive = true });
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        await Auth().PromoteToAdminAsync("m1");

        _context.ChangeTracker.Clear();
        (await _context.Users.SingleAsync(u => u.Id == "m1")).Role.Should().Be(Roles.Admin);
        (await _context.UserConnections.CountAsync()).Should().Be(0);
        (await _context.ConnectionRequests.CountAsync()).Should().Be(0);
        (await _context.CatalogProducts.SingleAsync()).ManufacturerId.Should().BeEmpty();
        (await _context.EtsyConnections.SingleAsync()).IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task PromoteToAdmin_UserHasOpenOrders_IsRejected()
    {
        await SeedCatalogAsync();

        (await Assert.ThrowsAsync<BusinessRuleException>(() => Auth().PromoteToAdminAsync("m1")))
            .Message.Should().Be(Messages.Admin.UserHasOpenOrders);
        (await _context.UserConnections.CountAsync()).Should().Be(2);
    }

    private AuthService Auth() => new(
        new PostgresUserRepository(_context), new PasswordHasher<User>(), new PostgresEtsyConnectionRepository(_context),
        new ConfigurationBuilder().Build(), Mock.Of<ILogger<AuthService>>());
}
