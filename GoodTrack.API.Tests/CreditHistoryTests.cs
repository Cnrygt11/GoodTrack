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
using GoodTrack.API.Services;

namespace GoodTrack.API.Tests;

/// <summary>Her bakiye değişikliğinin geçmişe doğru tutar ve bakiyeyle yazıldığını doğrular.</summary>
public class CreditHistoryTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext _context;
    private readonly CreditsService _credits;
    private readonly User _seller = new() { Id = "u1", Username = "seller", Email = "s@x", Role = Roles.Seller };

    public CreditHistoryTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options, Mock.Of<IHttpContextAccessor>());
        _context.Database.EnsureCreated();
        _context.Users.AddRange(_seller, new User { Id = "u2", Username = "other", Email = "o@x", Role = Roles.Seller });
        _context.SaveChanges();
        _credits = new CreditsService(new PostgresCreditsRepository(_context));
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private Product Order(string code, long? receiptId = null) => new()
    {
        SellerId = "u1",
        Code = code,
        EtsyReceiptId = receiptId,
        CreatedAt = DateTime.UtcNow
    };

    [Fact]
    public async Task UsageHistory_ListsEveryMovementWithRunningBalance()
    {
        await _credits.GetOrCreateCreditsAsync("u1");
        var order = Order("RING-1", receiptId: 77);
        order.PaidWithPurchasedCredit = await _credits.DeductForOrderAsync(order);
        await _credits.TopUpAsync("u1", "small");
        await _credits.GrantCreditsAsync(_seller, 10, Guid.NewGuid());
        await _credits.RefundCreditAsync(order);
        await _credits.GetOrCreateCreditsAsync("u2");

        var history = await _credits.GetUsageHistoryAsync("u1", page: 1);

        history.TotalCount.Should().Be(5);
        history.Items.Select(i => (i.Type, i.Amount, i.BalanceAfter)).Should().Equal(
            (CreditTransactionType.Refund, 1, 40),
            (CreditTransactionType.Grant, 10, 39),
            (CreditTransactionType.Package, 25, 29),
            (CreditTransactionType.Order, -1, 4),
            (CreditTransactionType.Welcome, 5, 5));
        history.Items[0].OrderCode.Should().Be("RING-1");
        history.Items[3].EtsyReceiptId.Should().Be(77);
    }

    [Fact]
    public async Task Refund_OfAnEndedPeriod_IsShownAsNotReturned()
    {
        await _credits.UpgradePlanAsync("u1", SubscriptionPlan.Pro);
        var order = Order("OLD");
        order.CreatedAt = DateTime.UtcNow.AddDays(-3);

        await _credits.RefundCreditAsync(order);

        var last = (await _credits.GetUsageHistoryAsync("u1", 1)).Items[0];
        last.Type.Should().Be(CreditTransactionType.RefundExpired);
        last.Amount.Should().Be(0);
        last.BalanceAfter.Should().Be(150);
    }

    [Fact]
    public async Task PaymentHistory_ListsPurchasesOnly_WithPeriodsAndTestFlag()
    {
        await _credits.TopUpAsync("u1", "medium");
        await _credits.UpgradePlanAsync("u1", SubscriptionPlan.Pro);
        await _credits.GrantCreditsAsync(_seller, 10, Guid.NewGuid());
        await _credits.UpgradePlanAsync("u1", SubscriptionPlan.Enterprise);

        var payments = (await _credits.GetPaymentHistoryAsync("u1", 1)).Items;

        payments.Select(p => (p.Type, p.Plan, p.Price, p.Credits)).Should().Equal(
            (CreditTransactionType.Plan, SubscriptionPlan.Enterprise, 49m, 500),
            (CreditTransactionType.Plan, SubscriptionPlan.Pro, 19m, 150),
            (CreditTransactionType.Package, null, 12m, 75));
        payments.Should().OnlyContain(p => p.IsTestPayment);
        payments[0].PeriodEnd.Should().Be(payments[0].PeriodStart.AddMonths(1));
        // Enterprise'a geçilince Pro dönemi o anda biter; paket süresizdir.
        payments[1].PeriodEnd.Should().Be(payments[0].PeriodStart);
        payments[2].PeriodEnd.Should().BeNull();
    }

    [Fact]
    public async Task Renewal_OfPaidPlanIsAPayment_ButCancelledPlanIsNotChargedAgain()
    {
        await _credits.UpgradePlanAsync("u1", SubscriptionPlan.Pro);
        var record = await _context.UserCredits.SingleAsync(c => c.UserId == "u1");
        var firstRenewal = record.RenewsAt;

        var renewal = CreditRenewalService.ApplyRenewal(record, firstRenewal.AddMinutes(1));
        renewal.Price.Should().Be(19m);
        renewal.PeriodStart.Should().Be(firstRenewal);
        renewal.PeriodEnd.Should().Be(record.RenewsAt);

        await _credits.SetPlanCancellationAsync("u1", cancelAtPeriodEnd: true);
        var ended = CreditRenewalService.ApplyRenewal(record, record.RenewsAt.AddMinutes(1));
        ended.Plan.Should().Be(SubscriptionPlan.Free);
        ended.Price.Should().BeNull();
        ended.Amount.Should().Be(5 - 150);
    }

    [Fact]
    public async Task AdminAssignedPlan_IsInUsageHistory_ButNotAPayment()
    {
        await _credits.AssignPlanAsync(_seller, SubscriptionPlan.Pro);

        (await _credits.GetUsageHistoryAsync("u1", 1)).Items.Single().Type.Should().Be(CreditTransactionType.PlanAssigned);
        (await _credits.GetPaymentHistoryAsync("u1", 1)).TotalCount.Should().Be(0);
    }

    [Theory]
    [InlineData(-5)]
    [InlineData(int.MaxValue)]
    public async Task History_OutOfRangePage_DoesNotFail(int page)
    {
        await _credits.GetOrCreateCreditsAsync("u1");

        (await _credits.GetUsageHistoryAsync("u1", page)).TotalCount.Should().Be(1);
    }
}
