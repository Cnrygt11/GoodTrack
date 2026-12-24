using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;
using GoodTrack.API.Abstractions.Repositories;
using GoodTrack.API.Abstractions.Services;
using GoodTrack.API.Constants;
using GoodTrack.API.Infrastructure;
using GoodTrack.API.Infrastructure.Repositories;
using GoodTrack.API.Models;
using GoodTrack.API.Services;

namespace GoodTrack.API.Tests;

/// <summary>Bağlantı kurma ve kesmenin veritabanındaki sonuçları.</summary>
public class ConnectionLifecycleTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext _context;

    public ConnectionLifecycleTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _context = NewContext();
        _context.Database.EnsureCreated();
        _context.Users.AddRange(
            new User { Id = "s1", Username = "seller", Email = "s@x", Role = Roles.Seller },
            new User { Id = "m1", Username = "mfr", Email = "m@x", Role = Roles.Mfr },
            new User { Id = "m2", Username = "other", Email = "o@x", Role = Roles.Mfr });
        _context.SaveChanges();
        // Postgres'teki migration dizininin SQLite karşılığı (MIN/MAX = LEAST/GREATEST).
        _context.Database.ExecuteSqlRaw(
            "CREATE UNIQUE INDEX ux_pending ON connection_requests (MIN(SenderId, ReceiverId), MAX(SenderId, ReceiverId)) WHERE Status = 'pending'");
    }

    private AppDbContext NewContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options, Mock.Of<IHttpContextAccessor>());

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private ConnectionService BuildService(
        IUserConnectionRepository? connections = null,
        IConnectionRequestRepository? requests = null,
        INotificationService? notifications = null) => new(
        new PostgresUserRepository(_context),
        requests ?? new PostgresConnectionRequestRepository(_context),
        connections ?? new PostgresUserConnectionRepository(_context),
        new PostgresCatalogRepository(_context),
        notifications ?? Mock.Of<INotificationService>(),
        new DbTransactionRunner(_context));

    private async Task ConnectAsync(string manufacturerId)
    {
        _context.UserConnections.Add(new UserConnection { Id = "c-" + manufacturerId, SellerId = "s1", ManufacturerId = manufacturerId });
        await _context.SaveChangesAsync();
    }

    private void AddCatalogProduct(string id, string manufacturerId)
        => _context.CatalogProducts.Add(new CatalogProduct
        {
            Id = id,
            SellerId = "s1",
            ProductCode = id,
            ManufacturerId = manufacturerId,
            ManufacturerName = manufacturerId,
            CreatedAt = DateTime.UtcNow.ToString("o")
        });

    [Theory]
    [InlineData("s1", "m1")]
    [InlineData("m1", "s1")]
    public async Task RemoveConnection_ClearsOnlyThatManufacturerFromCatalog(string remover, string target)
    {
        await ConnectAsync("m1");
        await ConnectAsync("m2");
        AddCatalogProduct("ring", "m1");
        AddCatalogProduct("box", "m2");
        await _context.SaveChangesAsync();

        await BuildService().RemoveConnectionAsync(remover, target);

        var products = await _context.CatalogProducts.AsNoTracking().ToDictionaryAsync(p => p.Id);
        products["ring"].ManufacturerId.Should().BeEmpty();
        products["ring"].ManufacturerName.Should().BeEmpty();
        products["box"].ManufacturerId.Should().Be("m2");
    }

    [Fact]
    public async Task AcceptRequest_Repeated_IsNotAnError()
    {
        await BuildService().SendConnectionRequestAsync("m1", "mfr", Roles.Mfr, "seller");
        var requestId = _context.ConnectionRequests.Single().Id;

        await BuildService().AcceptConnectionRequestAsync("s1", requestId);
        var again = () => BuildService().AcceptConnectionRequestAsync("s1", requestId);

        await again.Should().NotThrowAsync();
        _context.UserConnections.Should().ContainSingle();
    }

    [Fact]
    public async Task SendRequest_BothSidesAtOnce_LeavesOnePendingRequest()
    {
        // Karşı tarafın isteği, kontrol ile kayıt arasında araya girer.
        var racing = new RacingRequestRepository(new PostgresConnectionRequestRepository(_context))
        {
            BeforeSave = () => AddPendingAsync("s1", "m1")
        };

        var act = () => BuildService(requests: racing).SendConnectionRequestAsync("m1", "mfr", Roles.Mfr, "seller");

        await act.Should().ThrowAsync<ArgumentException>().WithMessage("*size zaten gelen*");
        _context.ConnectionRequests.AsNoTracking().Should().ContainSingle();
    }

    [Fact]
    public async Task AcceptRequest_RejectedMeanwhile_CreatesNoConnection()
    {
        var requestId = await AddPendingAsync("m1", "s1");
        var racing = new RacingRequestRepository(new PostgresConnectionRequestRepository(_context))
        {
            BeforeResolve = () => SetStatusAsync(requestId, ConnectionRequestStatus.Rejected)
        };

        var act = () => BuildService(requests: racing).AcceptConnectionRequestAsync("s1", requestId);

        await act.Should().ThrowAsync<ArgumentException>().WithMessage(Messages.Connection.AlreadyProcessed);
        _context.UserConnections.Should().BeEmpty();
    }

    [Fact]
    public async Task AcceptRequest_ConnectionCannotBeSaved_RequestStaysPendingAndNobodyIsNotified()
    {
        var requestId = await AddPendingAsync("m1", "s1");
        var connections = new Mock<IUserConnectionRepository>();
        connections.Setup(r => r.SaveAsync(It.IsAny<UserConnection>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("db"));
        var notifications = new Mock<INotificationService>();

        var act = () => BuildService(connections.Object, notifications: notifications.Object).AcceptConnectionRequestAsync("s1", requestId);

        await act.Should().ThrowAsync<InvalidOperationException>();
        _context.ConnectionRequests.AsNoTracking().Single().Status.Should().Be(ConnectionRequestStatus.Pending);
        notifications.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task RejectRequest_AcceptedMeanwhile_KeepsAcceptance()
    {
        var requestId = await AddPendingAsync("m1", "s1");
        var racing = new RacingRequestRepository(new PostgresConnectionRequestRepository(_context))
        {
            BeforeResolve = () => SetStatusAsync(requestId, ConnectionRequestStatus.Accepted)
        };

        var act = () => BuildService(requests: racing).RejectConnectionRequestAsync("s1", requestId);

        await act.Should().ThrowAsync<ArgumentException>().WithMessage(Messages.Connection.AlreadyProcessed);
        _context.ConnectionRequests.AsNoTracking().Single().Status.Should().Be(ConnectionRequestStatus.Accepted);
    }

    private async Task<string> AddPendingAsync(string senderId, string receiverId)
    {
        await _context.Database.ExecuteSqlAsync(
            $"INSERT INTO connection_requests (Id, SenderId, SenderUsername, ReceiverId, ReceiverUsername, Status, CreatedAt) VALUES ('r1', {senderId}, '', {receiverId}, '', 'pending', '')");
        return "r1";
    }

    private Task SetStatusAsync(string requestId, string status)
        => _context.ConnectionRequests.Where(r => r.Id == requestId).ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, status));

    [Fact]
    public async Task GetConnections_LeavesOutClosedAccounts()
    {
        await ConnectAsync("m1");
        await ConnectAsync("m2");
        _context.Users.Single(u => u.Id == "m2").DeactivatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();

        var connections = await BuildService().GetConnectionsAsync("s1");

        connections.Select(c => c.Username).Should().Equal("mfr");
    }

    /// <summary>Okuma ile yazma arasında başka bir isteğin araya girmesini canlandırır.</summary>
    private sealed class RacingRequestRepository(IConnectionRequestRepository inner) : IConnectionRequestRepository
    {
        public Func<Task> BeforeSave { get; init; } = () => Task.CompletedTask;

        public Func<Task> BeforeResolve { get; init; } = () => Task.CompletedTask;

        public Task<ConnectionRequest?> GetByIdAsync(string id) => inner.GetByIdAsync(id);

        public Task<List<ConnectionRequest>> GetIncomingPendingRequestsAsync(string receiverId) => inner.GetIncomingPendingRequestsAsync(receiverId);

        public Task<bool> HasPendingRequestAsync(string senderId, string receiverId) => inner.HasPendingRequestAsync(senderId, receiverId);

        public Task<List<ConnectionRequest>> GetSentRequestsAsync(string senderId) => inner.GetSentRequestsAsync(senderId);

        public async Task AddAsync(ConnectionRequest request)
        {
            await BeforeSave();
            await inner.AddAsync(request);
        }

        public async Task<bool> TryResolveAsync(string id, string status)
        {
            await BeforeResolve();
            return await inner.TryResolveAsync(id, status);
        }

        public Task DeleteAsync(string id) => inner.DeleteAsync(id);
    }
}
