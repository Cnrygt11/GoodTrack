using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using GoodTrack.API.Abstractions.Repositories;
using GoodTrack.API.Abstractions.Services;
using GoodTrack.API.Configuration;
using GoodTrack.API.Constants;
using GoodTrack.API.DTOs.Auth;
using GoodTrack.API.Models;

namespace GoodTrack.API.Services;

public sealed class PasswordResetService : IPasswordResetService
{
    private const int TokenByteLength = 32;

    private readonly IUserRepository _userRepository;
    private readonly IPasswordHasher<User> _passwordHasher;
    private readonly IEmailQueue _emailQueue;
    private readonly IConfiguration _configuration;
    private readonly ILogger<PasswordResetService> _logger;

    public PasswordResetService(
        IUserRepository userRepository,
        IPasswordHasher<User> passwordHasher,
        IEmailQueue emailQueue,
        IConfiguration configuration,
        ILogger<PasswordResetService> logger)
    {
        _userRepository = userRepository;
        _passwordHasher = passwordHasher;
        _emailQueue = emailQueue;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task RequestAsync(string email, CancellationToken cancellationToken = default)
    {
        // Yapılandırma eksikse "gönderildi" denmez. Kontrol kullanıcı aranmadan yapılır; yanıt adres hakkında bilgi vermez.
        var publicUrl = EmailSettings.ResolvePublicUrl(_configuration);
        if (publicUrl == null || !EmailSettings.IsConfigured(_configuration))
        {
            _logger.LogError("Password reset requested but email settings or the public app URL are not configured.");
            throw new BusinessRuleException(Messages.Auth.PasswordResetUnavailable);
        }

        var emailClean = email?.Trim().ToLower() ?? string.Empty;
        if (!ValidationPatterns.Email().IsMatch(emailClean))
        {
            throw new ArgumentException(Messages.Auth.InvalidEmailFormat);
        }

        var user = await _userRepository.GetByEmailAsync(emailClean, cancellationToken);
        if (user == null || !user.IsActive)
        {
            return;
        }

        var (token, _) = await IssueTokenAsync(user, cancellationToken);

        // Token adresin '#' bölümünde taşınır: sunucu günlüklerine ve Referer başlığına düşmez.
        // Gönderim kuyruktan yapılır; yanıt süresi adresin kayıtlı olup olmadığını ele vermez.
        var link = $"{publicUrl}/reset-password#token={token}";
        _emailQueue.Enqueue(new EmailMessage(user.Email, "GoodTrack şifre sıfırlama / password reset", BuildBody(link)));
    }

    public async Task<PasswordResetLinkResponse> CreateForUserAsync(string username, CancellationToken cancellationToken = default)
    {
        var usernameClean = username?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(usernameClean))
        {
            throw new ArgumentException(Messages.Auth.UsernameRequired);
        }

        var user = await _userRepository.GetByUsernameAsync(usernameClean, cancellationToken)
            ?? throw new KeyNotFoundException(Messages.Auth.UserNotFound);

        // Bir yönetici bağlantıyla başka bir yöneticinin hesabını ele geçiremesin.
        if (user.Role == Roles.Admin)
        {
            throw new BusinessRuleException(Messages.Auth.PasswordResetAdminNotAllowed);
        }

        if (!user.IsActive)
        {
            throw new BusinessRuleException(Messages.Auth.PasswordResetInactiveUser);
        }

        var (token, expiresAt) = await IssueTokenAsync(user, cancellationToken);
        return new PasswordResetLinkResponse(user.Username, token, expiresAt);
    }

    /// <summary>Veritabanında yalnız token'ın özeti tutulur; açık değer bir daha okunamaz.</summary>
    private async Task<(string Token, DateTime ExpiresAt)> IssueTokenAsync(User user, CancellationToken cancellationToken)
    {
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(TokenByteLength));
        var expiresAt = DateTime.UtcNow.Add(AuthTokenDefaults.PasswordResetLifetime);
        user.PasswordResetTokenHash = AuthService.HashToken(token);
        user.PasswordResetExpiresAt = expiresAt;
        await _userRepository.SaveAsync(user, cancellationToken);
        return (token, expiresAt);
    }

    public async Task ResetAsync(string token, string newPassword, string confirmNewPassword, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            throw new BusinessRuleException(Messages.Auth.PasswordResetInvalid);
        }

        AuthService.ValidatePasswordStrength(newPassword, "Yeni şifre");
        if (newPassword != confirmNewPassword)
        {
            throw new ArgumentException("Yeni şifreler eşleşmiyor!");
        }

        var user = await _userRepository.GetByPasswordResetTokenHashAsync(AuthService.HashToken(token.Trim()), cancellationToken);
        if (user == null || !user.IsActive || user.PasswordResetExpiresAt == null || user.PasswordResetExpiresAt <= DateTime.UtcNow)
        {
            throw new BusinessRuleException(Messages.Auth.PasswordResetInvalid);
        }

        user.PasswordHash = _passwordHasher.HashPassword(user, newPassword);
        user.PasswordResetTokenHash = null;
        user.PasswordResetExpiresAt = null;
        user.TokenVersion++;
        user.RefreshToken = string.Empty;
        user.RefreshTokenExpiryTime = null;
        await _userRepository.SaveAsync(user, cancellationToken);
        _logger.LogInformation("User {UserId} reset their password with a reset link.", user.Id);
    }

    private static string BuildBody(string link) => $"""
        <p>GoodTrack şifrenizi sıfırlamak için aşağıdaki bağlantıyı açın. Bağlantı 1 saat geçerlidir ve bir kez kullanılabilir.</p>
        <p>Open the link below to reset your GoodTrack password. It is valid for 1 hour and can be used once.</p>
        <p><a href="{link}">{link}</a></p>
        <p>Bu isteği siz yapmadıysanız bu e-postayı yok sayabilirsiniz. / If you did not request this, you can ignore this email.</p>
        """;
}
