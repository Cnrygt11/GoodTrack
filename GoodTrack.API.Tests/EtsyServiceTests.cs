using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using GoodTrack.API.Abstractions.Repositories;
using GoodTrack.API.Abstractions.Services;
using GoodTrack.API.Constants;
using GoodTrack.API.DTOs.Etsy;
using GoodTrack.API.DTOs.Product;
using GoodTrack.API.Infrastructure;
using GoodTrack.API.Infrastructure.Repositories;
using GoodTrack.API.Models;
using GoodTrack.API.Services;

namespace GoodTrack.API.Tests;

public class EtsyServiceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext _context;
    private readonly Mock<IEtsyApiClient> _apiClientMock = new();
    private readonly Mock<IEtsyOAuthService> _oauthServiceMock = new();
    private readonly Mock<IEtsyConnectionRepository> _connectionRepositoryMock = new();
    private readonly Mock<IProductService> _productServiceMock = new();
    private readonly Mock<IOrderWorkflowService> _orderWorkflowMock = new();
    private readonly Mock<ICreditsRepository> _creditsRepositoryMock = new();
    private readonly Mock<INotificationService> _notificationServiceMock = new();
    private readonly EtsyService _service;

    public EtsyServiceTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options;
        var httpContextAccessorMock = new Mock<Microsoft.AspNetCore.Http.IHttpContextAccessor>();
        _context = new AppDbContext(options, httpContextAccessorMock.Object);
        _context.Database.EnsureCreated();

        _service = new EtsyService(
            _apiClientMock.Object,
            _oauthServiceMock.Object,
            _connectionRepositoryMock.Object,
            new PostgresCatalogRepository(_context),
            new PostgresProductRepository(_context),
            EtsyReceiptServices.Reader(_context, _apiClientMock.Object),
            EtsyReceiptServices.Importer(_context, _productServiceMock.Object),
            _orderWorkflowMock.Object,
            new CreditsService(_creditsRepositoryMock.Object),
            new PostgresSkippedEtsyOrderRepository(_context),
            _notificationServiceMock.Object,
            Mock.Of<ILogger<EtsyService>>());

        SetPlan(SubscriptionPlan.Pro);
    }

    private void SetPlan(string plan) => _creditsRepositoryMock
        .Setup(r => r.GetByUserIdAsync("u1", It.IsAny<CancellationToken>()))
        .ReturnsAsync(new UserCredit { Id = "c1", UserId = "u1", Plan = plan, RenewsAt = DateTime.UtcNow.AddDays(10) });

    [Fact]
    public async Task ImportListings_CancelledPlanHasEnded_IsRejected()
    {
        _creditsRepositoryMock
            .Setup(r => r.GetByUserIdAsync("u1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserCredit { Id = "c1", UserId = "u1", Plan = SubscriptionPlan.Pro, CancelAtPeriodEnd = true, RenewsAt = DateTime.UtcNow.AddMinutes(-1) });

        await Assert.ThrowsAsync<BusinessRuleException>(() => _service.FetchAndImportEtsyListingsAsync("u1"));
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private static EtsyConnection Connection(DateTime expiresAt) => new()
    {
        UserId = "u1",
        EtsyShopId = "shop-1",
        ApiKeyKeystring = "key",
        ApiKeySharedSecret = "secret",
        AccessToken = "old-access",
        RefreshToken = "old-refresh",
        TokenExpiresAt = expiresAt,
        IsActive = true,
    };

    [Fact]
    public async Task ConsumeOAuthState_UnknownState_ReturnsNull()
    {
        _oauthServiceMock
            .Setup(o => o.ConsumePendingConnectionAsync("bad", It.IsAny<CancellationToken>()))
            .ReturnsAsync((PendingConnectionState?)null);

        var result = await _service.ConsumeOAuthStateAsync("bad");

        result.Should().BeNull();
    }

    [Fact]
    public async Task RefreshAccessToken_ConnectionNotFound_Throws()
    {
        _connectionRepositoryMock
            .Setup(r => r.GetAsync("u1", "shop-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync((EtsyConnection?)null);

        var act = () => _service.RefreshAccessTokenAsync("u1", "shop-1");
        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task RefreshAccessToken_StillValid_DoesNotCallApi()
    {
        var connection = Connection(DateTime.UtcNow.AddHours(1));
        _connectionRepositoryMock
            .Setup(r => r.GetAsync("u1", "shop-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(connection);

        var result = await _service.RefreshAccessTokenAsync("u1", "shop-1");

        result.AccessToken.Should().Be("old-access");
        _apiClientMock.Verify(
            c => c.RefreshTokenAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task RefreshAccessToken_Expired_RefreshesAndSaves()
    {
        var connection = Connection(DateTime.UtcNow.AddMinutes(-1));
        _connectionRepositoryMock
            .Setup(r => r.GetAsync("u1", "shop-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(connection);
        _apiClientMock
            .Setup(c => c.RefreshTokenAsync("key", "secret", "old-refresh", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new EtsyTokenResponse { AccessToken = "new-access", RefreshToken = "new-refresh", ExpiresIn = 3600 });

        var result = await _service.RefreshAccessTokenAsync("u1", "shop-1");

        result.AccessToken.Should().Be("new-access");
        result.RefreshToken.Should().Be("new-refresh");
        result.IsActive.Should().BeTrue();
        _connectionRepositoryMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RefreshAccessToken_AccessRevoked_DeactivatesConnectionAndRethrows()
    {
        var connection = Connection(DateTime.UtcNow.AddMinutes(-1));
        _connectionRepositoryMock
            .Setup(r => r.GetAsync("u1", "shop-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(connection);
        _apiClientMock
            .Setup(c => c.RefreshTokenAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new EtsyAccessRevokedException());

        var act = () => _service.RefreshAccessTokenAsync("u1", "shop-1");
        await act.Should().ThrowAsync<EtsyAccessRevokedException>();

        connection.IsActive.Should().BeFalse();
        _connectionRepositoryMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    private void SeedOrder(string id, long? etsyReceiptId, string sellerId = "u1", string code = "SKU-1")
    {
        _context.Products.Add(new Product
        {
            Id = id,
            Code = code,
            SellerId = sellerId,
            ManufacturerId = "m1",
            Status = "awaiting",
            EtsyReceiptId = etsyReceiptId,
            CreatedAt = DateTime.UtcNow
        });
        _context.SaveChanges();
    }

    private void SeedCatalogProduct(string productCode = "etsy-111")
    {
        _context.CatalogProducts.Add(new CatalogProduct
        {
            Id = "cat-1",
            SellerId = "u1",
            ProductCode = productCode,
            ManufacturerId = "m1",
            ManufacturerName = "Üretici",
            CreatedAt = DateTime.UtcNow.ToString("o"),
        });
        _context.SaveChanges();
    }

    private void SetupReceipt(EtsyReceipt receipt)
    {
        _connectionRepositoryMock
            .Setup(r => r.GetAsync("u1", "shop-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Connection(DateTime.UtcNow.AddHours(1)));

        _apiClientMock
            .Setup(c => c.GetReceiptAsync("shop-1", receipt.ReceiptId.ToString(), It.IsAny<EtsyCredentials>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(receipt);
    }

    [Fact]
    public async Task ProcessEtsyOrderCancellation_CancelsOnlyMatchingReceiptOrders()
    {
        SeedOrder("o1", etsyReceiptId: 999);              // aynı receipt
        SeedOrder("o2", etsyReceiptId: 999);              // aynı receipt
        SeedOrder("o3", etsyReceiptId: 888);              // başka receipt — dokunulmamalı
        SeedOrder("o4", etsyReceiptId: 9990);             // benzer ama farklı sayı — dokunulmamalı
        SeedOrder("o5", etsyReceiptId: 999, sellerId: "other"); // başka satıcı — dokunulmamalı
        SeedOrder("o6", etsyReceiptId: null);             // manuel sipariş — dokunulmamalı

        await _service.ProcessEtsyOrderCancellationAsync("u1", "shop-1", "999");

        _orderWorkflowMock.Verify(s => s.ApplyExternalCancellationAsync("u1", "o1", It.IsAny<string>()), Times.Once);
        _orderWorkflowMock.Verify(s => s.ApplyExternalCancellationAsync("u1", "o2", It.IsAny<string>()), Times.Once);
        _orderWorkflowMock.Verify(s => s.ApplyExternalCancellationAsync("u1", "o3", It.IsAny<string>()), Times.Never);
        _orderWorkflowMock.Verify(s => s.ApplyExternalCancellationAsync("u1", "o4", It.IsAny<string>()), Times.Never);
        _orderWorkflowMock.Verify(s => s.ApplyExternalCancellationAsync(It.IsAny<string>(), "o5", It.IsAny<string>()), Times.Never);
        _orderWorkflowMock.Verify(s => s.ApplyExternalCancellationAsync(It.IsAny<string>(), "o6", It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task ProcessEtsyOrderCancellation_NonNumericReceiptId_DoesNothing()
    {
        SeedOrder("o1", etsyReceiptId: 999);

        await _service.ProcessEtsyOrderCancellationAsync("u1", "shop-1", "not-a-number");

        _orderWorkflowMock.Verify(
            s => s.ApplyExternalCancellationAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()),
            Times.Never);
    }

    [Fact]
    public async Task ProcessEtsyOrderSync_SameListingDifferentTransactions_CreatesSeparateOrdersWithQuantity()
    {
        // Aynı ürünün (listing 111) farklı ekstra özelliklerle alınması Etsy tarafında
        // iki ayrı transaction olur → GoodTrack'te iki ayrı sipariş oluşmalı, adetler taşınmalı.
        SeedCatalogProduct();
        SetupReceipt(new EtsyReceipt
        {
            ReceiptId = 9000,
            ShopId = 1,
            Name = "Müşteri",
            Transactions = new List<EtsyTransaction>
            {
                new() { TransactionId = 501, ListingId = 111, Quantity = 2, Title = "Ürün A" },
                new() { TransactionId = 502, ListingId = 111, Quantity = 3, Title = "Ürün A" },
            }
        });

        await _service.ProcessEtsyOrderSyncAsync("u1", "shop-1", "9000");

        _productServiceMock.Verify(s => s.CreateOrderAsync(
            "u1", It.IsAny<string>(),
            It.Is<CreateProductDto>(d => d.EtsyTransactionId == 501 && d.Quantity == 2 && d.EtsyReceiptId == 9000),
            It.IsAny<CancellationToken>()), Times.Once);

        _productServiceMock.Verify(s => s.CreateOrderAsync(
            "u1", It.IsAny<string>(),
            It.Is<CreateProductDto>(d => d.EtsyTransactionId == 502 && d.Quantity == 3 && d.EtsyReceiptId == 9000),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ProcessEtsyOrderSync_InsufficientCredits_CountsSkippedAndContinues()
    {
        // Kredi yetersizliği senkronu durdurmaz ve sipariş SESSİZCE kaybolmaz:
        // atlanan sayacı döner, kalan transaction'lar denenmeye devam eder.
        SeedCatalogProduct();
        SeedSeller();
        SetupReceipt(new EtsyReceipt
        {
            ReceiptId = 9000,
            ShopId = 1,
            Name = "Müşteri",
            Transactions = new List<EtsyTransaction>
            {
                new() { TransactionId = 601, ListingId = 111, Quantity = 1, Title = "Ürün A" },
                new() { TransactionId = 602, ListingId = 111, Quantity = 1, Title = "Ürün A" },
            }
        });

        _productServiceMock
            .Setup(s => s.CreateOrderAsync("u1", It.IsAny<string>(),
                It.Is<CreateProductDto>(d => d.EtsyTransactionId == 601), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InsufficientCreditsException("Krediniz yetersiz!"));

        var result = await _service.ProcessEtsyOrderSyncAsync("u1", "shop-1", "9000");

        result.SkippedInsufficientCredits.Should().Be(1);
        result.Created.Should().Be(1);
        _productServiceMock.Verify(s => s.CreateOrderAsync(
            "u1", It.IsAny<string>(),
            It.Is<CreateProductDto>(d => d.EtsyTransactionId == 602),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task OrdersWaitingForCredits_AreCountedUntilImportedOrCancelled()
    {
        SeedCatalogProduct();
        SeedSeller();
        SetupReceipt(ReceiptWith(601, 602));
        SetupCreateOrder().ThrowsAsync(new InsufficientCreditsException("Krediniz yetersiz!"));

        // Etsy aynı bildirimi yeniden gönderir; sipariş bir kez sayılır.
        await _service.ProcessEtsyOrderSyncAsync("u1", "shop-1", "9000");
        await _service.ProcessEtsyOrderSyncAsync("u1", "shop-1", "9000");

        (await _service.CountOrdersWaitingForCreditsAsync("u1")).Should().Be(2);
        _notificationServiceMock.Verify(n => n.NotifyUsersAsync(
            It.Is<IReadOnlyList<string>>(ids => ids.Single() == "u1"), SignalRMethods.ReceiveSkippedEtsyOrder, null, It.IsAny<CancellationToken>()), Times.Exactly(2));

        // Kredi yalnız birine yetti.
        SetupCreateOrder(601).ReturnsAsync(new ProductResponseDto());
        await _service.ProcessEtsyOrderSyncAsync("u1", "shop-1", "9000");
        (await _service.CountOrdersWaitingForCreditsAsync("u1")).Should().Be(1);

        await _service.ProcessEtsyOrderCancellationAsync("u1", "shop-1", "9000");
        (await _service.CountOrdersWaitingForCreditsAsync("u1")).Should().Be(0);
    }

    [Fact]
    public async Task OrdersWaitingForCredits_FreePlan_AreNotReported()
    {
        SeedSeller();
        _context.SkippedEtsyOrders.Add(new SkippedEtsyOrder { SellerId = "u1", ShopId = "shop-1", ReceiptId = 1, TransactionId = 1 });
        await _context.SaveChangesAsync();
        SetPlan(SubscriptionPlan.Free);

        (await _service.CountOrdersWaitingForCreditsAsync("u1")).Should().Be(0);
    }

    [Fact]
    public async Task SyncRecentOrders_ForgetsWaitingOrdersNoLongerOpenOnEtsy_AndKeepsTheRest()
    {
        SetupActiveConnection(DateTime.UtcNow.AddHours(1));
        SeedCatalogProduct();
        SeedSeller();
        _context.SkippedEtsyOrders.AddRange(
            new SkippedEtsyOrder { SellerId = "u1", ShopId = "shop-1", ReceiptId = 8000, TransactionId = 500 }, // Etsy'de kargolanmış
            new SkippedEtsyOrder { SellerId = "u1", ShopId = "shop-2", ReceiptId = 7000, TransactionId = 400 }, // başka mağaza
            new SkippedEtsyOrder { SellerId = "u1", ShopId = "shop-1", ReceiptId = 9000, TransactionId = 601 });
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();
        _apiClientMock
            .Setup(c => c.GetCanceledReceiptsAsync("shop-1", It.IsAny<EtsyCredentials>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<EtsyReceipt>());
        _apiClientMock
            .Setup(c => c.GetUnshippedPaidReceiptsAsync("shop-1", It.IsAny<EtsyCredentials>(), It.IsAny<DateTimeOffset>(), It.IsAny<DateTimeOffset?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<EtsyReceipt> { ReceiptWith(601, 602) });
        SetupCreateOrder().ThrowsAsync(new InsufficientCreditsException("Krediniz yetersiz!"));

        await _service.SyncRecentOrdersAsync("u1");

        (await _context.SkippedEtsyOrders.Select(s => s.TransactionId).ToListAsync()).Should().BeEquivalentTo(new long[] { 400, 601, 602 });
    }

    [Theory]
    [InlineData("Canceled", true, false)]
    [InlineData("Fully Refunded", true, false)]
    [InlineData("Completed", true, true)]
    [InlineData("Paid", true, true)]
    public async Task ProcessEtsyOrderSync_ReceiptNoLongerOpen_CreatesNothingAndForgetsWaitingOrder(string status, bool isPaid, bool isShipped)
    {
        SeedCatalogProduct();
        SeedSeller();
        await SeedWaitingOrderAsync(receiptId: 9000, transactionId: 601);
        var receipt = ReceiptWith(601);
        (receipt.Status, receipt.IsPaid, receipt.IsShipped) = (status, isPaid, isShipped);
        SetupReceipt(receipt);

        var result = await _service.ProcessEtsyOrderSyncAsync("u1", "shop-1", "9000");

        result.Created.Should().Be(0);
        result.Failed.Should().Be(0);
        _productServiceMock.VerifyNoOtherCalls();
        _context.SkippedEtsyOrders.Should().BeEmpty();
    }

    [Theory]
    [InlineData("Paid")]
    [InlineData("Partially Refunded")]
    public async Task ProcessEtsyOrderSync_OpenReceipt_CreatesTheOrder(string status)
    {
        SeedCatalogProduct();
        SeedSeller();
        var receipt = ReceiptWith(601);
        (receipt.Status, receipt.IsPaid, receipt.IsShipped) = (status, true, false);
        SetupReceipt(receipt);

        (await _service.ProcessEtsyOrderSyncAsync("u1", "shop-1", "9000")).Created.Should().Be(1);
    }

    [Fact]
    public async Task ProcessEtsyOrderSync_PaymentNotCompleted_IsRetriedLater()
    {
        SeedCatalogProduct();
        SeedSeller();
        var receipt = ReceiptWith(601);
        (receipt.Status, receipt.IsPaid) = ("Payment Processing", false);
        SetupReceipt(receipt);

        var result = await _service.ProcessEtsyOrderSyncAsync("u1", "shop-1", "9000");

        result.Failed.Should().Be(1);
        _productServiceMock.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task CancellationArrivingWhileTheOrderIsBeingCreated_WaitsForIt()
    {
        SeedCatalogProduct();
        SeedSeller();
        SetupReceipt(ReceiptWith(601));
        var creating = new TaskCompletionSource<ProductResponseDto>();
        SetupCreateOrder().Returns(creating.Task);

        var payment = _service.ProcessEtsyOrderSyncAsync("u1", "shop-1", "9000");
        var cancellation = _service.ProcessEtsyOrderCancellationAsync("u1", "shop-1", "9000");
        await Task.Delay(50);
        cancellation.IsCompleted.Should().BeFalse();

        SeedOrder("o1", etsyReceiptId: 9000);
        creating.SetResult(new ProductResponseDto());
        await payment;
        await cancellation;

        _orderWorkflowMock.Verify(s => s.ApplyExternalCancellationAsync("u1", "o1", It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public async Task ProcessEtsyOrderSync_TransactionsWithoutId_AreReportedInsteadOfMerged()
    {
        SeedCatalogProduct();
        SeedSeller();
        SetupReceipt(ReceiptWith(0, 0, 601));

        var result = await _service.ProcessEtsyOrderSyncAsync("u1", "shop-1", "9000");

        result.Created.Should().Be(1);
        result.Failed.Should().Be(2);
    }

    private async Task SeedWaitingOrderAsync(long receiptId, long transactionId)
    {
        _context.SkippedEtsyOrders.Add(new SkippedEtsyOrder { SellerId = "u1", ShopId = "shop-1", ReceiptId = receiptId, TransactionId = transactionId });
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();
    }

    /// <summary>Taramada yeni sipariş veya iptal bulunmayan mağaza.</summary>
    private void SetupEmptyScan()
    {
        SetupActiveConnection(DateTime.UtcNow.AddHours(1));
        _apiClientMock
            .Setup(c => c.GetCanceledReceiptsAsync("shop-1", It.IsAny<EtsyCredentials>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<EtsyReceipt>());
        _apiClientMock
            .Setup(c => c.GetUnshippedPaidReceiptsAsync("shop-1", It.IsAny<EtsyCredentials>(), It.IsAny<DateTimeOffset>(), It.IsAny<DateTimeOffset?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<EtsyReceipt>());
    }

    [Fact]
    public async Task SyncRecentOrders_WaitingOrderOutsideTheScan_IsTriedAgainAndKeptWhileCreditsAreMissing()
    {
        SetupEmptyScan();
        SeedCatalogProduct();
        SeedSeller();
        await SeedWaitingOrderAsync(receiptId: 9000, transactionId: 601);
        SetupReceipt(ReceiptWith(601));
        SetupCreateOrder().ThrowsAsync(new InsufficientCreditsException("Krediniz yetersiz!"));

        (await _service.SyncRecentOrdersAsync("u1")).SkippedInsufficientCredits.Should().Be(1);
        (await _service.CountOrdersWaitingForCreditsAsync("u1")).Should().Be(1);

        SetupCreateOrder().ReturnsAsync(new ProductResponseDto());
        (await _service.SyncRecentOrdersAsync("u1")).Created.Should().Be(1);
        (await _service.CountOrdersWaitingForCreditsAsync("u1")).Should().Be(0);
    }

    [Fact]
    public async Task SyncRecentOrders_WaitingOrderCannotBeChecked_IsKept()
    {
        SetupEmptyScan();
        SeedSeller();
        await SeedWaitingOrderAsync(receiptId: 9000, transactionId: 601);
        _apiClientMock
            .Setup(c => c.GetReceiptAsync("shop-1", "9000", It.IsAny<EtsyCredentials>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("503"));

        var result = await _service.SyncRecentOrdersAsync("u1");

        result.Failed.Should().Be(1);
        (await _service.CountOrdersWaitingForCreditsAsync("u1")).Should().Be(1);
    }

    [Fact]
    public async Task ImportOlderOrders_WithoutCredits_LeavesTheOrdersWaiting()
    {
        SetupEmptyScan();
        SeedCatalogProduct();
        SeedSeller();
        (await _connectionRepositoryMock.Object.GetAsync("u1", "shop-1"))!.ConnectedAt = DateTime.UtcNow;
        _apiClientMock
            .Setup(c => c.GetUnshippedPaidReceiptsAsync("shop-1", It.IsAny<EtsyCredentials>(), It.IsAny<DateTimeOffset>(), It.IsNotNull<DateTimeOffset?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<EtsyReceipt> { ReceiptWith(601) });
        SetupCreateOrder().ThrowsAsync(new InsufficientCreditsException("Krediniz yetersiz!"));

        await _service.ImportOlderOrdersAsync("u1");

        (await _service.CountOrdersWaitingForCreditsAsync("u1")).Should().Be(1);
    }

    [Fact]
    public async Task SyncRecentOrders_OrderCancelledDuringTheScan_IsCancelledInTheSameSync()
    {
        SetupEmptyScan();
        SeedCatalogProduct();
        SeedSeller();
        _apiClientMock
            .Setup(c => c.GetUnshippedPaidReceiptsAsync("shop-1", It.IsAny<EtsyCredentials>(), It.IsAny<DateTimeOffset>(), It.IsAny<DateTimeOffset?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<EtsyReceipt> { ReceiptWith(601) });
        SetupCreateOrder().ReturnsAsync(() =>
        {
            SeedOrder("o1", etsyReceiptId: 9000);
            return new ProductResponseDto();
        });
        _apiClientMock
            .SetupSequence(c => c.GetCanceledReceiptsAsync("shop-1", It.IsAny<EtsyCredentials>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<EtsyReceipt>())
            .ReturnsAsync(new List<EtsyReceipt> { ReceiptWith(601) });

        await _service.SyncRecentOrdersAsync("u1");

        _orderWorkflowMock.Verify(s => s.ApplyExternalCancellationAsync("u1", "o1", It.IsAny<string>()), Times.Once);
    }

    /// <summary>shop-1 çalışır, shop-2'nin izni geçici olarak yenilenemez.</summary>
    private void SetupSecondShopUnavailable()
    {
        var first = Connection(DateTime.UtcNow.AddHours(1));
        var second = Connection(DateTime.UtcNow.AddMinutes(-1));
        second.EtsyShopId = "shop-2";
        _connectionRepositoryMock.Setup(r => r.GetActiveForUserAsync("u1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<EtsyConnection> { first, second });
        _connectionRepositoryMock.Setup(r => r.GetAsync("u1", "shop-2", It.IsAny<CancellationToken>())).ReturnsAsync(second);
        _apiClientMock
            .Setup(c => c.RefreshTokenAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new System.Net.Http.HttpRequestException("503"));
    }

    [Fact]
    public async Task SyncRecentOrders_OneShopUnavailable_ReportsTheOtherShopsOrders()
    {
        SetupEmptyScan();
        SeedCatalogProduct();
        SeedSeller();
        SetupSecondShopUnavailable();
        _apiClientMock
            .Setup(c => c.GetUnshippedPaidReceiptsAsync("shop-1", It.IsAny<EtsyCredentials>(), It.IsAny<DateTimeOffset>(), It.IsAny<DateTimeOffset?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<EtsyReceipt> { ReceiptWith(601) });

        var result = await _service.SyncRecentOrdersAsync("u1");

        result.Created.Should().Be(1);
        result.FailedShops.Should().Be(1);
    }

    [Fact]
    public async Task FetchAndImportListings_OneShopUnavailable_ReportsTheOtherShopsProducts()
    {
        SetupSingleListingSync(sku: "SKU-A", imageUrl: "https://img/1.jpg");
        SetupSecondShopUnavailable();

        var result = await _service.FetchAndImportEtsyListingsAsync("u1");

        result.Should().Be(new EtsyListingSyncResult(Count: 1, FailedShops: 1));
        _context.CatalogProducts.Should().ContainSingle();
    }

    private void SeedSeller()
    {
        if (_context.Users.Any(u => u.Id == "u1")) return;
        _context.Users.Add(new User { Id = "u1", Username = "seller", Email = "s@x", Role = Roles.Seller });
        _context.SaveChanges();
    }

    private static EtsyReceipt ReceiptWith(params long[] transactionIds) => new()
    {
        ReceiptId = 9000,
        Name = "Müşteri",
        Transactions = transactionIds.Select(id => new EtsyTransaction { TransactionId = id, ListingId = 111, Quantity = 1 }).ToList()
    };

    private Moq.Language.Flow.ISetup<IProductService, Task<ProductResponseDto>> SetupCreateOrder(long? transactionId = null)
        => _productServiceMock.Setup(s => s.CreateOrderAsync("u1", It.IsAny<string>(),
            It.Is<CreateProductDto>(d => transactionId == null || d.EtsyTransactionId == transactionId), It.IsAny<CancellationToken>()));

    [Fact]
    public async Task ProcessEtsyOrderSync_UsesSkuAsOrderCode_AndOmitsListingTitle()
    {
        SeedCatalogProduct();
        SetupReceipt(new EtsyReceipt
        {
            ReceiptId = 9000,
            Name = "Müşteri",
            Transactions = new List<EtsyTransaction>
            {
                new() { TransactionId = 501, ListingId = 111, Quantity = 1, Sku = "NECKLACE-01", Title = "Uzun Etsy başlığı..." },
            }
        });

        await _service.ProcessEtsyOrderSyncAsync("u1", "shop-1", "9000");

        _productServiceMock.Verify(s => s.CreateOrderAsync(
            "u1", It.IsAny<string>(),
            It.Is<CreateProductDto>(d => d.Code == "NECKLACE-01" && d.Text == null),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ProcessEtsyOrderSync_NoSku_FallsBackToCatalogProductCode()
    {
        SeedCatalogProduct(productCode: "etsy-111");
        SetupReceipt(new EtsyReceipt
        {
            ReceiptId = 9000,
            Name = "Müşteri",
            Transactions = new List<EtsyTransaction>
            {
                new() { TransactionId = 501, ListingId = 111, Quantity = 1, Sku = null, Title = "Başlık" },
            }
        });

        await _service.ProcessEtsyOrderSyncAsync("u1", "shop-1", "9000");

        _productServiceMock.Verify(s => s.CreateOrderAsync(
            "u1", It.IsAny<string>(),
            It.Is<CreateProductDto>(d => d.Code == "etsy-111"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ProcessEtsyOrderSync_StoresCustomerInfoOnFields_NotInExtras()
    {
        SeedCatalogProduct();
        SetupReceipt(new EtsyReceipt
        {
            ReceiptId = 9000,
            Name = "Ada Lovelace",
            FirstLine = "1 Main St",
            SecondLine = "",
            City = "London",
            Zip = "E1",
            CountryIso = "GB",
            Transactions = new List<EtsyTransaction>
            {
                new()
                {
                    TransactionId = 501, ListingId = 111, Quantity = 1, Title = "Ürün",
                    Personalization = "Ada yazsın"
                },
            }
        });

        await _service.ProcessEtsyOrderSyncAsync("u1", "shop-1", "9000");

        _productServiceMock.Verify(s => s.CreateOrderAsync(
            "u1", It.IsAny<string>(),
            It.Is<CreateProductDto>(d =>
                d.CustomerName == "Ada Lovelace" &&
                d.ShippingAddress!.Contains("1 Main St") &&
                d.ShippingAddress.Contains("London") &&
                !d.ShippingAddress.Contains(", ,") &&           // boş satır artefaktı yok
                d.Extras!.ContainsKey("Kişiselleştirme") &&     // üretim bilgisi extras'ta kalır
                !d.Extras.ContainsKey("Müşteri Adı") &&         // PII extras'ta DEĞİL
                !d.Extras.ContainsKey("Adres") &&
                !d.Extras.ContainsKey("Etsy Sipariş No")),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ProcessEtsyOrderSync_ExistingTransaction_IsSkipped()
    {
        SeedCatalogProduct();
        _context.Products.Add(new Product
        {
            Id = "existing",
            Code = "SKU-1",
            SellerId = "u1",
            ManufacturerId = "m1",
            Status = "awaiting",
            EtsyReceiptId = 9000,
            EtsyTransactionId = 501,
            CreatedAt = DateTime.UtcNow
        });
        _context.SaveChanges();

        SetupReceipt(new EtsyReceipt
        {
            ReceiptId = 9000,
            Name = "Müşteri",
            Transactions = new List<EtsyTransaction>
            {
                new() { TransactionId = 501, ListingId = 111, Quantity = 1, Title = "Ürün" },
            }
        });

        await _service.ProcessEtsyOrderSyncAsync("u1", "shop-1", "9000");

        _productServiceMock.Verify(s => s.CreateOrderAsync(
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CreateProductDto>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task ProcessEtsyOrderSync_ConcurrentSyncCreatedOrder_SkipsItAndContinues()
    {
        // İki eşitleme aynı anda çalışır: ön kontrol "yok" der, ama kayıt anında diğeri kazanmıştır.
        SeedCatalogProduct();
        SetupReceipt(new EtsyReceipt
        {
            ReceiptId = 9000,
            Name = "Müşteri",
            Transactions = new List<EtsyTransaction>
            {
                new() { TransactionId = 501, ListingId = 111, Quantity = 1, Title = "Ürün" },
                new() { TransactionId = 502, ListingId = 111, Quantity = 1, Title = "Ürün" },
            }
        });
        _productServiceMock
            .Setup(s => s.CreateOrderAsync("u1", It.IsAny<string>(),
                It.Is<CreateProductDto>(d => d.EtsyTransactionId == 501), It.IsAny<CancellationToken>()))
            .Returns(async () =>
            {
                _context.Products.Add(EtsyOrder("winner", 501));
                await _context.SaveChangesAsync();
                throw new DbUpdateException("duplicate key");
            });

        var result = await _service.ProcessEtsyOrderSyncAsync("u1", "shop-1", "9000");

        result.Created.Should().Be(1);
        result.SkippedInsufficientCredits.Should().Be(0);
    }

    [Fact]
    public async Task ProcessEtsyOrderSync_UnrelatedDatabaseError_IsNotSwallowed()
    {
        SeedCatalogProduct();
        SetupReceipt(new EtsyReceipt
        {
            ReceiptId = 9000,
            Name = "Müşteri",
            Transactions = new List<EtsyTransaction>
            {
                new() { TransactionId = 501, ListingId = 111, Quantity = 1, Title = "Ürün" },
            }
        });
        _productServiceMock
            .Setup(s => s.CreateOrderAsync("u1", It.IsAny<string>(), It.IsAny<CreateProductDto>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DbUpdateException("disk full"));

        var act = () => _service.ProcessEtsyOrderSyncAsync("u1", "shop-1", "9000");

        await act.Should().ThrowAsync<DbUpdateException>();
    }

    [Fact]
    public async Task Database_RejectsSecondOrderForSameEtsyTransaction_ButAllowsManualOrders()
    {
        _context.Products.AddRange(EtsyOrder("a", 501), EtsyOrder("manual-1", null), EtsyOrder("manual-2", null));
        await _context.SaveChangesAsync();
        _context.Products.Add(EtsyOrder("b", 501));

        var act = () => _context.SaveChangesAsync();

        await act.Should().ThrowAsync<DbUpdateException>();
    }

    private static Product EtsyOrder(string id, long? transactionId) => new()
    {
        Id = id,
        Code = "SKU-1",
        SellerId = "u1",
        ManufacturerId = "m1",
        Status = "awaiting",
        EtsyTransactionId = transactionId,
        CreatedAt = DateTime.UtcNow
    };

    [Theory]
    [InlineData("connect")]
    [InlineData("callback")]
    [InlineData("listings")]
    [InlineData("orders")]
    public async Task FreePlan_CannotUseEtsy(string operation)
    {
        SetPlan(SubscriptionPlan.Free);

        Func<Task> act = operation switch
        {
            "connect" => () => _service.GenerateOAuthUrlAsync("u1", "key", "https://cb", "https://fe"),
            "callback" => () => _service.ExchangeCodeForTokensAsync("u1", "key", "secret", "code", "verifier", "https://cb"),
            "listings" => () => _service.FetchAndImportEtsyListingsAsync("u1"),
            _ => () => _service.SyncRecentOrdersAsync("u1"),
        };

        (await act.Should().ThrowAsync<BusinessRuleException>()).WithMessage("*Pro*");
        _apiClientMock.VerifyNoOtherCalls();
        _oauthServiceMock.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ProcessEtsyOrderCancellation_NoMatchingOrders_DoesNothing()
    {
        SeedOrder("o1", etsyReceiptId: 111);

        await _service.ProcessEtsyOrderCancellationAsync("u1", "shop-1", "999");

        _orderWorkflowMock.Verify(
            s => s.ApplyExternalCancellationAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()),
            Times.Never);
    }

    [Fact]
    public async Task FetchAndImportListings_UsesSingleBatch_ForSkuAndImage_NoNPlusOne()
    {
        var connection = Connection(DateTime.UtcNow.AddHours(1));
        _connectionRepositoryMock
            .Setup(r => r.GetActiveForUserAsync("u1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<EtsyConnection> { connection });
        _connectionRepositoryMock
            .Setup(r => r.GetAsync("u1", "shop-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(connection);

        // active → yalnızca ID'ler (title dahil ama görsel/envanter YOK)
        _apiClientMock
            .Setup(c => c.GetActiveListingsAsync("shop-1", It.IsAny<EtsyCredentials>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new EtsyListingsContainer
            {
                Results = new List<EtsyListingResult>
                {
                    new() { ListingId = 111, Title = "A" },
                    new() { ListingId = 222, Title = "B" },
                }
            });

        // batch → görsel gömülü (Inventory artık ayrı endpoint'ten çekilir)
        _apiClientMock
            .Setup(c => c.GetListingsBatchAsync(It.IsAny<IEnumerable<long>>(), It.IsAny<EtsyCredentials>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new EtsyListingsContainer
            {
                Results = new List<EtsyListingResult>
                {
                    new()
                    {
                        ListingId = 111, Title = "A",
                        Images = new() { new EtsyListingImageResult { Url570xN = "https://img/1.jpg" } }
                    },
                    new()
                    {
                        ListingId = 222, Title = "B",
                        Images = new() { new EtsyListingImageResult { Url570xN = "https://img/2.jpg" } }
                    },
                }
            });

        // inventory batch → SKU bilgisi ayrı endpoint'ten
        _apiClientMock
            .Setup(c => c.GetListingsInventoryBatchAsync(It.IsAny<IEnumerable<long>>(), It.IsAny<EtsyCredentials>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new EtsyBatchInventoryContainer
            {
                Results = new List<EtsyBatchInventoryResult>
                {
                    new() { ListingId = 111, Products = new() { new EtsyInventoryProduct { Sku = "SKU-A" } } },
                    new() { ListingId = 222, Products = new() { new EtsyInventoryProduct { Sku = "SKU-B" } } },
                }
            });

        var result = await _service.FetchAndImportEtsyListingsAsync("u1");

        result.Count.Should().Be(2);

        // Tüm listing'ler için TEK batch çağrısı (100'lük tek chunk) — N+1 yok
        _apiClientMock.Verify(
            c => c.GetListingsBatchAsync(It.IsAny<IEnumerable<long>>(), It.IsAny<EtsyCredentials>(), It.IsAny<CancellationToken>()),
            Times.Once);

        // Inventory de ayrı batch çağrısıyla çekildi
        _apiClientMock.Verify(
            c => c.GetListingsInventoryBatchAsync(It.IsAny<IEnumerable<long>>(), It.IsAny<EtsyCredentials>(), It.IsAny<CancellationToken>()),
            Times.Once);

        // SKU'lar batch envanterinden geldi; görseller base64 indirilmek yerine CDN URL olarak saklandı

        var products = _context.CatalogProducts.Where(p => p.SellerId == "u1").ToList();
        products.Select(p => p.ProductCode).Should().BeEquivalentTo(new[] { "SKU-A", "SKU-B" });
        products.Should().Contain(p => p.ProductCode == "SKU-A" && p.Image == "https://img/1.jpg");
        products.Should().Contain(p => p.ProductCode == "SKU-B" && p.Image == "https://img/2.jpg");
    }

    [Fact]
    public async Task ImportListings_ImageChanged_ExistingOrderKeepsThePreviousImage()
    {
        const string previous = "https://i.etsystatic.com/old.jpg";
        SeedCatalogProduct("p1", "RING", "111");
        SeedOrder("o1", etsyReceiptId: 1);
        await _context.CatalogProducts.ExecuteUpdateAsync(s => s.SetProperty(p => p.Image, previous));
        await _context.Products.ExecuteUpdateAsync(s => s.SetProperty(p => p.CatalogProductId, "p1").SetProperty(p => p.Image, (string?)null));
        _context.ChangeTracker.Clear();
        SetupSingleListingSync("RING", "https://i.etsystatic.com/new.jpg");

        await _service.FetchAndImportEtsyListingsAsync("u1");

        (await _context.CatalogProducts.AsNoTracking().SingleAsync()).Image.Should().EndWith("new.jpg");
        (await _context.Products.AsNoTracking().SingleAsync()).Image.Should().Be(previous);
    }

    private void SetupSingleListingSync(string sku, string imageUrl)
    {
        var connection = Connection(DateTime.UtcNow.AddHours(1));
        _connectionRepositoryMock
            .Setup(r => r.GetActiveForUserAsync("u1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<EtsyConnection> { connection });
        _connectionRepositoryMock
            .Setup(r => r.GetAsync("u1", "shop-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(connection);
        _apiClientMock
            .Setup(c => c.GetActiveListingsAsync("shop-1", It.IsAny<EtsyCredentials>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new EtsyListingsContainer { Results = new List<EtsyListingResult> { new() { ListingId = 111, Title = "A" } } });
        _apiClientMock
            .Setup(c => c.GetListingsBatchAsync(It.IsAny<IEnumerable<long>>(), It.IsAny<EtsyCredentials>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new EtsyListingsContainer
            {
                Results = new List<EtsyListingResult>
                {
                    new()
                    {
                        ListingId = 111, Title = "A",
                        Images = new() { new EtsyListingImageResult { Url570xN = imageUrl } }
                    }
                }
            });
        _apiClientMock
            .Setup(c => c.GetListingsInventoryBatchAsync(It.IsAny<IEnumerable<long>>(), It.IsAny<EtsyCredentials>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new EtsyBatchInventoryContainer
            {
                Results = new List<EtsyBatchInventoryResult>
                {
                    new() { ListingId = 111, Products = new() { new EtsyInventoryProduct { Sku = sku } } }
                }
            });
    }

    private void SeedCatalogWithImage(string image)
    {
        _context.CatalogProducts.Add(new CatalogProduct
        {
            Id = "cat-1",
            SellerId = "u1",
            ProductCode = "SKU-A",
            Image = image,
            CreatedAt = DateTime.UtcNow.ToString("o"),
            Extras = new Dictionary<string, ExtraValue>
            {
                { "etsy_listing_id", new ExtraValue { Name = "Etsy Listing ID", Type = "text", Value = "111" } }
            }
        });
        _context.SaveChanges();
    }

    [Fact]
    public async Task FetchAndImportListings_ExistingProduct_StoresCurrentUrl_NoDownload()
    {
        // Artık görsel indirilmez: mevcut ürünün görseli her senkronda güncel CDN URL'sine yenilenir.
        SeedCatalogWithImage("data:image/jpeg;base64,OLD");
        SetupSingleListingSync(sku: "SKU-A", imageUrl: "https://img/1.jpg");

        await _service.FetchAndImportEtsyListingsAsync("u1");

        _context.CatalogProducts.Single(p => p.ProductCode == "SKU-A").Image.Should().Be("https://img/1.jpg");
    }

    [Fact]
    public async Task FetchAndImportListings_MissingImage_StoresUrl_NoDownload()
    {
        // Görsel yoksa da indirmek yerine doğrudan CDN URL'si saklanır.
        SeedCatalogWithImage(string.Empty);
        SetupSingleListingSync(sku: "SKU-A", imageUrl: "https://img/1.jpg");

        await _service.FetchAndImportEtsyListingsAsync("u1");

        _context.CatalogProducts.Single(p => p.ProductCode == "SKU-A").Image.Should().Be("https://img/1.jpg");
    }

    [Theory]
    [InlineData("own", "other")]
    [InlineData("other", "own")]
    public async Task SyncCatalog_SkuBelongsToAnotherProduct_KeepsOldCodeAndStillSyncs(string first, string second)
    {
        foreach (var id in new[] { first, second })
        {
            if (id == "own") SeedCatalogProduct("own", "etsy-111", etsyListingId: "111");
            else SeedCatalogProduct("other", "SKU-A", etsyListingId: "222");
        }
        SetupSingleListingSync(sku: "SKU-A", imageUrl: "https://img/1.jpg");

        await _service.SyncCatalogAsync("u1");

        _context.ChangeTracker.Clear();
        var own = _context.CatalogProducts.Single(p => p.Id == "own");
        own.ProductCode.Should().Be("etsy-111");
        own.Text.Should().Be("A");
        _context.CatalogProducts.Single(p => p.Id == "other").Text.Should().NotBe("A");
    }

    [Fact]
    public async Task SyncCatalog_TwoShopsWithSameSku_DoesNotFail()
    {
        SetupSingleListingSync(sku: "SKU-A", imageUrl: "https://img/1.jpg");
        var first = Connection(DateTime.UtcNow.AddHours(1));
        var second = Connection(DateTime.UtcNow.AddHours(1));
        second.EtsyShopId = "shop-2";
        _connectionRepositoryMock.Setup(r => r.GetActiveForUserAsync("u1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<EtsyConnection> { first, second });
        _connectionRepositoryMock.Setup(r => r.GetAsync("u1", "shop-2", It.IsAny<CancellationToken>())).ReturnsAsync(second);
        _apiClientMock
            .Setup(c => c.GetActiveListingsAsync("shop-2", It.IsAny<EtsyCredentials>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new EtsyListingsContainer { Results = new List<EtsyListingResult> { new() { ListingId = 111, Title = "A" } } });

        await _service.SyncCatalogAsync("u1");

        _context.CatalogProducts.Should().ContainSingle();
    }

    [Theory]
    [InlineData("SKU-BLUE", "red")]   // katalog yalnız ilk varyantın SKU'sunu tutar
    [InlineData("SKU-RED", "red")]
    [InlineData("SKU-GREEN", "green")] // varyant için elle açılmış ürün önce gelir
    [InlineData("SKU-OTHER", "red")]  // SKU başka bir listing'in ürününe ait
    public async Task ProcessEtsyOrderSync_VariantSku_FindsProductOfItsListing(string sku, string expectedProductId)
    {
        SeedCatalogProduct("other", "SKU-OTHER", etsyListingId: "222");
        SeedCatalogProduct("red", "SKU-RED", etsyListingId: "111");
        SeedCatalogProduct("green", "SKU-GREEN", etsyListingId: null);
        foreach (var product in _context.CatalogProducts) product.ManufacturerId = "m1";
        await _context.SaveChangesAsync();
        SetupReceipt(new EtsyReceipt
        {
            ReceiptId = 9000,
            Transactions = new List<EtsyTransaction> { new() { TransactionId = 501, ListingId = 111, Quantity = 1, Sku = sku } }
        });

        var result = await _service.ProcessEtsyOrderSyncAsync("u1", "shop-1", "9000");

        result.Created.Should().Be(1);
        _productServiceMock.Verify(s => s.CreateOrderAsync(
            "u1", It.IsAny<string>(),
            It.Is<CreateProductDto>(d => d.CatalogProductId == expectedProductId && d.Code == sku),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    private async Task DeleteEtsyProductAsync()
    {
        _context.Users.Add(new User { Id = "u1", Username = "u1", Email = "u1@example.com" });
        await _context.SaveChangesAsync();
        SetupSingleListingSync(sku: "SKU-A", imageUrl: "https://img/1.jpg");
        await _service.SyncCatalogAsync("u1");
        await new PostgresCatalogRepository(_context).DeleteAsync(_context.CatalogProducts.Single().Id);
    }

    [Fact]
    public async Task SyncCatalog_DeletedProduct_DoesNotComeBack()
    {
        await DeleteEtsyProductAsync();

        (await _service.SyncCatalogAsync("u1")).Should().BeFalse();

        _context.CatalogProducts.Should().BeEmpty();
    }

    [Fact]
    public async Task SyncCatalog_OtherListingWithDeletedSku_IsImported()
    {
        await DeleteEtsyProductAsync();
        var hidden = _context.HiddenEtsyListings.Single();
        _context.HiddenEtsyListings.Remove(hidden);
        _context.HiddenEtsyListings.Add(new HiddenEtsyListing { SellerId = "u1", ListingId = 999, ProductCode = "SKU-A" });
        await _context.SaveChangesAsync();

        await _service.SyncCatalogAsync("u1");

        // Aynı SKU'lu başka bir ürün silinmiş; satıştaki bu ürün silinmedi.
        _context.CatalogProducts.Should().ContainSingle();
    }

    [Fact]
    public async Task ManualSync_RestoresDeletedProduct_AndAutomaticSyncKeepsIt()
    {
        await DeleteEtsyProductAsync();

        await _service.FetchAndImportEtsyListingsAsync("u1");
        await _service.SyncCatalogAsync("u1");

        _context.CatalogProducts.Should().ContainSingle();
        _context.HiddenEtsyListings.Should().BeEmpty();
    }

    [Fact]
    public async Task DeleteProduct_NotFromEtsy_WritesNoHiddenRecord()
    {
        SeedCatalogProduct("own", "MY-SKU", etsyListingId: null);

        await new PostgresCatalogRepository(_context).DeleteAsync("own");

        _context.HiddenEtsyListings.Should().BeEmpty();
    }

    private void SeedCatalogProduct(string id, string productCode, string? etsyListingId)
    {
        var product = new CatalogProduct
        {
            Id = id,
            SellerId = "u1",
            ProductCode = productCode,
            Image = string.Empty,
            CreatedAt = DateTime.UtcNow.ToString("o"),
        };

        if (etsyListingId != null)
        {
            product.Extras = new Dictionary<string, ExtraValue>
            {
                { "etsy_listing_id", new ExtraValue { Name = "Etsy Listing ID", Type = "text", Value = etsyListingId } }
            };
        }

        _context.CatalogProducts.Add(product);
        _context.SaveChanges();
    }

    [Fact]
    public async Task FetchAndImportListings_MatchesExistingByEtsyFallbackCode_WithoutExtras()
    {
        // Etiket (extras) taşımayan eski kayıt "etsy-{listingId}" kodundan bulunmalı;
        // yeni ürün oluşturulmamalı, kod SKU'ya güncellenmeli.
        SeedCatalogProduct("cat-1", productCode: "etsy-111", etsyListingId: null);
        SetupSingleListingSync(sku: "SKU-A", imageUrl: "https://img/1.jpg");

        await _service.FetchAndImportEtsyListingsAsync("u1");

        var products = _context.CatalogProducts.Where(p => p.SellerId == "u1").ToList();
        products.Should().HaveCount(1, "mevcut kayıt eşleşmeli, yenisi oluşturulmamalı");
        products[0].Id.Should().Be("cat-1");
        products[0].ProductCode.Should().Be("SKU-A");
    }

    [Fact]
    public async Task FetchAndImportListings_MatchesExistingBySku_WithoutExtras()
    {
        // Etiketsiz kayıt SKU (ProductCode) üzerinden de bulunmalı.
        SeedCatalogProduct("cat-1", productCode: "SKU-A", etsyListingId: null);
        SetupSingleListingSync(sku: "SKU-A", imageUrl: "https://img/1.jpg");

        await _service.FetchAndImportEtsyListingsAsync("u1");

        var products = _context.CatalogProducts.Where(p => p.SellerId == "u1").ToList();
        products.Should().HaveCount(1);
        products[0].Id.Should().Be("cat-1");
        products[0].Image.Should().Be("https://img/1.jpg");
    }

    [Fact]
    public async Task GetConnectionsAsync_DelegatesToRepository()
    {
        var expected = new List<EtsyConnection> { Connection(DateTime.UtcNow.AddHours(1)) };
        _connectionRepositoryMock
            .Setup(r => r.GetAllForUserAsync("u1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(expected);

        var result = await _service.GetConnectionsAsync("u1");

        result.Should().BeSameAs(expected);
    }

    private EtsyConnection SetupActiveConnection(DateTime expiresAt)
    {
        var connection = Connection(expiresAt);
        _connectionRepositoryMock
            .Setup(r => r.GetActiveForUserAsync("u1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<EtsyConnection> { connection });
        _connectionRepositoryMock
            .Setup(r => r.GetAsync("u1", "shop-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(connection);
        return connection;
    }

    [Fact]
    public async Task OrderSync_TakesOrdersAfterConnection_AndOlderOnesOnlyThroughSeparateImport()
    {
        var connection = SetupActiveConnection(DateTime.UtcNow.AddHours(1));
        connection.ConnectedAt = DateTime.UtcNow.AddDays(-3);
        var connectedAt = new DateTimeOffset(connection.ConnectedAt);
        SeedCatalogProduct("cat-1", productCode: "SKU-A", etsyListingId: null);
        _context.CatalogProducts.Single().ManufacturerId = "m1";
        SeedOrder("known", etsyReceiptId: 1);
        _context.Products.Single().EtsyTransactionId = 10;
        _context.SaveChanges();
        _apiClientMock
            .Setup(c => c.GetCanceledReceiptsAsync("shop-1", It.IsAny<EtsyCredentials>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<EtsyReceipt>());
        _apiClientMock
            .Setup(c => c.GetUnshippedPaidReceiptsAsync("shop-1", It.IsAny<EtsyCredentials>(), connectedAt, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<EtsyReceipt>());
        _apiClientMock
            .Setup(c => c.GetUnshippedPaidReceiptsAsync("shop-1", It.IsAny<EtsyCredentials>(), It.Is<DateTimeOffset>(d => d < connectedAt), connectedAt, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<EtsyReceipt>
            {
                new() { ReceiptId = 1, Transactions = new() { new EtsyTransaction { TransactionId = 10, Sku = "SKU-A" } } },
                new() { ReceiptId = 2, Transactions = new() { new EtsyTransaction { TransactionId = 11, Sku = "SKU-A" }, new EtsyTransaction { TransactionId = 12, Sku = "YOK" } } }
            });

        (await _service.SyncRecentOrdersAsync("u1")).Created.Should().Be(0);
        var preview = await _service.PreviewOlderOrdersAsync("u1");
        _productServiceMock.Invocations.Should().BeEmpty("önizleme sipariş oluşturmaz");
        var imported = await _service.ImportOlderOrdersAsync("u1");

        preview.Importable.Should().Be(1);
        preview.Unassigned.Should().Be(1);
        imported.Created.Should().Be(preview.Importable);
    }

    [Fact]
    public async Task OlderOrders_ConnectedLongAgo_DoesNotAskEtsy()
    {
        var connection = SetupActiveConnection(DateTime.UtcNow.AddHours(1));
        connection.ConnectedAt = DateTime.UtcNow.AddDays(-90);

        (await _service.PreviewOlderOrdersAsync("u1")).Importable.Should().Be(0);

        _apiClientMock.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task SyncCatalog_ReportsChangeOnlyWhenSomethingChanged()
    {
        SetupSingleListingSync(sku: "SKU-A", imageUrl: "https://img/1.jpg");

        (await _service.SyncCatalogAsync("u1")).Should().BeTrue();
        _context.ChangeTracker.Clear();
        (await _service.SyncCatalogAsync("u1")).Should().BeFalse();
    }

    [Fact]
    public async Task SyncCatalog_InventoryUnavailable_KeepsProductCodeAndManufacturer()
    {
        SeedCatalogProduct("cat-1", productCode: "SKU-A", etsyListingId: "111");
        _context.CatalogProducts.Single().ManufacturerId = "m1";
        _context.SaveChanges();
        SetupSingleListingSync(sku: "SKU-A", imageUrl: "https://img/1.jpg");
        _apiClientMock
            .Setup(c => c.GetListingsInventoryBatchAsync(It.IsAny<IEnumerable<long>>(), It.IsAny<EtsyCredentials>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((EtsyBatchInventoryContainer?)null);

        await _service.SyncCatalogAsync("u1");

        _context.ChangeTracker.Clear();
        var product = _context.CatalogProducts.Single();
        product.ProductCode.Should().Be("SKU-A");
        product.ManufacturerId.Should().Be("m1");
    }

    [Fact]
    public async Task SyncRecentOrders_TemporaryEtsyOutage_ReportsFailureAndKeepsConnection()
    {
        var connection = SetupActiveConnection(DateTime.UtcNow.AddMinutes(-1));
        _apiClientMock
            .Setup(c => c.RefreshTokenAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new System.Net.Http.HttpRequestException("503"));

        var act = () => _service.SyncRecentOrdersAsync("u1");

        (await act.Should().ThrowAsync<BusinessRuleException>()).WithMessage(Messages.Etsy.OrdersUnavailable);
        connection.IsActive.Should().BeTrue();
    }

    [Fact]
    public async Task SyncRecentOrders_NoActiveConnection_IsReported()
    {
        _connectionRepositoryMock
            .Setup(r => r.GetActiveForUserAsync("u1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<EtsyConnection>());

        var act = () => _service.SyncRecentOrdersAsync("u1");

        (await act.Should().ThrowAsync<BusinessRuleException>()).WithMessage(Messages.Etsy.NoActiveConnection);
    }

    [Fact]
    public async Task SyncRecentOrders_CountsUnassignedOrdersAndAppliesCancellations()
    {
        SetupActiveConnection(DateTime.UtcNow.AddHours(1));
        SeedOrder("o1", etsyReceiptId: 111);
        _apiClientMock
            .Setup(c => c.GetCanceledReceiptsAsync("shop-1", It.IsAny<EtsyCredentials>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<EtsyReceipt> { new() { ReceiptId = 111 } });
        _apiClientMock
            .Setup(c => c.GetUnshippedPaidReceiptsAsync("shop-1", It.IsAny<EtsyCredentials>(), It.IsAny<DateTimeOffset>(), It.IsAny<DateTimeOffset?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<EtsyReceipt>
            {
                new() { ReceiptId = 222, Transactions = new() { new EtsyTransaction { TransactionId = 5, ListingId = 9 } } }
            });
        _orderWorkflowMock
            .Setup(w => w.ApplyExternalCancellationAsync("u1", "o1", It.IsAny<string>()))
            .ReturnsAsync(ExternalCancellationOutcome.Cancelled);

        var result = await _service.SyncRecentOrdersAsync("u1");

        result.Cancelled.Should().Be(1);
        result.SkippedUnassigned.Should().Be(1);
        result.Created.Should().Be(0);
    }

    /// <summary>Tek mağazanın Etsy'deki güncel ürünleri: numara, başlık, SKU.</summary>
    private void SetupListings(params (long Id, string Title, string Sku)[] listings)
    {
        SetupActiveConnection(DateTime.UtcNow.AddHours(1));
        var results = listings.Select(l => new EtsyListingResult
        {
            ListingId = l.Id,
            Title = l.Title,
            Images = new() { new EtsyListingImageResult { Url570xN = $"https://img/{l.Id}.jpg" } }
        }).ToList();
        _apiClientMock
            .Setup(c => c.GetActiveListingsAsync("shop-1", It.IsAny<EtsyCredentials>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new EtsyListingsContainer { Results = results });
        _apiClientMock
            .Setup(c => c.GetListingsBatchAsync(It.IsAny<IEnumerable<long>>(), It.IsAny<EtsyCredentials>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new EtsyListingsContainer { Results = results });
        _apiClientMock
            .Setup(c => c.GetListingsInventoryBatchAsync(It.IsAny<IEnumerable<long>>(), It.IsAny<EtsyCredentials>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new EtsyBatchInventoryContainer
            {
                Results = listings.Select(l => new EtsyBatchInventoryResult
                {
                    ListingId = l.Id,
                    Products = new() { new EtsyInventoryProduct { Sku = l.Sku } }
                }).ToList()
            });
    }

    [Fact]
    public async Task SyncCatalog_TwoActiveListingsWithSameSku_KeepsBothProducts()
    {
        SetupListings((701, "Kolye A", "AYNI"), (702, "Kolye B", "AYNI"));

        await _service.SyncCatalogAsync("u1");
        _context.ChangeTracker.Clear();
        (await _service.SyncCatalogAsync("u1")).Should().BeFalse("ikinci tur ürünleri birbirine karıştırmamalı");

        _context.CatalogProducts.Select(p => new { p.ProductCode, p.Text, p.Image }).Should().BeEquivalentTo(new[]
        {
            new { ProductCode = "AYNI", Text = (string?)"Kolye A", Image = "https://img/701.jpg" },
            new { ProductCode = "etsy-702", Text = (string?)"Kolye B", Image = "https://img/702.jpg" },
        });
    }

    [Fact]
    public async Task ProcessEtsyOrderSync_ProductsWithSameSku_UsesTheOrderedListing()
    {
        SetupListings((701, "Kolye A", "AYNI"), (702, "Kolye B", "AYNI"));
        await _service.SyncCatalogAsync("u1");
        foreach (var product in _context.CatalogProducts) product.ManufacturerId = "m1";
        await _context.SaveChangesAsync();
        SetupReceipt(new EtsyReceipt
        {
            ReceiptId = 9000,
            Transactions = new List<EtsyTransaction>
            {
                new() { TransactionId = 1, ListingId = 701, Quantity = 1, Sku = "AYNI" },
                new() { TransactionId = 2, ListingId = 702, Quantity = 1, Sku = "AYNI" }
            }
        });

        await _service.ProcessEtsyOrderSyncAsync("u1", "shop-1", "9000");

        foreach (var (transactionId, title) in new[] { (1L, "Kolye A"), (2L, "Kolye B") })
        {
            var productId = _context.CatalogProducts.Single(p => p.Text == title).Id;
            _productServiceMock.Verify(s => s.CreateOrderAsync(
                "u1", It.IsAny<string>(),
                It.Is<CreateProductDto>(d => d.EtsyTransactionId == transactionId && d.CatalogProductId == productId),
                It.IsAny<CancellationToken>()), Times.Once);
        }
    }

    [Fact]
    public async Task SyncCatalog_ListingRecreatedWithSameSku_KeepsProductAndManufacturer()
    {
        // Satıcı ilanı silip aynı SKU ile yeniden açtığında üretici ataması kaybolmaz.
        SeedCatalogProduct("cat-1", "SKU-A", etsyListingId: "111");
        _context.CatalogProducts.Single().ManufacturerId = "m1";
        _context.SaveChanges();
        SetupListings((222, "Yeni ilan", "SKU-A"));

        await _service.SyncCatalogAsync("u1");

        _context.ChangeTracker.Clear();
        var product = _context.CatalogProducts.Single();
        product.Id.Should().Be("cat-1");
        product.ManufacturerId.Should().Be("m1");
        product.Extras!["etsy_listing_id"].Value.Should().Be("222");
    }

    [Theory]
    [InlineData(typeof(UnauthorizedAccessException))] // bağlantı kesilmiş
    [InlineData(typeof(ArgumentException))] // üretici hesabı kapanmış
    public async Task ProcessEtsyOrderSync_ManufacturerNoLongerAvailable_CountsAsUnassignedAndContinues(Type error)
    {
        SeedCatalogProduct();
        SetupReceipt(new EtsyReceipt
        {
            ReceiptId = 9000,
            Transactions = new List<EtsyTransaction>
            {
                new() { TransactionId = 601, ListingId = 111, Quantity = 1 },
                new() { TransactionId = 602, ListingId = 111, Quantity = 1 },
            }
        });
        _productServiceMock
            .Setup(s => s.CreateOrderAsync("u1", It.IsAny<string>(),
                It.Is<CreateProductDto>(d => d.EtsyTransactionId == 601), It.IsAny<CancellationToken>()))
            .ThrowsAsync((Exception)Activator.CreateInstance(error, "üretici")!);

        var result = await _service.ProcessEtsyOrderSyncAsync("u1", "shop-1", "9000");

        result.SkippedUnassigned.Should().Be(1);
        result.Created.Should().Be(1);
    }
}
