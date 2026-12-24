using System;
using System.Collections.Generic;
using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Security.Claims;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using GoodTrack.API.Abstractions.Repositories;
using GoodTrack.API.Abstractions.Services;
using GoodTrack.API.Configuration;
using GoodTrack.API.DTOs.Auth;
using GoodTrack.API.Models;
using GoodTrack.API.Constants;

namespace GoodTrack.API.Services;

public sealed class AuthService : IAuthService
{
    private readonly IUserRepository _userRepository;
    private readonly IPasswordHasher<User> _passwordHasher;
    private readonly IEtsyConnectionRepository _etsyConnectionRepository;
    private readonly IConfiguration _configuration;
    private readonly ILogger<AuthService> _logger;

    public AuthService(
        IUserRepository userRepository,
        IPasswordHasher<User> passwordHasher,
        IEtsyConnectionRepository etsyConnectionRepository,
        IConfiguration configuration,
        ILogger<AuthService> logger)
    {
        _userRepository = userRepository;
        _passwordHasher = passwordHasher;
        _etsyConnectionRepository = etsyConnectionRepository;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task<LoginResponse> LoginAsync(LoginRequest request)
    {
        if (request == null || string.IsNullOrWhiteSpace(request.Username) || string.IsNullOrWhiteSpace(request.Password))
        {
            throw new ArgumentException("Kullanıcı adı ve şifre zorunludur!");
        }

        var usernameClean = request.Username.Trim().ToLower();
        var user = await _userRepository.GetByUsernameAsync(usernameClean);
        if (user == null)
        {
            throw new UnauthorizedAccessException(Messages.Auth.InvalidCredentials);
        }

        var verificationResult = _passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);
        if (verificationResult == PasswordVerificationResult.Failed)
        {
            throw new UnauthorizedAccessException(Messages.Auth.InvalidCredentials);
        }

        // Şifre doğrulanmadan söylenmez; hesabın durumu başkasına açıklanmaz.
        if (!user.IsActive)
        {
            throw new UnauthorizedAccessException(Messages.Auth.AccountInactive);
        }

        // Deaktive (soft-delete) hesap, doğru şifreyle girişte otomatik reaktive olur.
        // Deaktivasyonda pasifleştirilen Etsy bağlantıları da geri açılır.
        if (user.DeactivatedAt != null)
        {
            user.DeactivatedAt = null;
            var connections = await _etsyConnectionRepository.GetAllForUserAsync(user.Id);
            foreach (var connection in connections)
            {
                connection.IsActive = true;
            }
            await _etsyConnectionRepository.SaveChangesAsync();
            _logger.LogInformation("User {UserId} reactivated their account on login.", user.Id);
        }

        return await IssueSessionAsync(user);
    }

    /// <summary>Bu cihaz için yeni oturum açar ve kullanıcıyı (bekleyen değişiklikleriyle) kaydeder.</summary>
    private Task<LoginResponse> IssueSessionAsync(User user)
    {
        var refreshToken = GenerateRefreshToken();
        RefreshSessions.Open(user, HashToken(refreshToken), DateTime.UtcNow.Add(AuthTokenDefaults.RefreshTokenLifetime));
        return SaveSessionAsync(user, refreshToken);
    }

    private async Task<LoginResponse> SaveSessionAsync(User user, string refreshToken)
    {
        await _userRepository.SaveAsync(user);

        return new LoginResponse
        {
            Token = GenerateJwtToken(user),
            RefreshToken = refreshToken,
            Username = user.Username,
            Role = user.Role,
            UserId = user.Id
        };
    }

