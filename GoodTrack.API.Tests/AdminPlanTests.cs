using System;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using GoodTrack.API.Constants;
using GoodTrack.API.Controllers;
using GoodTrack.API.Infrastructure;
using GoodTrack.API.Infrastructure.Repositories;
using GoodTrack.API.Models;
using GoodTrack.API.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;

namespace GoodTrack.API.Tests;

public class AdminPlanTests
{
    [Fact]
    public async Task AdminCanChangeSellerPlanResettingPlanCreditsButKeepingPurchasedOnes()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite("DataSource=:memory:").Options;
        await using var db = new AppDbContext(options, Mock.Of<IHttpContextAccessor>());
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();
        var seller = new User { Id = "s", Username = "seller", Role = Roles.Seller, Email = "s@example.com" };
        var maker = new User { Id = "m", Username = "maker", Role = Roles.Mfr, Email = "m@example.com" };
        db.Users.AddRange(seller, maker);
        await db.SaveChangesAsync();
        var users = new PostgresUserRepository(db);
        var credits = new CreditsService(new PostgresCreditsRepository(db));

        var initial = (await users.GetAdminUsersPageAsync(null, 1, 20)).Items;
        initial.Single(u => u.Id == seller.Id).Plan.Should().Be(SubscriptionPlan.Free);
        initial.Single(u => u.Id == maker.Id).Credits.Should().BeNull();
        (await db.UserCredits.CountAsync()).Should().Be(0);
        await Assert.ThrowsAsync<BusinessRuleException>(() => credits.AssignPlanAsync(maker, "Pro"));
        await Assert.ThrowsAsync<ArgumentException>(() => credits.AssignPlanAsync(seller, "Unknown"));

        await credits.AssignPlanAsync(seller, "enterprise");
        var balance = await db.UserCredits.SingleAsync();
        balance.Plan.Should().Be(SubscriptionPlan.Enterprise);
        balance.Credits.Should().Be(500);
        balance.RenewsAt.Should().Be(balance.PlanStartedAt.AddMonths(1));
        await credits.DeductForOrderAsync(new Product { SellerId = seller.Id });
        var renewal = balance.RenewsAt;
        await credits.AssignPlanAsync(seller, "Enterprise");
        balance.Credits.Should().Be(499);
        balance.RenewsAt.Should().Be(renewal);

        await credits.GrantCreditsAsync(seller, 20, Guid.NewGuid());
        await credits.AssignPlanAsync(seller, "Pro");
        balance.Credits.Should().Be(170);
        await credits.AssignPlanAsync(seller, "Free");
        var updated = (await users.GetAdminUsersPageAsync(null, 1, 20)).Items.Single(u => u.Id == seller.Id);
        updated.Plan.Should().Be(SubscriptionPlan.Free);
        updated.Credits.Should().Be(25); // Free 5 + eklenen 20
    }

    [Fact]
    public async Task GrantAddsCustomAmountAndPreservesThePlanAndRenewal()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite("DataSource=:memory:").Options;
        await using var db = new AppDbContext(options, Mock.Of<IHttpContextAccessor>());
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();
        var seller = new User { Id = "s", Username = "seller", Role = Roles.Seller, Email = "s@example.com" };
        db.Users.Add(seller);
        await db.SaveChangesAsync();
        var credits = new CreditsService(new PostgresCreditsRepository(db));

        var freeBalance = SubscriptionPlanCatalog.ResolveOrFree(SubscriptionPlan.Free).MonthlyCredits;
        (await credits.GrantCreditsAsync(seller, 37, Guid.NewGuid())).Should().Be(freeBalance + 37);
        await credits.AssignPlanAsync(seller, SubscriptionPlan.Pro);
        var before = await db.UserCredits.AsNoTracking().SingleAsync();
        (await credits.GrantCreditsAsync(seller, 12345, Guid.NewGuid())).Should().Be(before.Credits + 12345);
        var after = await db.UserCredits.AsNoTracking().SingleAsync();
        after.Credits.Should().Be(before.Credits + 12345);
        after.Plan.Should().Be(before.Plan);
        after.PlanStartedAt.Should().Be(before.PlanStartedAt);
        after.RenewsAt.Should().Be(before.RenewsAt);

        await credits.GrantCreditsAsync(seller, CreditCost.MaxBalance - after.Credits, Guid.NewGuid());
        await Assert.ThrowsAsync<BusinessRuleException>(() => credits.GrantCreditsAsync(seller, 1, Guid.NewGuid()));
        (await db.UserCredits.AsNoTracking().SingleAsync()).Credits.Should().Be(CreditCost.MaxBalance);
    }

    [Fact]
    public async Task InvalidGrantsDoNotWriteAnyCredits()
    {
        var repository = new Mock<GoodTrack.API.Abstractions.Repositories.ICreditsRepository>(MockBehavior.Strict);
        var credits = new CreditsService(repository.Object);
        var seller = new User { Role = Roles.Seller };
        await Assert.ThrowsAsync<ArgumentException>(() => credits.GrantCreditsAsync(seller, 0, Guid.NewGuid()));
        await Assert.ThrowsAsync<ArgumentException>(() => credits.GrantCreditsAsync(seller, -1, Guid.NewGuid()));
        await Assert.ThrowsAsync<BusinessRuleException>(() => credits.GrantCreditsAsync(new User { Role = Roles.Mfr }, 1, Guid.NewGuid()));
        await Assert.ThrowsAsync<BusinessRuleException>(() => credits.GrantCreditsAsync(new User { Role = Roles.Admin }, 1, Guid.NewGuid()));
        repository.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(nameof(AdminController.AssignPlan))]
    [InlineData(nameof(AdminController.GrantCredits))]
    [InlineData(nameof(AdminController.PromoteToAdmin))]
    public void AdminActionsRequireAdmin(string method)
    {
        var controller = typeof(AdminController);
        controller.GetCustomAttributes(typeof(AuthorizeAttribute), true)
            .Cast<AuthorizeAttribute>().Should().Contain(a => a.Roles == Roles.Admin);
        controller.GetMethod(method)!
            .IsDefined(typeof(AllowAnonymousAttribute), true).Should().BeFalse();
    }
}
