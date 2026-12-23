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
using Moq;
using Xunit;

namespace GoodTrack.API.Tests;

/// <summary>Bir sekme açıldığında yalnız o sekmede görünen siparişler okundu sayılmalıdır.</summary>
public sealed class ReadStatusTests : System.IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _context;

    public ReadStatusTests()
    {
        _connection.Open();
        _context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options, Mock.Of<IHttpContextAccessor>());
        _context.Database.EnsureCreated();
        _context.Products.AddRange(Order("yeni", OrderStatus.Awaiting), Order("duzeltilen", OrderStatus.Corrected));
        _context.SaveChanges();
    }

    [Fact]
    public async Task ManufacturerAwaitingTab_KeepsCorrectedOrdersUnread()
    {
        await new PostgresProductRepository(_context).MarkProductsAsReadAsync("mfr", Roles.Mfr, OrderStatus.Awaiting);

        var read = await _context.Products.AsNoTracking().Where(p => p.IsReadByMfr).Select(p => p.Id).ToListAsync();
        read.Should().Equal("yeni");
    }

    [Fact]
    public async Task SellerAwaitingTab_ShowsBothAndMarksBoth()
    {
        await new PostgresProductRepository(_context).MarkProductsAsReadAsync("seller", Roles.Seller, OrderStatus.Awaiting);

        (await _context.Products.AsNoTracking().CountAsync(p => p.IsReadBySeller)).Should().Be(2);
    }

    private static Product Order(string id, string status) => new()
    {
        Id = id,
        Code = id,
        SellerId = "seller",
        ManufacturerId = "mfr",
        Status = status,
        IsReadBySeller = false,
        IsReadByMfr = false
    };

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }
}