    public async Task RegisterAsync(RegisterRequest request)
    {
        if (request == null ||
            string.IsNullOrWhiteSpace(request.Username) ||
            string.IsNullOrWhiteSpace(request.Password) ||
            string.IsNullOrWhiteSpace(request.Email) ||
            string.IsNullOrWhiteSpace(request.PhoneNumber) ||
            string.IsNullOrWhiteSpace(request.FirstName) ||
            string.IsNullOrWhiteSpace(request.LastName))
        {
            throw new ArgumentException("Lütfen tüm alanları doldurun!");
        }

        var usernameClean = request.Username.Trim().ToLower();
        var emailClean = request.Email.Trim().ToLower();

        // 1. Username Regex (a-z, 0-9, underscore; 3-15 chars)
        if (!ValidationPatterns.Username().IsMatch(usernameClean))
        {
            throw new ArgumentException("Kullanıcı adı sadece İngilizce küçük harfler, rakamlar ve alt çizgi (_) içerebilir, 3-15 karakter uzunluğunda olmalıdır!");
        }

        // 2. Email Validation
        if (!ValidationPatterns.Email().IsMatch(emailClean))
        {
            throw new ArgumentException(Messages.Auth.InvalidEmailFormat);
        }

        // 2.5 Phone Number Validation
        var phoneClean = request.PhoneNumber.Trim();
        if (!ValidationPatterns.Phone().IsMatch(phoneClean))
        {
            throw new ArgumentException("Geçersiz telefon numarası formatı! (En az 10 karakter olmalı ve sadece rakam, boşluk, +, -, () içerebilir)");
        }

        // 3. Password Policy (8-20 chars, with complexity)
        ValidatePasswordStrength(request.Password, "Şifre");

        if (request.Password != request.ConfirmPassword)
        {
            throw new ArgumentException("Şifreler eşleşmiyor!");
        }

        // Admin rolü herkese açık kayıttan alınamaz; yalnız mevcut bir admin atayabilir (PromoteToAdminAsync).
        if (request.Role != Roles.Seller && request.Role != Roles.Mfr)
        {
            throw new ArgumentException("Geçersiz rol! Sadece 'seller' veya 'mfr' olabilir.");
        }

        await EnsureAccountIsFreeAsync(usernameClean, emailClean);

        var user = new User
        {
            Username = usernameClean,
            Email = emailClean,
            PhoneNumber = phoneClean,
            FirstName = request.FirstName.Trim(),
            LastName = request.LastName.Trim(),
            Role = request.Role,
            CreatedAt = DateTime.UtcNow.ToString("o"),
            IsActive = true
        };

        user.PasswordHash = _passwordHasher.HashPassword(user, request.Password);

        try
        {
            await _userRepository.SaveAsync(user);
        }
        catch (DbUpdateException)
        {
            // Kontrol ile kayıt arasında aynı ad veya e-posta alınmış olabilir (unique index). Başka bir hata yutulmaz.
            await EnsureAccountIsFreeAsync(usernameClean, emailClean);
            throw;
        }
    }

    private async Task EnsureAccountIsFreeAsync(string username, string email)
    {
        if (await _userRepository.GetByUsernameAsync(username) != null)
        {
            throw new ArgumentException(Messages.Auth.UsernameInUse);
        }

        if (await _userRepository.GetByEmailAsync(email) != null)
        {
            throw new ArgumentException(Messages.Auth.EmailInUse);
        }
    }

    public async Task<bool> VerifyPasswordAsync(string userId, string password)
    {
        var user = await _userRepository.GetByIdAsync(userId);
        if (user == null)
        {
            throw new KeyNotFoundException(Messages.Auth.UserNotFound);
        }

        var verificationResult = _passwordHasher.VerifyHashedPassword(user, user.PasswordHash, password);
        return verificationResult != PasswordVerificationResult.Failed;
    }

    public async Task<LoginResponse> ChangePasswordAsync(string userId, string oldPassword, string newPassword, string confirmNewPassword)
    {
        if (string.IsNullOrWhiteSpace(oldPassword) || string.IsNullOrWhiteSpace(newPassword) || string.IsNullOrWhiteSpace(confirmNewPassword))
        {
            throw new ArgumentException("Tüm alanlar doldurulmalıdır!");
        }

        ValidatePasswordStrength(newPassword, "Yeni şifre");

        if (newPassword != confirmNewPassword)
        {
            throw new ArgumentException("Yeni şifreler eşleşmiyor!");
        }

        var user = await _userRepository.GetByIdAsync(userId);
        if (user == null)
        {
            throw new KeyNotFoundException(Messages.Auth.UserNotFound);
        }

        var verificationResult = _passwordHasher.VerifyHashedPassword(user, user.PasswordHash, oldPassword);
        if (verificationResult == PasswordVerificationResult.Failed)
        {
            throw new ArgumentException("Mevcut şifreniz hatalı!");
        }

        user.PasswordHash = _passwordHasher.HashPassword(user, newPassword);
        // Önceki tüm access token'lar geçersiz kalır; bekleyen sıfırlama bağlantısı da iptal olur.
        user.TokenVersion++;
        user.PasswordResetTokenHash = null;
        user.PasswordResetExpiresAt = null;
        RefreshSessions.CloseAll(user);
        return await IssueSessionAsync(user);
    }

