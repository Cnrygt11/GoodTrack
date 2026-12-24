using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using GoodTrack.API.Abstractions.Repositories;
using GoodTrack.API.Abstractions.Services;
using GoodTrack.API.Constants;
using GoodTrack.API.Infrastructure;
using GoodTrack.API.Infrastructure.Repositories;
using GoodTrack.API.Models;
using GoodTrack.API.Services;
using Xunit;

namespace GoodTrack.API.Tests;

/// <summary>Sıfırlama e-postası sunucu kapansa veya posta sunucusu yanıt vermese de kaybolmamalı.</summary>
public class EmailOutboxTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext _context;
    private readonly Mock<IEmailService> _emails = new();

    public EmailOutboxTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _context = NewContext();
        _context.Database.EnsureCreated();
        _context.Users.Add(new User { Id = "u1", Username = "ayse", Email = "ayse@example.com", Role = Roles.Seller });
        _context.SaveChanges();
    }

    private AppDbContext NewContext()
        => new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options, Mock.Of<IHttpContextAccessor>());

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private PasswordResetService Resets(IUserRepository? users = null) => new(
        users ?? new PostgresUserRepository(_context), new PasswordHasher<User>(),
        new PostgresEmailOutboxRepository(_context), new EmailOutboxSignal(),
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["App:PublicUrl"] = "https://app.example.com",
            ["EmailSettings:SmtpServer"] = "smtp",
            ["EmailSettings:SenderEmail"] = "no-reply@example.com",
        }).Build(),
        Mock.Of<ILogger<PasswordResetService>>());

    /// <summary>Her çağrı, yeniden başlamış bir sunucunun ilk turu gibidir.</summary>
    private async Task<TimeSpan?> DispatchAfterRestartAsync()
    {
        await using var context = NewContext();
        await using var provider = new ServiceCollection()
            .AddSingleton<IEmailOutboxRepository>(new PostgresEmailOutboxRepository(context))
            .AddSingleton<IJobLock>(new PostgresAdvisoryJobLock(context))
            .AddSingleton(_emails.Object)
            .BuildServiceProvider();
        return await new EmailDispatchService(
                new EmailOutboxSignal(), provider.GetRequiredService<IServiceScopeFactory>(), Mock.Of<ILogger<EmailDispatchService>>())
            .DispatchDueAsync(CancellationToken.None);
    }

    [Fact]
    public async Task ResetEmail_SurvivesARestart_AndIsSentOnce()
    {
        await Resets().RequestAsync("ayse@example.com");

        (await DispatchAfterRestartAsync()).Should().BeNull();
        await DispatchAfterRestartAsync();

        _emails.Verify(e => e.SendEmailAsync("ayse@example.com", It.IsAny<string>(), It.Is<string>(b => b.Contains("/reset-password#token="))), Times.Once);
        (await _context.OutboxEmails.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task ResetEmail_BodyIsStoredEncrypted()
    {
        await Resets().RequestAsync("ayse@example.com");

        await using var command = _connection.CreateCommand();
        command.CommandText = "SELECT * FROM outbox_emails";
        await using var row = await command.ExecuteReaderAsync();
        (await row.ReadAsync()).Should().BeTrue();
        Enumerable.Range(0, row.FieldCount).Select(i => row.GetValue(i).ToString()).Should().NotContain(v => v!.Contains("token="));
    }

    [Fact]
    public async Task ResetEmail_TokenCannotBeSaved_NoEmailIsKept()
    {
        var users = new Mock<IUserRepository>();
        users.Setup(r => r.GetByEmailAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(await _context.Users.SingleAsync());
        users.Setup(r => r.SaveAsync(It.IsAny<User>(), It.IsAny<CancellationToken>())).ThrowsAsync(new DbUpdateException());

        await Assert.ThrowsAsync<DbUpdateException>(() => Resets(users.Object).RequestAsync("ayse@example.com"));

        await using var other = NewContext();
        (await other.OutboxEmails.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task SendFails_IsRetriedLater()
    {
        _emails.SetupSequence(e => e.SendEmailAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
            .ThrowsAsync(new InvalidOperationException("smtp"))
            .Returns(Task.CompletedTask);
        await Resets().RequestAsync("ayse@example.com");

        (await DispatchAfterRestartAsync()).Should().BeCloseTo(TimeSpan.FromMinutes(1), TimeSpan.FromSeconds(5));
        await DispatchAfterRestartAsync(); // Zamanı gelmeden yeniden denenmez.
        (await _context.OutboxEmails.AsNoTracking().SingleAsync()).Attempts.Should().Be(1);

        await _context.OutboxEmails.ExecuteUpdateAsync(s => s.SetProperty(e => e.NextAttemptAt, DateTime.UtcNow.AddSeconds(-1)));
        (await DispatchAfterRestartAsync()).Should().BeNull();
        _emails.Verify(e => e.SendEmailAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Exactly(2));
    }

    [Fact]
    public async Task ExpiredLink_IsNotSent()
    {
        await Resets().RequestAsync("ayse@example.com");
        await _context.OutboxEmails.ExecuteUpdateAsync(s => s.SetProperty(e => e.ExpiresAt, DateTime.UtcNow.AddSeconds(-1)));

        await DispatchAfterRestartAsync();

        _emails.VerifyNoOtherCalls();
        (await _context.OutboxEmails.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task NewLink_ReplacesTheWaitingEmail()
    {
        var resets = Resets();
        await resets.RequestAsync("ayse@example.com");
        await resets.RequestAsync("ayse@example.com");
        (await _context.OutboxEmails.CountAsync()).Should().Be(1);

        await resets.CreateForUserAsync("ayse");
        (await _context.OutboxEmails.CountAsync()).Should().Be(0);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(4, 8)]
    [InlineData(5, 15)]
    [InlineData(40, 15)]
    public void RetryDelay_GrowsUpToFifteenMinutes(int attempts, int minutes)
        => EmailDispatchService.RetryDelay(attempts).TotalMinutes.Should().Be(minutes);

    [Fact]
    public async Task Signal_WakesTheDispatcher()
    {
        var signal = new EmailOutboxSignal();
        signal.Notify();
        signal.Notify();
        await signal.WaitAsync(null, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
        await signal.WaitAsync(TimeSpan.FromMilliseconds(1), CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
    }
}
