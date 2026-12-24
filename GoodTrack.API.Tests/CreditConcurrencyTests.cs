using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using GoodTrack.API.Abstractions.Repositories;
using GoodTrack.API.Abstractions.Services;
using GoodTrack.API.Constants;
using GoodTrack.API.DTOs.Product;
using GoodTrack.API.Infrastructure;
using GoodTrack.API.Infrastructure.Repositories;
using GoodTrack.API.Models;
using GoodTrack.API.Services;

namespace GoodTrack.API.Tests;

/// <summary>Kredi kaydına aynı anda birden çok işlem dokunduğunda bakiyenin doğru kaldığını doğrular.</summary>
public class CreditConcurrencyTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext _context;

    public CreditConcurrencyTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _context = NewContext();
        _context.Database.EnsureCreated();
        _context.Users.AddRange(
            new User { Id = "u1", Username = "seller", Email = "s@x", Role = Roles.Seller },
            new User { Id = "m1", Username = "mfr", Email = "m@x", Role = Roles.Mfr });
        _context.SaveChanges();
    }

    private AppDbContext NewContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options, Mock.Of<IHttpContextAccessor>());

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public async Task GetOrCreateCredits_AnotherRequestCreatesTheRecordFirst_ReturnsThatRecord()
    {
        var service = new CreditsService(new CompetingInsertRepository(new PostgresCreditsRepository(_context), NewContext));

        var record = await service.GetOrCreateCreditsAsync("u1");

        record.Credits.Should().Be(5);
        (await _context.UserCredits.CountAsync()).Should().Be(1);
        (await _context.CreditTransactions.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task TopUp_AnotherRequestCreatesTheRecordFirst_AddsToThatRecord()
    {
        var service = new CreditsService(new CompetingInsertRepository(new PostgresCreditsRepository(_context), NewContext));

        await service.TopUpAsync("u1", "small");

        using var check = NewContext();
        (await check.UserCredits.SingleAsync()).Credits.Should().Be(30);
    }

    [Fact]
    public async Task CreateOrder_Fails_DoesNotLeaveRolledBackBalanceInMemory()
    {
        // Aynı istekte sonraki sipariş, geri alınmış düşümü gerçek bakiye sanmamalı.
        var credits = new CreditsService(new PostgresCreditsRepository(_context));
        await credits.GetOrCreateCreditsAsync("u1");
        _context.UserConnections.Add(new UserConnection { Id = "c1", SellerId = "u1", ManufacturerId = "m1" });
        await _context.SaveChangesAsync();
        var storage = new Mock<IImageStorageService>();
        storage.Setup(s => s.StoreImageAsync(It.IsAny<string?>())).ThrowsAsync(new InvalidOperationException("storage"));
        var products = new ProductService(
            new PostgresProductRepository(_context), new PostgresCatalogRepository(_context),
            new PostgresUserRepository(_context), new PostgresUserConnectionRepository(_context),
            Mock.Of<INotificationService>(), storage.Object, Mock.Of<IImageCleanupService>(),
            credits, new DbTransactionRunner(_context));

        var act = () => products.CreateOrderAsync("u1", "seller", new CreateProductDto { Code = "X", ManufacturerId = "m1" });
        await act.Should().ThrowAsync<InvalidOperationException>();

        (await credits.GetOrCreateCreditsAsync("u1")).Credits.Should().Be(5);
        (await _context.CreditTransactions.Select(t => t.Type).ToListAsync()).Should().Equal(CreditTransactionType.Welcome);
    }

    [Fact]
    public async Task Renewal_BalanceChangesMeanwhile_RenewsInTheSameRunUsingTheNewBalance()
    {
        var due = DateTime.UtcNow.AddMinutes(-1);
        var changed = new UserCredit { UserId = "a", Plan = SubscriptionPlan.Pro, Credits = 10, PurchasedCredits = 10, RenewsAt = due };
        var other = new UserCredit { UserId = "b", Plan = SubscriptionPlan.Free, Credits = 1, RenewsAt = due };
        var repository = new Mock<ICreditsRepository>();
        repository.Setup(r => r.GetDueForRenewalAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<UserCredit> { changed, other });
        repository.SetupSequence(r => r.SaveAsync(changed, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DbUpdateConcurrencyException())
            .Returns(Task.CompletedTask);
        // Bu arada satın alınan bir kredi harcanmış: veritabanındaki güncel değer 9.
        repository.Setup(r => r.ReloadAsync(changed, It.IsAny<CancellationToken>()))
            .Callback(() => { changed.Credits = 9; changed.PurchasedCredits = 9; changed.RenewsAt = due; })
            .Returns(Task.CompletedTask);

        await RunRenewalAsync(repository.Object);

        changed.Credits.Should().Be(159);
        changed.RenewsAt.Should().BeAfter(DateTime.UtcNow);
        other.Credits.Should().Be(5);
    }

    [Fact]
    public async Task Renewal_AlreadyRenewedMeanwhile_IsNotRenewedAgain()
    {
        var record = new UserCredit { UserId = "a", Plan = SubscriptionPlan.Free, Credits = 0, RenewsAt = DateTime.UtcNow.AddMinutes(-1) };
        var repository = new Mock<ICreditsRepository>();
        repository.Setup(r => r.GetDueForRenewalAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<UserCredit> { record });
        repository.Setup(r => r.SaveAsync(record, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DbUpdateConcurrencyException());
        // Başka bir işlem yenilemiş ve kullanıcı 2 kredi harcamış.
        repository.Setup(r => r.ReloadAsync(record, It.IsAny<CancellationToken>()))
            .Callback(() => { record.Credits = 3; record.RenewsAt = DateTime.UtcNow.AddMonths(1); })
            .Returns(Task.CompletedTask);

        await RunRenewalAsync(repository.Object);

        record.Credits.Should().Be(3);
    }

    private static async Task RunRenewalAsync(ICreditsRepository repository)
    {
        var jobLock = new Mock<IJobLock>();
        jobLock.Setup(l => l.RunExclusiveAsync(It.IsAny<long>(), It.IsAny<Func<CancellationToken, Task>>(), It.IsAny<CancellationToken>()))
            .Returns((long _, Func<CancellationToken, Task> work, CancellationToken ct) => work(ct));
        await using var provider = new ServiceCollection()
            .AddSingleton(repository)
            .AddSingleton(jobLock.Object)
            .BuildServiceProvider();
        var job = new CreditRenewalService(
            provider.GetRequiredService<IServiceScopeFactory>(), NullLogger<CreditRenewalService>.Instance);

        await job.RenewDueCreditsAsync(CancellationToken.None);
    }

    /// <summary>İlk kayıttan hemen önce aynı kullanıcı için rakip bir istek kayıt oluşturur.</summary>
    private sealed class CompetingInsertRepository(ICreditsRepository inner, Func<AppDbContext> newContext) : DelegatingCreditsRepository(inner)
    {
        private bool _competed;

        public override async Task SaveAsync(UserCredit userCredit, CancellationToken cancellationToken = default)
        {
            if (!_competed)
            {
                _competed = true;
                using var competitor = newContext();
                await new CreditsService(new PostgresCreditsRepository(competitor)).GetOrCreateCreditsAsync(userCredit.UserId, cancellationToken);
            }

            await base.SaveAsync(userCredit, cancellationToken);
        }
    }

    [Fact]
    public async Task DeductForOrder_ManyOrdersAtTheSameTime_WaitsForItsTurnInsteadOfFailing()
    {
        await new CreditsService(new PostgresCreditsRepository(_context)).GetOrCreateCreditsAsync("u1");
        var service = new CreditsService(new CompetingSpendRepository(new PostgresCreditsRepository(_context)));

        var act = () => service.DeductForOrderAsync(new Product { Id = "o1", Code = "X", SellerId = "u1", CreatedAt = DateTime.UtcNow });

        await act.Should().NotThrowAsync();
        (await _context.UserCredits.AsNoTracking().SingleAsync()).Credits.Should().Be(4);
    }

    /// <summary>Kayıt kilitlenene kadar her kaydetme, araya giren başka bir siparişle çakışır.</summary>
    private sealed class CompetingSpendRepository(ICreditsRepository inner) : DelegatingCreditsRepository(inner)
    {
        private bool _locked;

        public override async Task LockAsync(UserCredit userCredit, CancellationToken cancellationToken = default)
        {
            await base.LockAsync(userCredit, cancellationToken);
            _locked = true;
        }

        public override Task SaveAsync(UserCredit userCredit, CancellationToken cancellationToken = default)
            => _locked ? base.SaveAsync(userCredit, cancellationToken) : throw new DbUpdateConcurrencyException();
    }

    private abstract class DelegatingCreditsRepository(ICreditsRepository inner) : ICreditsRepository
    {
        public Task<UserCredit?> GetByUserIdAsync(string userId, CancellationToken cancellationToken = default)
            => inner.GetByUserIdAsync(userId, cancellationToken);

        public virtual Task SaveAsync(UserCredit userCredit, CancellationToken cancellationToken = default)
            => inner.SaveAsync(userCredit, cancellationToken);

        public virtual Task LockAsync(UserCredit userCredit, CancellationToken cancellationToken = default)
            => inner.LockAsync(userCredit, cancellationToken);

        public Task<CreditTransaction?> GetTransactionByRequestIdAsync(Guid requestId, CancellationToken cancellationToken = default)
            => inner.GetTransactionByRequestIdAsync(requestId, cancellationToken);
        public Task ReloadAsync(UserCredit userCredit, CancellationToken cancellationToken = default)
            => inner.ReloadAsync(userCredit, cancellationToken);

        public void AddTransaction(CreditTransaction transaction) => inner.AddTransaction(transaction);

        public Task EndPlanPeriodAsync(string userId, DateTime endedAt, CancellationToken cancellationToken = default)
            => inner.EndPlanPeriodAsync(userId, endedAt, cancellationToken);

        public Task<(List<CreditTransaction> Items, int TotalCount)> GetTransactionsAsync(
            string userId, bool paymentsOnly, int page, int pageSize, CancellationToken cancellationToken = default)
            => inner.GetTransactionsAsync(userId, paymentsOnly, page, pageSize, cancellationToken);

        public Task<List<UserCredit>> GetDueForRenewalAsync(DateTime nowUtc, CancellationToken cancellationToken = default)
            => inner.GetDueForRenewalAsync(nowUtc, cancellationToken);
    }
}
