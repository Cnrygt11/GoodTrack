using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using GoodTrack.API.Abstractions.Repositories;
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

/// <summary>Sipariş sekmelerinin sunucuda sayfalanması, aranması ve sayılması.</summary>
public sealed class ActiveOrderPageTests : IDisposable
{
    private static readonly DateTime Start = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _context;
    private readonly PostgresProductRepository _repository;

    public ActiveOrderPageTests()
    {
        _connection.Open();
        _context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options, Mock.Of<IHttpContextAccessor>());
        _context.Database.EnsureCreated();
        _repository = new PostgresProductRepository(_context);
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private async Task AddAsync(string id, string status, int day = 0, Action<Product>? change = null)
    {
        var order = new Product { Id = id, Code = id, SellerId = "s", ManufacturerId = "m", Status = status, CreatedAt = Start.AddDays(day), IsReadBySeller = true, IsReadByMfr = true };
        change?.Invoke(order);
        _context.Products.Add(order);
        await _context.SaveChangesAsync();
    }

    private Task<(List<DTOs.Product.ProductResponseDto> Items, int TotalCount)> PageAsync(
        string tab, int page = 1, int pageSize = 20, string? search = null, bool descending = true, bool asSeller = true)
        => _repository.GetActivePageAsync(new ActiveOrderQuery(asSeller ? "s" : "m", asSeller, tab, search, descending, page, pageSize));

    [Fact]
    public async Task Pages_SameDate_NeverRepeatOrSkipOrders()
    {
        for (var i = 0; i < 7; i++) await AddAsync($"o{i}", OrderStatus.Production);

        var ids = new List<string>();
        for (var page = 1; page <= 3; page++)
        {
            var result = await PageAsync(OrderStatus.Production, page, pageSize: 3);
            result.TotalCount.Should().Be(7);
            ids.AddRange(result.Items.Select(o => o.Id));
        }

        ids.Should().OnlyHaveUniqueItems().And.HaveCount(7);
    }

    [Theory]
    [InlineData(true, "new", "old")]
    [InlineData(false, "old", "new")]
    public async Task Page_SortsByDate(bool descending, params string[] expected)
    {
        await AddAsync("old", OrderStatus.Awaiting, day: 1);
        await AddAsync("new", OrderStatus.Awaiting, day: 2);

        (await PageAsync(OrderStatus.Awaiting, descending: descending)).Items.Select(o => o.Id).Should().Equal(expected);
        (await PageAsync(OrderStatus.Awaiting, descending: descending, pageSize: 1, page: 2, search: null)).Items.Single().Id.Should().Be(expected[1]);
    }

    [Theory]
    [InlineData("ISTANBUL")]
    [InlineData("ıstanbul")]
    [InlineData("  İstanbul ")]
    [InlineData("4401")]
    [InlineData("gümüş")]
    public async Task Search_IgnoresCaseAndAccents_InEveryListedField(string search)
    {
        await AddAsync("match", OrderStatus.Awaiting, change: o =>
        {
            o.Text = "İstanbul kolye";
            o.EtsyReceiptId = 4401;
            o.Extras = new Dictionary<string, ExtraValue> { ["x"] = new() { Name = "Renk", Value = "Gumus" } };
        });
        await AddAsync("other", OrderStatus.Awaiting);

        var result = await PageAsync(OrderStatus.Awaiting, search: search);

        result.Items.Select(o => o.Id).Should().Equal("match");
        result.TotalCount.Should().Be(1);
    }

    [Fact]
    public async Task Search_ManufacturerCannotProbeCustomerName()
    {
        await AddAsync("order", OrderStatus.Awaiting, change: o => o.CustomerName = "Ayşe Yılmaz");

        (await PageAsync(OrderStatus.Awaiting, search: "ayse")).TotalCount.Should().Be(1);
        (await PageAsync(OrderStatus.Awaiting, search: "ayse", asSeller: false)).TotalCount.Should().Be(0);
    }

    [Fact]
    public async Task Tabs_FollowTheRoleAndLeaveClosedOrdersToTheArchive()
    {
        await AddAsync("fixed", OrderStatus.Corrected);
        await AddAsync("ready", OrderStatus.ToShip);
        await AddAsync("missing", OrderStatus.Missing);
        await AddAsync("sent", OrderStatus.Shipped, change: o => o.ArchivedAt = Start);
        await AddAsync("sentLongAgo", OrderStatus.Shipped);

        (await PageAsync(OrderStatus.Awaiting)).Items.Select(o => o.Id).Should().Equal("fixed");
        (await PageAsync(OrderStatus.Awaiting, asSeller: false)).Items.Should().BeEmpty();
        (await PageAsync(OrderStatus.Defective)).Items.Select(o => o.Id).Should().Equal("missing");
        (await PageAsync(OrderStatus.ToShip)).TotalCount.Should().Be(1);
        (await PageAsync(OrderStatus.ToShip, asSeller: false)).TotalCount.Should().Be(0);
        (await PageAsync(OrderStatus.Shipped)).TotalCount.Should().Be(0);

        // Arşiv tarihi olmayan eski kargolar hiçbir listede görünmüyordu.
        (await _repository.GetArchivedSummariesPageAsync("s", true, 1, 20)).Items.Select(o => o.Id).Should().BeEquivalentTo("sent", "sentLongAgo");
        (await _repository.GetArchivedSummariesPageAsync("m", false, 1, 20)).Items.Select(o => o.Id).Should().BeEquivalentTo("sent", "sentLongAgo", "ready");
    }

    [Theory]
    [InlineData("sent", true, false)]
    [InlineData("ready", true, true)]
    [InlineData("ready", false, false)]
    public async Task Summary_ReturnsOnlyOrdersOfTheActiveList(string id, bool asSeller, bool isListed)
    {
        await AddAsync("sent", OrderStatus.Shipped, change: o => o.ArchivedAt = Start);
        await AddAsync("ready", OrderStatus.ToShip);

        var summary = await _repository.GetSummaryAsync(id, asSeller ? "s" : "m", asSeller);

        (summary != null).Should().Be(isListed);
    }

    [Fact]
    public async Task Counts_GroupUnreadByTab()
    {
        await AddAsync("a", OrderStatus.Awaiting, change: o => o.IsReadBySeller = false);
        await AddAsync("b", OrderStatus.Corrected, change: o => o.IsReadBySeller = false);
        await AddAsync("c", OrderStatus.Production);
        await AddAsync("d", OrderStatus.ToShip, change: o => o.IsReadByMfr = false);
        await AddAsync("e", OrderStatus.Shipped, change: o => { o.ArchivedAt = Start; o.IsReadBySeller = false; });

        var seller = await _repository.GetActiveCountsAsync("s", asSeller: true);
        var mfr = await _repository.GetActiveCountsAsync("m", asSeller: false);

        seller.Total.Should().Be(4);
        seller.Unread.Should().BeEquivalentTo(new Dictionary<string, int> { [OrderStatus.Awaiting] = 2 });
        mfr.Total.Should().Be(3);
        mfr.Unread.Should().BeEmpty();
    }

    [Fact]
    public async Task MarkAsRead_ReturnsOnlyTheOrdersItMarked()
    {
        await AddAsync("unread", OrderStatus.Awaiting, change: o => o.IsReadBySeller = false);
        await AddAsync("read", OrderStatus.Awaiting);

        (await _repository.MarkProductsAsReadAsync("s", Roles.Seller, OrderStatus.Awaiting)).Should().Equal("unread");
        (await _repository.MarkProductsAsReadAsync("s", Roles.Seller, OrderStatus.Awaiting)).Should().BeEmpty();
    }
}
