using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using GoodTrack.API.Abstractions.Repositories;
using GoodTrack.API.Models;
using GoodTrack.API.Constants;
using GoodTrack.API.DTOs.Auth;

namespace GoodTrack.API.Infrastructure.Repositories;

public sealed class PostgresUserRepository : IUserRepository
{
    private readonly AppDbContext _context;

    public PostgresUserRepository(AppDbContext context)
    {
        _context = context;
    }

    public async Task<User?> GetByIdAsync(string id, CancellationToken cancellationToken = default)
    {
        return await _context.Users.FindAsync(new object?[] { id }, cancellationToken);
    }

    public async Task<List<User>> GetByIdsAsync(IEnumerable<string> ids, CancellationToken cancellationToken = default)
    {
        var idList = ids?.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct().ToList() ?? new List<string>();
        if (idList.Count == 0)
        {
            return new List<User>();
        }

        return await _context.Users
            .AsNoTracking()
            .Where(u => idList.Contains(u.Id))
            .ToListAsync(cancellationToken);
    }

    public async Task<User?> GetByUsernameAsync(string username, CancellationToken cancellationToken = default)
    {
        return await _context.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Username == username, cancellationToken);
    }

    public async Task<User?> GetByEmailAsync(string email, CancellationToken cancellationToken = default)
    {
        return await _context.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Email == email, cancellationToken);
    }

    public async Task<List<UserDto>> GetManufacturerSummariesAsync(CancellationToken cancellationToken = default)
    {
        // Projeksiyon: yalnız Id/Username/Role seçilir; base64 ProfilePicture/ProductImages sütunları
        // DB'den hiç okunmaz.
        return await _context.Users
            .AsNoTracking()
            .Where(u => u.Role == Roles.Mfr && u.IsVisibleToSellers && u.DeactivatedAt == null)
            .Select(u => new UserDto { Id = u.Id, Username = u.Username, Role = u.Role })
            .ToListAsync(cancellationToken);
    }

    public async Task<(List<UserProfileDto> Items, int TotalCount)> SearchManufacturersAsync(
        string? city,
        string? keyword,
        string? name,
        string? sort,
        int page,
        int pageSize,
        bool mustHaveGallery = false,
        bool mustHaveAvatar = false,
        CancellationToken cancellationToken = default)
    {
        var query = _context.Users
            .AsNoTracking()
            .Where(u => u.Role == Roles.Mfr && u.IsVisibleToSellers && u.DeactivatedAt == null);

        if (!string.IsNullOrWhiteSpace(city))
        {
            var cities = city.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(c => c.Trim().ToLower()).ToList();
            if (cities.Any())
            {
                // Filtre şehirleri lowercase; karşılaştırmada u.City de lowercase'e çevrilir ki kayıt
                // kasadan bağımsız eşleşsin ("İstanbul" ↔ "istanbul"). EF bunu SQL lower()'a çevirir.
                query = query.Where(u => cities.Contains(u.City.ToLower()));
            }
        }

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var keywords = keyword.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(k => k.Trim().ToLower()).ToList();
            if (keywords.Any())
            {
                query = query.Where(u => u.Keywords.Any(kw => keywords.Contains(kw)));
            }
        }

        if (!string.IsNullOrWhiteSpace(name))
        {
            // İsim/kullanıcı-adı araması: kasa-duyarsız kısmi eşleşme. .ToLower().Contains her iki
            // sağlayıcıda da çevrilir (Postgres lower()+position, SQLite lower()+instr).
            // ÖLÇEK NOTU: Bu kalıp indekslenemez → sequential scan. Yüzlerce üretici ölçeğinde sorun
            // değil; binlerce kayda çıkılırsa pg_trgm extension + GIN indeksi (Postgres-only, ayrı
            // migration) değerlendirilmeli.
            var term = name.Trim().ToLower();
            query = query.Where(u =>
                (u.FirstName + " " + u.LastName).ToLower().Contains(term) ||
                u.Username.ToLower().Contains(term));
        }

        if (mustHaveGallery)
        {
            query = query.Where(u => u.ProductImages != null && u.ProductImages.Count > 0);
        }

        if (mustHaveAvatar)
        {
            query = query.Where(u => !string.IsNullOrEmpty(u.ProfilePicture));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        // Sıralama: varsayılan "completeness" (galerisi + avatarı olanlar önce), "name" (A–Z), "city".
        query = sort switch
        {
            "name" => query.OrderBy(u => u.FirstName).ThenBy(u => u.LastName).ThenBy(u => u.Id),
            "city" => query.OrderBy(u => u.City).ThenBy(u => u.Id),
            _ => query
                .OrderByDescending(u => u.ProductImages.Count > 0)
                .ThenByDescending(u => u.ProfilePicture != string.Empty || u.ProfileThumbnail != string.Empty)
                .ThenBy(u => u.Id),
        };

        // Projeksiyon: ağır ProductImages galerisi SEÇİLMEZ (yalnız .Count = cardinality hesaplanır),
        // böylece base64 dizi DB'den okunmaz. Avatar thumbnail'e düşer.
        var items = await query
            .Skip((page - 1) * pageSize) // 1-tabanlı sayfalama (arşivle tutarlı): ilk sayfa page=1.
            .Take(pageSize)
            .Select(u => new UserProfileDto
            {
                Id = u.Id,
                Username = u.Username,
                Email = u.Email,
                PhoneNumber = u.PhoneNumber,
                FirstName = u.FirstName,
                LastName = u.LastName,
                Role = u.Role,
                // Dizin listesi tam avatarı ayrı taşımaz; thumbnail varsa onu, yoksa (eski kayıt) tam
                // avatara düşerek taşır. Yeni kayıtlar küçük thumbnail gönderdiğinden yük progresif azalır.
                ProfileThumbnail = u.ProfileThumbnail != string.Empty ? u.ProfileThumbnail : u.ProfilePicture,
                Address = u.Address,
                City = u.City,
                Bio = u.Bio,
                Keywords = u.Keywords,
                IsVisibleToSellers = u.IsVisibleToSellers,
                GalleryCount = u.ProductImages.Count,
            })
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    public async Task SaveAsync(User user, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(user.Id))
        {
            user.Id = Guid.NewGuid().ToString();
            await _context.Users.AddAsync(user, cancellationToken);
        }
        else
        {
            _context.Users.Update(user);
        }

        await _context.SaveChangesAsync(cancellationToken);
    }

    public Task<List<UserAdminDto>> GetAdminUsersAsync(CancellationToken cancellationToken = default)
    {
        // A seller may not have opened the credits page yet. Do not create records on read.
        var free = SubscriptionPlanCatalog.ResolveOrFree(SubscriptionPlan.Free);
        var users = from u in _context.Users.AsNoTracking()
                    where u.DeletedAt == null
                    join c in _context.UserCredits on u.Id equals c.UserId into balances
                    from credit in balances.DefaultIfEmpty()
                    select new UserAdminDto
                    {
                        Id = u.Id,
                        Username = u.Username,
                        Role = u.Role,
                        FirstName = u.FirstName,
                        LastName = u.LastName,
                        Email = u.Email,
                        PhoneNumber = u.PhoneNumber,
                        ProfilePicture = u.ProfilePicture,
                        Address = u.Address,
                        City = u.City,
                        Bio = u.Bio,
                        Keywords = u.Keywords,
                        IsVisibleToSellers = u.IsVisibleToSellers,
                        CreatedAt = u.CreatedAt,
                        IsActive = u.IsActive,
                        Plan = u.Role == Roles.Seller ? (credit == null ? free.Plan : credit.Plan) : null,
                        Credits = u.Role == Roles.Seller ? (credit == null ? free.MonthlyCredits : credit.Credits) : null
                    };
        return users.ToListAsync(cancellationToken);
    }

    public Task<User?> GetByPasswordResetTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default)
    {
        return _context.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.PasswordResetTokenHash == tokenHash, cancellationToken);
    }

    public Task<bool> IsSessionValidAsync(string userId, string role, int tokenVersion, CancellationToken cancellationToken = default)
    {
        return _context.Users
            .AsNoTracking()
            .AnyAsync(u => u.Id == userId
                && u.Role == role
                && u.TokenVersion == tokenVersion
                && u.IsActive
                && u.DeactivatedAt == null, cancellationToken);
    }

    public Task<bool> HasOpenOrdersAsync(string userId, CancellationToken cancellationToken = default)
    {
        // to_ship üretici için tamamlanmıştır; kalan tek adım satıcının kargolamasıdır.
        return _context.Products
            .AsNoTracking()
            .AnyAsync(p => p.ArchivedAt == null
                && (p.SellerId == userId || (p.ManufacturerId == userId && p.Status != OrderStatus.ToShip)), cancellationToken);
    }

    public async Task DeleteUserAsync(string id, CancellationToken cancellationToken = default)
    {
        var user = await _context.Users.FindAsync(new object?[] { id }, cancellationToken);
        if (user == null)
        {
            return;
        }

        // User'a FK cascade'i OLMAYAN kişisel kayıtlar uygulama seviyesinde temizlenir (orphan bırakma).
        _context.CatalogProducts.RemoveRange(
            await _context.CatalogProducts.Where(c => c.SellerId == id).ToListAsync(cancellationToken));
        _context.UserConnections.RemoveRange(
            await _context.UserConnections.Where(uc => uc.SellerId == id || uc.ManufacturerId == id).ToListAsync(cancellationToken));
        _context.ConnectionRequests.RemoveRange(
            await _context.ConnectionRequests.Where(r => r.SenderId == id || r.ReceiverId == id).ToListAsync(cancellationToken));
        _context.ExtraFieldDefs.RemoveRange(
            await _context.ExtraFieldDefs.Where(f => f.CreatedBy == id).ToListAsync(cancellationToken));
        _context.Feedbacks.RemoveRange(
            await _context.Feedbacks.Where(f => f.UserId == id).ToListAsync(cancellationToken));

        // Başka satıcının kataloğu silinmez; yalnız üretici ataması boşalır, satıcı yenisini seçer.
        var assignedCatalog = await _context.CatalogProducts
            .Where(c => c.ManufacturerId == id && c.SellerId != id)
            .ToListAsync(cancellationToken);
        foreach (var item in assignedCatalog)
        {
            item.ManufacturerId = string.Empty;
            item.ManufacturerName = string.Empty;
        }

        var orders = await _context.Products
            .Where(p => p.SellerId == id || p.ManufacturerId == id)
            .ToListAsync(cancellationToken);
        if (orders.Count == 0)
        {
            _context.Users.Remove(user); // EtsyConnection / EtsyOAuthState / HiddenEtsyListing / UserCredit / CreditTransaction / SkippedEtsyOrder FK cascade ile silinir.
        }
        else
        {
            var alias = DeletedUserAlias(id);
            foreach (var order in orders)
            {
                AnonymizeOrder(order, id, alias);
            }

            AnonymizeUser(user, alias);
            _context.EtsyConnections.RemoveRange(
                await _context.EtsyConnections.Where(c => c.UserId == id).ToListAsync(cancellationToken));
            _context.EtsyOAuthStates.RemoveRange(
                await _context.EtsyOAuthStates.Where(s => s.UserId == id).ToListAsync(cancellationToken));
            _context.HiddenEtsyListings.RemoveRange(
                await _context.HiddenEtsyListings.Where(h => h.SellerId == id).ToListAsync(cancellationToken));
            _context.UserCredits.RemoveRange(
                await _context.UserCredits.Where(c => c.UserId == id).ToListAsync(cancellationToken));
            _context.CreditTransactions.RemoveRange(
                await _context.CreditTransactions.Where(t => t.UserId == id).ToListAsync(cancellationToken));
            _context.SkippedEtsyOrders.RemoveRange(
                await _context.SkippedEtsyOrders.Where(s => s.SellerId == id).ToListAsync(cancellationToken));
        }

        await _context.SaveChangesAsync(cancellationToken); // tek transaction (atomik)
    }

    /// <summary>Kayıt kuralı en çok 15 karakter ve tire yasağı içerdiğinden takma ad gerçek bir kullanıcı adıyla çakışamaz.</summary>
    private static string DeletedUserAlias(string id) => $"silinen-{id}";

    private static void AnonymizeOrder(Product order, string userId, string alias)
    {
        if (order.SellerId == userId)
        {
            order.SellerName = alias;
            order.CustomerName = null;
            order.ShippingAddress = null;
        }

        if (order.ManufacturerId == userId)
        {
            order.ManufacturerName = alias;
        }

        // Yeni liste atanır: jsonb değişikliği referans değişimiyle algılanır.
        order.Logs = order.Logs?.Select(log => new OrderLog
        {
            Timestamp = log.Timestamp,
            Status = log.Status,
            Message = log.Message,
            UserId = log.UserId,
            UserName = log.UserId == userId ? alias : log.UserName
        }).ToList() ?? new List<OrderLog>();
    }

    private static void AnonymizeUser(User user, string alias)
    {
        user.Username = alias;
        user.Email = $"{alias}@deleted.invalid";
        user.PasswordHash = string.Empty;
        user.FirstName = string.Empty;
        user.LastName = string.Empty;
        user.PhoneNumber = string.Empty;
        user.ProfilePicture = string.Empty;
        user.ProfileThumbnail = string.Empty;
        user.Address = string.Empty;
        user.City = string.Empty;
        user.Bio = string.Empty;
        user.ProductImages = new List<string>();
        user.Keywords = new List<string>();
        user.IsVisibleToSellers = false;
        user.IsActive = false;
        user.DeletedAt = DateTime.UtcNow;
        user.DeactivatedAt ??= user.DeletedAt;
        user.RefreshToken = string.Empty;
        user.RefreshTokenExpiryTime = null;
        user.PasswordResetTokenHash = null;
        user.PasswordResetExpiresAt = null;
        user.TokenVersion++;
    }
}
