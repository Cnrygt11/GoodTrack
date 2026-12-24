using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Moq;
using Xunit;
using GoodTrack.API.Abstractions.Repositories;
using GoodTrack.API.Constants;
using GoodTrack.API.Models;
using GoodTrack.API.Services;

namespace GoodTrack.API.Tests;

public class CreditsServiceTests
{
    private readonly Mock<ICreditsRepository> _creditsRepositoryMock;
    private readonly CreditsService _creditsService;

    public CreditsServiceTests()
    {
        _creditsRepositoryMock = new Mock<ICreditsRepository>();
        _creditsService = new CreditsService(_creditsRepositoryMock.Object);
    }

    [Fact]
    public async Task GetOrCreateCreditsAsync_RecordExists_ShouldReturnExistingRecord()
    {
        // Arrange
        var userId = "user-123";
        var existingRecord = new UserCredit
        {
            UserId = userId,
            Plan = SubscriptionPlan.Pro,
            Credits = 50,
            RenewsAt = DateTime.UtcNow.AddDays(1)
        };

        _creditsRepositoryMock
            .Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingRecord);

        // Act
        var result = await _creditsService.GetOrCreateCreditsAsync(userId);

        // Assert
        result.Should().BeEquivalentTo(existingRecord);
        _creditsRepositoryMock.Verify(r => r.SaveAsync(It.IsAny<UserCredit>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetOrCreateCreditsAsync_RecordDoesNotExist_ShouldLazyInitializeWithFreePlan()
    {
        // Arrange
        var userId = "user-456";

        _creditsRepositoryMock
            .Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((UserCredit?)null);

        // Act
        var result = await _creditsService.GetOrCreateCreditsAsync(userId);

        // Assert
        result.UserId.Should().Be(userId);
        result.Plan.Should().Be(SubscriptionPlan.Free);
        result.Credits.Should().Be(5);
        result.PlanStartedAt.Should().NotBe(default(DateTime));
        result.RenewsAt.Should().NotBe(default(DateTime));

        _creditsRepositoryMock.Verify(r => r.SaveAsync(It.Is<UserCredit>(c => c.UserId == userId && c.Plan == SubscriptionPlan.Free), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task DeductForOrderAsync_SufficientCredits_ShouldDeductCredits()
    {
        // Arrange
        var userId = "user-789";
        var existingRecord = new UserCredit
        {
            UserId = userId,
            Plan = SubscriptionPlan.Free,
            Credits = 5,
            RenewsAt = DateTime.UtcNow.AddDays(1)
        };

        _creditsRepositoryMock
            .Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingRecord);

        // Act
        await _creditsService.DeductForOrderAsync(new Product { SellerId = userId });

        // Assert
        existingRecord.Credits.Should().Be(4); // 5 - CreditCost.OrderCreation (1) = 4
        _creditsRepositoryMock.Verify(r => r.SaveAsync(existingRecord, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task DeductForOrderAsync_InsufficientCredits_ShouldThrowInsufficientCreditsException()
    {
        // Arrange
        var userId = "user-999";
        var existingRecord = new UserCredit
        {
            UserId = userId,
            Plan = SubscriptionPlan.Free,
            Credits = 0,
            RenewsAt = DateTime.UtcNow.AddDays(1)
        };

        _creditsRepositoryMock
            .Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingRecord);

        // Act & Assert
        var act = () => _creditsService.DeductForOrderAsync(new Product { SellerId = userId });
        await act.Should().ThrowAsync<InsufficientCreditsException>();

        _creditsRepositoryMock.Verify(r => r.SaveAsync(It.IsAny<UserCredit>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(SubscriptionPlan.Pro, 150)]
    [InlineData(SubscriptionPlan.Enterprise, 500)]
    public async Task UpgradePlanAsync_ValidPlan_ShouldUpgradeCredits(string plan, int expectedCredits)
    {
        // Arrange: Free plandan yükseltme; düşük bakiye planın aylık kredisine tamamlanır.
        var userId = "user-upgrade";
        var existingRecord = new UserCredit
        {
            UserId = userId,
            Plan = SubscriptionPlan.Free,
            Credits = 2,
            RenewsAt = DateTime.UtcNow.AddDays(1)
        };

        _creditsRepositoryMock
            .Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingRecord);

        // Act
        var result = await _creditsService.UpgradePlanAsync(userId, plan);

        // Assert
        result.Plan.Should().Be(plan);
        result.Credits.Should().Be(expectedCredits);
        _creditsRepositoryMock.Verify(r => r.SaveAsync(existingRecord, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpgradePlanAsync_PurchasedCredits_ArePreserved()
    {
        var userId = "user-upgrade-max";
        var existingRecord = new UserCredit { UserId = userId, Plan = SubscriptionPlan.Free, Credits = 300, PurchasedCredits = 297, RenewsAt = DateTime.UtcNow.AddDays(1) };
        _creditsRepositoryMock
            .Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingRecord);

        var result = await _creditsService.UpgradePlanAsync(userId, SubscriptionPlan.Pro);

        result.Credits.Should().Be(447); // Pro 150 + satın alınan 297
        result.Plan.Should().Be(SubscriptionPlan.Pro);
    }

    [Fact]
    public async Task UpgradePlanAsync_Downgrade_ShouldThrow()
    {
        var userId = "user-downgrade";
        var existingRecord = new UserCredit { UserId = userId, Plan = SubscriptionPlan.Enterprise, Credits = 400, RenewsAt = DateTime.UtcNow.AddDays(1) };
        _creditsRepositoryMock
            .Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingRecord);

        var act = () => _creditsService.UpgradePlanAsync(userId, SubscriptionPlan.Pro);
        await act.Should().ThrowAsync<GoodTrack.API.Models.BusinessRuleException>().WithMessage("Alt plana geçiş yapılamaz.");

        _creditsRepositoryMock.Verify(r => r.SaveAsync(It.IsAny<UserCredit>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task TopUpAsync_ValidPackage_AddsCredits()
    {
        var userId = "user-topup";
        var existingRecord = new UserCredit { UserId = userId, Plan = SubscriptionPlan.Free, Credits = 3, RenewsAt = DateTime.UtcNow.AddDays(1) };
        _creditsRepositoryMock
            .Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingRecord);

        var result = await _creditsService.TopUpAsync(userId, "small"); // 25 kredi

        result.Credits.Should().Be(28);
        result.PurchasedCredits.Should().Be(25);
        _creditsRepositoryMock.Verify(r => r.SaveAsync(existingRecord, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task TopUpAsync_InvalidPackage_ShouldThrow()
    {
        var act = () => _creditsService.TopUpAsync("user-x", "mega");
        await act.Should().ThrowAsync<ArgumentException>();

        _creditsRepositoryMock.Verify(r => r.SaveAsync(It.IsAny<UserCredit>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // ─── Aylık yenileme semantiği (CreditRenewalService.ApplyRenewal) ───────────

    [Fact]
    public void ApplyRenewal_TopsUpToPlanMonthlyCredits_AndAdvancesRenewsAt()
    {
        var now = new DateTime(2026, 7, 17, 12, 0, 0, DateTimeKind.Utc);
        var record = new UserCredit
        {
            Plan = SubscriptionPlan.Pro,
            Credits = 12,
            RenewsAt = now.AddDays(-3)
        };

        CreditRenewalService.ApplyRenewal(record, now);

        record.Credits.Should().Be(150);
        record.RenewsAt.Should().BeAfter(now);
        record.RenewsAt.Should().BeOnOrBefore(now.AddMonths(1));
    }

    [Fact]
    public void ApplyRenewal_BalanceLeftFromHigherPlan_DropsToCurrentPlan()
    {
        var now = DateTime.UtcNow;
        var record = new UserCredit { Plan = SubscriptionPlan.Free, Credits = 510, PurchasedCredits = 10, RenewsAt = now.AddMinutes(-1) };

        CreditRenewalService.ApplyRenewal(record, now);

        record.Credits.Should().Be(15);
    }

    [Theory]
    [InlineData(25, 25, 175)]   // yalnız satın alınan kalmış: aylık 150 + 25
    [InlineData(100, 25, 175)]  // kullanılmayan 75 aylık kredi birikmez
    [InlineData(175, 25, 175)]  // hiç harcanmamış ay da birikmez
    public void ApplyRenewal_KeepsPurchasedCredits_WithoutAccumulatingMonthly(int credits, int purchased, int expected)
    {
        var now = DateTime.UtcNow;
        var record = new UserCredit
        {
            Plan = SubscriptionPlan.Pro,
            Credits = credits,
            PurchasedCredits = purchased,
            RenewsAt = now.AddMinutes(-1)
        };

        CreditRenewalService.ApplyRenewal(record, now);

        record.Credits.Should().Be(expected);
        record.PurchasedCredits.Should().Be(purchased);
    }

    [Theory]
    [InlineData(6, 5, false, 5, 5)] // önce aylık kredi harcanır
    [InlineData(5, 5, true, 4, 4)]  // aylık bitince satın alınan
    public async Task DeductForOrderAsync_SpendsMonthlyCreditsFirst(
        int credits, int purchased, bool usesPurchased, int expectedCredits, int expectedPurchased)
    {
        var record = new UserCredit { UserId = "u", Plan = SubscriptionPlan.Free, Credits = credits, PurchasedCredits = purchased, RenewsAt = DateTime.UtcNow.AddDays(1) };
        _creditsRepositoryMock.Setup(r => r.GetByUserIdAsync("u", It.IsAny<CancellationToken>())).ReturnsAsync(record);

        (await _creditsService.DeductForOrderAsync(new Product { SellerId = "u" })).Should().Be(usesPurchased);

        record.Credits.Should().Be(expectedCredits);
        record.PurchasedCredits.Should().Be(expectedPurchased);
    }

    [Fact]
    public void ApplyRenewal_LongOutage_CatchesUpToFutureRenewalDate()
    {
        // Aylarca vade kaçmışsa RenewsAt tek turda güncel vadeye taşınır (takvim çıpası korunur).
        var now = new DateTime(2026, 7, 17, 0, 0, 0, DateTimeKind.Utc);
        var record = new UserCredit { Plan = SubscriptionPlan.Pro, Credits = 0, RenewsAt = now.AddMonths(-3) };

        CreditRenewalService.ApplyRenewal(record, now);

        record.RenewsAt.Should().BeAfter(now);
        record.Credits.Should().Be(150);
    }

    [Fact]
    public async Task UpgradePlanAsync_SamePlan_ShouldThrowInvalidOperationException()
    {
        // Arrange
        var userId = "user-same";
        var existingRecord = new UserCredit
        {
            UserId = userId,
            Plan = SubscriptionPlan.Pro,
            Credits = 100,
            RenewsAt = DateTime.UtcNow.AddDays(1)
        };

        _creditsRepositoryMock
            .Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingRecord);

        // Act & Assert
        var act = () => _creditsService.UpgradePlanAsync(userId, SubscriptionPlan.Pro);
        await act.Should().ThrowAsync<GoodTrack.API.Models.BusinessRuleException>()
            .WithMessage("Zaten 'Pro' planına sahipsiniz! Aynı plana tekrar yükseltme yapamazsınız.");

        _creditsRepositoryMock.Verify(r => r.SaveAsync(It.IsAny<UserCredit>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(-1, false, 6, 0)]  // bu dönemin siparişi: aylık kredi geri gelir
    [InlineData(-40, false, 5, 0)] // önceki dönemin aylık kredisi birikmez
    [InlineData(-40, true, 6, 1)]  // satın alınan kredi her zaman geri gelir
    public async Task RefundCreditAsync_ReturnsPlanCreditOnlyWithinItsPeriod(
        int orderAgeDays, bool toPurchased, int expectedCredits, int expectedPurchased)
    {
        var now = DateTime.UtcNow;
        var record = new UserCredit
        {
            UserId = "u",
            Plan = SubscriptionPlan.Free,
            Credits = 5,
            PlanStartedAt = now.AddMonths(-6),
            RenewsAt = now.AddDays(20)
        };
        _creditsRepositoryMock.Setup(r => r.GetByUserIdAsync("u", It.IsAny<CancellationToken>())).ReturnsAsync(record);

        await _creditsService.RefundCreditAsync(new Product { SellerId = "u", CreatedAt = now.AddDays(orderAgeDays - 1), PaidWithPurchasedCredit = toPurchased });

        record.Credits.Should().Be(expectedCredits);
        record.PurchasedCredits.Should().Be(expectedPurchased);
    }

    [Fact]
    public async Task RefundCreditAsync_OrderBeforePlanChange_DoesNotAddToNewPlan()
    {
        var now = DateTime.UtcNow;
        var record = new UserCredit
        {
            UserId = "u",
            Plan = SubscriptionPlan.Pro,
            Credits = 150,
            PlanStartedAt = now.AddDays(-1),
            RenewsAt = now.AddDays(-1).AddMonths(1)
        };
        _creditsRepositoryMock.Setup(r => r.GetByUserIdAsync("u", It.IsAny<CancellationToken>())).ReturnsAsync(record);

        await _creditsService.RefundCreditAsync(new Product { SellerId = "u", CreatedAt = now.AddDays(-2) });

        record.Credits.Should().Be(150);
    }

    [Fact]
    public async Task DeductForOrderAsync_RenewalDueButNotRunYet_SpendsNewPeriodCredit()
    {
        var record = new UserCredit { UserId = "u", Plan = SubscriptionPlan.Pro, Credits = 0, RenewsAt = DateTime.UtcNow.AddHours(-1) };
        _creditsRepositoryMock.Setup(r => r.GetByUserIdAsync("u", It.IsAny<CancellationToken>())).ReturnsAsync(record);

        await _creditsService.DeductForOrderAsync(new Product { SellerId = "u" });

        record.Credits.Should().Be(149);
        record.RenewsAt.Should().BeAfter(DateTime.UtcNow);
    }

    private UserCredit SetupRecord(string plan, int credits, int purchased, DateTime renewsAt)
    {
        var record = new UserCredit { UserId = "u", Plan = plan, Credits = credits, PurchasedCredits = purchased, RenewsAt = renewsAt };
        _creditsRepositoryMock.Setup(r => r.GetByUserIdAsync("u", It.IsAny<CancellationToken>())).ReturnsAsync(record);
        return record;
    }

    [Fact]
    public async Task CancelPlan_KeepsPlanUntilPeriodEnd_ThenDropsToFreeWithPurchasedCredits()
    {
        var renewsAt = DateTime.UtcNow.AddDays(10);
        var record = SetupRecord(SubscriptionPlan.Pro, credits: 125, purchased: 25, renewsAt);

        await _creditsService.SetPlanCancellationAsync("u", cancelAtPeriodEnd: true);

        record.Plan.Should().Be(SubscriptionPlan.Pro);
        record.Credits.Should().Be(125);

        CreditRenewalService.ApplyRenewal(record, renewsAt.AddMinutes(1));

        record.Plan.Should().Be(SubscriptionPlan.Free);
        record.Credits.Should().Be(30); // Free 5 + satın alınan 25
        record.PurchasedCredits.Should().Be(25);
        record.CancelAtPeriodEnd.Should().BeFalse();
        record.RenewsAt.Should().Be(renewsAt.AddMonths(1));
    }

    [Fact]
    public async Task ResumePlan_BeforePeriodEnd_RenewsAsUsual()
    {
        var renewsAt = DateTime.UtcNow.AddDays(10);
        var record = SetupRecord(SubscriptionPlan.Pro, credits: 10, purchased: 0, renewsAt);
        await _creditsService.SetPlanCancellationAsync("u", cancelAtPeriodEnd: true);

        await _creditsService.SetPlanCancellationAsync("u", cancelAtPeriodEnd: false);
        CreditRenewalService.ApplyRenewal(record, renewsAt.AddMinutes(1));

        record.Plan.Should().Be(SubscriptionPlan.Pro);
        record.Credits.Should().Be(150);
    }

    [Fact]
    public async Task UpgradePlan_WithdrawsPendingCancellation()
    {
        var record = SetupRecord(SubscriptionPlan.Pro, credits: 10, purchased: 0, DateTime.UtcNow.AddDays(10));
        record.CancelAtPeriodEnd = true;

        await _creditsService.UpgradePlanAsync("u", SubscriptionPlan.Enterprise);

        record.CancelAtPeriodEnd.Should().BeFalse();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SetPlanCancellation_FreePlan_IsRejected(bool cancel)
    {
        SetupRecord(SubscriptionPlan.Free, credits: 5, purchased: 0, DateTime.UtcNow.AddDays(10));

        var act = () => _creditsService.SetPlanCancellationAsync("u", cancel);

        await act.Should().ThrowAsync<BusinessRuleException>();
        _creditsRepositoryMock.Verify(r => r.SaveAsync(It.IsAny<UserCredit>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
