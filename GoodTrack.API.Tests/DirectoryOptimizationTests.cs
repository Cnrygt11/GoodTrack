using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using GoodTrack.API.Abstractions.Repositories;
using GoodTrack.API.Abstractions.Services;
using GoodTrack.API.Constants;
using GoodTrack.API.DTOs.Auth;
using GoodTrack.API.Infrastructure;
using GoodTrack.API.Infrastructure.Repositories;
using GoodTrack.API.Models;
using GoodTrack.API.Services;

namespace GoodTrack.API.Tests;

/// <summary>
/// Üretici dizini optimizasyonları: arama projeksiyonu galeriyi hariç tutar + sayı döner (Bulgu 2),
/// talep üzerine galeri uç noktası yetkilendirmesi (Bulgu 2), özet projeksiyonu (Bulgu 4) ve
/// şehir filtresi büyük/küçük harf duyarsızlığı (Bulgu 5).
/// </summary>
public class DirectoryOptimizationTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext _context;
    private readonly PostgresUserRepository _repository;
    private readonly ProfileService _profileService;

    public DirectoryOptimizationTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        var httpContextAccessorMock = new Mock<Microsoft.AspNetCore.Http.IHttpContextAccessor>();
        _context = new AppDbContext(options, httpContextAccessorMock.Object);
        _context.Database.EnsureCreated();

        _repository = new PostgresUserRepository(_context);
        _profileService = new ProfileService(
            _repository,
            Mock.Of<IImageStorageService>(),
            Mock.Of<IEtsyConnectionRepository>(),
            Mock.Of<IPasswordHasher<User>>(),
            Mock.Of<ILogger<ProfileService>>());
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Close();
        _connection.Dispose();
    }

    private User NewMfr(string id, string username, bool visible = true)
    {
        return new User
        {
            Id = id,
            Username = username,
            Email = username + "@test.com",
            PasswordHash = "x",
            Role = Roles.Mfr,
            City = "Bursa",
            IsVisibleToSellers = visible,
            ProfilePicture = "avatar-" + id,
            ProductImages = new List<string> { "img1", "img2", "img3" },
        };
    }

    [Fact]
    public async Task Search_ExcludesGalleryButKeepsCountAndAvatar()
    {
        _context.Users.Add(NewMfr("m1", "mfr_one"));
        await _context.SaveChangesAsync();

        var (items, total) = await _repository.SearchManufacturersAsync(null, null, null, null, 1, 10);

        var item = items.Single();
        item.Id.Should().Be("m1");
        // Avatar listede thumbnail alanından gelir (thumbnail yoksa tam avatara düşer).
        item.ProfileThumbnail.Should().Be("avatar-m1");
        item.ProductImages.Should().BeEmpty();          // galeri listede taşınmaz
        item.GalleryCount.Should().Be(3);               // yalnız sayı gelir
        total.Should().Be(1);
    }

    [Fact]
    public async Task Search_CityFilter_IsCaseInsensitive()
    {
        _context.Users.Add(NewMfr("m1", "mfr_one")); // City = "Bursa"
        await _context.SaveChangesAsync();

        var (items, _) = await _repository.SearchManufacturersAsync("bursa", null, null, null, 1, 10);

        items.Should().ContainSingle(i => i.Id == "m1");
    }

    [Fact]
    public async Task Search_NameFilter_MatchesPartialCaseInsensitive()
    {
        var mfr = NewMfr("m1", "acme_mfr");
        mfr.FirstName = "Ahmet";
        mfr.LastName = "Yılmaz";
        _context.Users.Add(mfr);
        _context.Users.Add(NewMfr("m2", "other_mfr"));
        await _context.SaveChangesAsync();

        // İsim parçası (kasa-duyarsız)
        var (byName, _) = await _repository.SearchManufacturersAsync(null, null, "ahm", null, 1, 10);
        byName.Should().ContainSingle(i => i.Id == "m1");

        // Kullanıcı adı parçası
        var (byUsername, _) = await _repository.SearchManufacturersAsync(null, null, "acme", null, 1, 10);
        byUsername.Should().ContainSingle(i => i.Id == "m1");
    }

    [Fact]
    public async Task Search_Offset_ReturnsCorrectPageAndTotal()
    {
        for (var i = 0; i < 5; i++)
        {
            _context.Users.Add(NewMfr($"m{i}", $"mfr_{i}"));
        }
        await _context.SaveChangesAsync();

        // Sayfalama 1-tabanlı: page 1 ilk sayfa, page 2 ikinci sayfa (çakışmasız).
        var (page1, total) = await _repository.SearchManufacturersAsync(null, null, null, "name", 1, 2);
        var (page2, _) = await _repository.SearchManufacturersAsync(null, null, null, "name", 2, 2);

        total.Should().Be(5);
        page1.Should().HaveCount(2);
        page2.Should().HaveCount(2);
        page1.Select(i => i.Id).Should().NotIntersectWith(page2.Select(i => i.Id));
    }

    [Fact]
    public async Task GetManufacturerGallery_ReturnsImages_ForVisibleManufacturer()
    {
        _context.Users.Add(NewMfr("m1", "mfr_one"));
        await _context.SaveChangesAsync();

        var gallery = await _profileService.GetManufacturerGalleryAsync("m1");

        gallery.Should().BeEquivalentTo(new[] { "img1", "img2", "img3" });
    }

    [Fact]
    public async Task GetManufacturerGallery_Throws_ForHiddenManufacturer()
    {
        _context.Users.Add(NewMfr("hidden", "hidden_mfr", visible: false));
        await _context.SaveChangesAsync();

        await FluentActions
            .Awaiting(() => _profileService.GetManufacturerGalleryAsync("hidden"))
            .Should().ThrowAsync<KeyNotFoundException>();
    }

    [Theory]
    [InlineData("İstanbul", "İstanbul")]
    [InlineData("İzmir", "İzmir")]
    [InlineData("Iğdır", "Iğdır")]
    [InlineData("Şanlıurfa", "Şanlıurfa")]
    [InlineData("iğdır", "Iğdır")] // eski kayıtlar küçük harfle saklandı
    [InlineData("şanlıurfa", "Şanlıurfa")]
    public async Task Search_CityFilter_FindsCitiesWithTurkishLetters(string stored, string searched)
    {
        var mfr = NewMfr("m1", "mfr_one");
        mfr.City = stored;
        _context.Users.Add(mfr);
        await _context.SaveChangesAsync();

        var (items, _) = await _repository.SearchManufacturersAsync(searched, null, null, null, 1, 10);

        items.Should().ContainSingle(i => i.Id == "m1");
    }

    [Fact]
    public async Task UpdateProfile_KeepsCityAsChosen()
    {
        _context.Users.Add(NewMfr("m1", "mfr_one"));
        await _context.SaveChangesAsync();

        await _profileService.UpdateProfileAsync("m1", new UserProfileDto { FirstName = "Ali", LastName = "Usta", City = " Şanlıurfa " });

        (await _profileService.GetProfileAsync("m1")).City.Should().Be("Şanlıurfa");
    }

    [Theory]
    [InlineData("irem")]
    [InlineData("İREM")]
    [InlineData("IŞIK")]
    [InlineData("ışık")]
    [InlineData("İrem Işık")]
    public async Task Search_NameFilter_IgnoresTurkishDottedAndDotlessI(string term)
    {
        var mfr = NewMfr("m1", "mfr_one");
        mfr.FirstName = "İrem";
        mfr.LastName = "Işık";
        _context.Users.Add(mfr);
        await _context.SaveChangesAsync();

        // SQLite lower() yalnız ASCII çevirir; "Ş" içeren terimler bu yüzden kasası aynıyken denenir.
        var (items, _) = await _repository.SearchManufacturersAsync(null, null, term.Replace('Ş', 'ş'), null, 1, 10);

        items.Should().ContainSingle(i => i.Id == "m1");
    }
}
