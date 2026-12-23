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
using Microsoft.EntityFrameworkCore.Diagnostics;
using Moq;
using Xunit;

namespace GoodTrack.API.Tests;

/// <summary>Sipariş fotoğrafı yüzlerce KB'tır; değişmediyse durum geçişinde veritabanına yeniden yazılmamalıdır.</summary>
public sealed class OrderSaveTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly List<string> _commands = new();
    private readonly AppDbContext _context;
    private readonly PostgresProductRepository _repository;

    public OrderSaveTests()
    {
        _connection.Open();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .LogTo(_commands.Add, new[] { RelationalEventId.CommandExecuting })
            .Options;
        _context = new AppDbContext(options, Mock.Of<IHttpContextAccessor>());
        _context.Database.EnsureCreated();
        _context.Products.Add(new Product
        {
            Id = "o1",
            Code = "X",
            SellerId = "seller",
            ManufacturerId = "mfr",
            Status = OrderStatus.Awaiting,
            Image = "tam",
            ThumbnailImage = "kucuk",
            DefectImage = "kusur",
            CreatedAt = DateTime.UtcNow
        });
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        _repository = new PostgresProductRepository(_context);
    }

    [Fact]
    public async Task StatusChange_DoesNotRewriteImages()
    {
        var order = await _repository.GetByIdAsync("o1");
        order!.Status = OrderStatus.Production;
        _commands.Clear();

        await _repository.SaveAsync(order);

        _commands.Should().ContainSingle(sql => sql.Contains("UPDATE \"products\"")).Which.Should().NotContain("Image");
    }

    [Fact]
    public async Task StatusChange_KeepsImagesAndSavesTheLogAddedInPlace()
    {
        var order = await _repository.GetByIdAsync("o1");
        order!.Status = OrderStatus.Production;
        order.Logs.Add(new OrderLog { Message = "Üretime alındı." });

        await _repository.SaveAsync(order);

        var saved = await SavedOrderAsync();
        saved.Status.Should().Be(OrderStatus.Production);
        saved.Logs.Select(log => log.Message).Should().Equal("Üretime alındı.");
        new[] { saved.Image, saved.ThumbnailImage, saved.DefectImage }.Should().Equal("tam", "kucuk", "kusur");
    }

    [Fact]
    public async Task ChangedImages_AreSaved()
    {
        var order = await _repository.GetByIdAsync("o1");
        order!.Image = "yeni";
        order.ThumbnailImage = null;

        await _repository.SaveAsync(order);

        var saved = await SavedOrderAsync();
        new[] { saved.Image, saved.ThumbnailImage, saved.DefectImage }.Should().Equal("yeni", null, "kusur");
    }

    [Fact]
    public async Task UntrackedOrder_SavesItsImagesToo()
    {
        var order = await SavedOrderAsync();
        order.Image = "yeni";

        await _repository.SaveAsync(order);

        (await SavedOrderAsync()).Image.Should().Be("yeni");
    }

    private Task<Product> SavedOrderAsync() => _context.Products.AsNoTracking().SingleAsync();

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }
}