    public async Task<LoginResponse> RefreshTokenAsync(TokenRefreshRequest request)
    {
        if (request == null || string.IsNullOrWhiteSpace(request.Token) || string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            throw new ArgumentException("Token ve Refresh Token zorunludur!");
        }

        var userId = ReadUserIdFromExpiredToken(request.Token);
        var user = await _userRepository.GetByIdAsync(userId);
        if (user == null)
        {
            throw new UnauthorizedAccessException("Kullanıcı bulunamadı / User not found");
        }

        // Sayfa yenileme sürerken yeniden açılırsa veya iki cihaz birlikte yenilerse kayıt bu arada değişir; güncel kayıtla
        // yeniden denenir.
        const int maxAttempts = 3;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await RenewSessionAsync(user, request.RefreshToken);
            }
            catch (DbUpdateConcurrencyException ex) when (attempt < maxAttempts)
            {
                foreach (var entry in ex.Entries)
                {
                    await entry.ReloadAsync();
                }
            }
        }
    }

    /// <summary>Süresi dolmuş olabilen token'ın sahibini döner; imza yine doğrulanır.</summary>
    private string ReadUserIdFromExpiredToken(string token)
    {
        ClaimsPrincipal principal;
        try
        {
            principal = GetPrincipalFromExpiredToken(token);
        }
        catch (Exception ex)
        {
            throw new SecurityTokenException("Geçersiz access token / Invalid access token", ex);
        }

        var userId = principal.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return string.IsNullOrEmpty(userId)
            ? throw new SecurityTokenException("Token geçersiz kullanıcı kimliği içeriyor / Token contains invalid user identity")
            : userId;
    }

    private Task<LoginResponse> RenewSessionAsync(User user, string refreshToken)
    {
        if (!user.IsActive || user.DeactivatedAt != null)
        {
            throw new UnauthorizedAccessException(Messages.Auth.Unauthorized);
        }

        var nextToken = NextRefreshToken(refreshToken);
        var expiresAt = DateTime.UtcNow.Add(AuthTokenDefaults.RefreshTokenLifetime);
        if (!RefreshSessions.Renew(user, HashToken(refreshToken), HashToken(nextToken), expiresAt))
        {
            throw new UnauthorizedAccessException("Geçersiz veya süresi dolmuş refresh token / Invalid or expired refresh token");
        }

        return SaveSessionAsync(user, nextToken);
    }

    public Task LogoutExpiredSessionAsync(string token, string refreshToken)
        => LogoutAsync(ReadUserIdFromExpiredToken(token), refreshToken);

    public async Task LogoutAsync(string userId, string? refreshToken = null)
    {
        var user = await _userRepository.GetByIdAsync(userId);
        if (user == null)
        {
            throw new KeyNotFoundException(Messages.Auth.UserNotFound);
        }

        // Cihaz belliyse yalnız onun oturumu kapanır; diğer cihazlara dokunulmaz.
        if (string.IsNullOrEmpty(refreshToken))
        {
            RefreshSessions.CloseAll(user);
        }
        else if (!RefreshSessions.Close(user, HashToken(refreshToken))
                 && !RefreshSessions.Close(user, HashToken(NextRefreshToken(refreshToken))))
        {
            return;
        }

        await _userRepository.SaveAsync(user);
    }

    public async Task<string> PromoteToAdminAsync(string userId)
    {
        var user = await _userRepository.GetByIdAsync(userId);
        if (user == null)
        {
            throw new KeyNotFoundException(Messages.Auth.UserNotFound);
        }

        if (user.Role == Roles.Admin)
        {
            throw new BusinessRuleException("Bu kullanıcı zaten yönetici.");
        }

        if (!user.IsActive || user.DeactivatedAt != null)
        {
            throw new BusinessRuleException("Yalnızca aktif hesaplar yönetici yapılabilir.");
        }

        if (await _userRepository.HasOpenOrdersAsync(userId))
        {
            throw new BusinessRuleException(Messages.Admin.UserHasOpenOrders);
        }

        // Yönetici ticaretin tarafı olamaz: eski bağlantıları kalırsa karşı taraf ona hâlâ sipariş gönderebilir,
        // Etsy bağlantısı açık kalırsa da arka planda sipariş gelmeye devam ederdi.
        await _userRepository.RemoveTradeRelationsAsync(userId);
        foreach (var connection in await _etsyConnectionRepository.GetAllForUserAsync(userId))
        {
            connection.IsActive = false;
        }

        user.Role = Roles.Admin;
        user.TokenVersion++;
        // Eski rolü taşıyan oturum yenilenemesin; yeni rol bir sonraki girişte geçerli olur.
        RefreshSessions.CloseAll(user);
        await _userRepository.SaveAsync(user);
        return user.Username;
    }

    private string GenerateJwtToken(User user)
    {
        var jwtKey = JwtSettings.ResolveKey(_configuration);
        var issuer = JwtSettings.ResolveIssuer(_configuration);
        var audience = JwtSettings.ResolveAudience(_configuration);

        var tokenHandler = new JwtSecurityTokenHandler();
        var key = Encoding.UTF8.GetBytes(jwtKey);

        var tokenDescriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, user.Id),
                new Claim(ClaimTypes.Name, user.Username),
                new Claim(ClaimTypes.Role, user.Role),
                new Claim(AuthTokenDefaults.TokenVersionClaim, user.TokenVersion.ToString(CultureInfo.InvariantCulture))
            }),
            Expires = DateTime.UtcNow.Add(AuthTokenDefaults.AccessTokenLifetime),
            Issuer = issuer,
            Audience = audience,
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(key),
                SecurityAlgorithms.HmacSha256Signature)
        };

        var token = tokenHandler.CreateToken(tokenDescriptor);
        return tokenHandler.WriteToken(token);
    }

    private string GenerateRefreshToken()
    {
        var randomNumber = new byte[64];
        using var rng = System.Security.Cryptography.RandomNumberGenerator.Create();
        rng.GetBytes(randomNumber);
        return Convert.ToBase64String(randomNumber);
    }

    /// <summary>
    /// Yenilemede verilecek token. Aynı token her zaman aynı yeni token'ı verir; böylece yanıt gelmeden kapanan veya
    /// yenilenen sayfa isteği tekrarlayıp oturumunu sürdürebilir. Yeni token kullanılınca eskisi geçersiz kalır.
    /// </summary>
    private string NextRefreshToken(string refreshToken)
        => Convert.ToBase64String(System.Security.Cryptography.HMACSHA512.HashData(
            Encoding.UTF8.GetBytes(JwtSettings.ResolveKey(_configuration)),
            Encoding.UTF8.GetBytes(refreshToken)));

    internal static string HashToken(string token)
    {
        if (string.IsNullOrEmpty(token)) return string.Empty;
        var bytes = System.Text.Encoding.UTF8.GetBytes(token);
        var hash = System.Security.Cryptography.SHA256.HashData(bytes);
        return Convert.ToHexString(hash);
    }

    internal static void ValidatePasswordStrength(string password, string paramName)
    {
        if (string.IsNullOrEmpty(password))
        {
            throw new ArgumentException($"{paramName} boş olamaz!");
        }
        if (!ValidationPatterns.Password().IsMatch(password))
        {
            throw new ArgumentException($"{paramName} en az 8, en fazla 20 karakter uzunluğunda olmalı ve en az bir büyük harf, bir küçük harf, bir rakam ve bir özel karakter (@$!%*?&.#-_) içermelidir!");
        }
    }

    private ClaimsPrincipal GetPrincipalFromExpiredToken(string token)
    {
        var jwtKey = JwtSettings.ResolveKey(_configuration);
        var issuer = JwtSettings.ResolveIssuer(_configuration);
        var audience = JwtSettings.ResolveAudience(_configuration);

        var tokenValidationParameters = new TokenValidationParameters
        {
            ValidateAudience = true,
            ValidateIssuer = true,
            ValidAudience = audience,
            ValidIssuer = issuer,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            ValidateLifetime = false // Ignore lifetime
        };

        var tokenHandler = new JwtSecurityTokenHandler();
        var principal = tokenHandler.ValidateToken(token, tokenValidationParameters, out var securityToken);

        if (securityToken is not JwtSecurityToken jwtSecurityToken ||
            !jwtSecurityToken.Header.Alg.Equals(SecurityAlgorithms.HmacSha256, StringComparison.InvariantCultureIgnoreCase))
        {
            throw new SecurityTokenException("Geçersiz token / Invalid token");
        }

        return principal;
    }
}
