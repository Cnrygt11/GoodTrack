using GoodTrack.API.Constants;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Http;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System;
using Microsoft.Extensions.Logging;
using GoodTrack.API.Abstractions.Services;
using GoodTrack.API.Configuration;
using GoodTrack.API.DTOs.Auth;
using GoodTrack.API.DTOs.Common;

namespace GoodTrack.API.Controllers;

public class AuthController : BaseApiController
{
    private readonly IAuthService _authService;
    private readonly IPasswordResetService _passwordResetService;
    private readonly ILogger<AuthController> _logger;

    public AuthController(IAuthService authService, IPasswordResetService passwordResetService, ILogger<AuthController> logger)
    {
        _authService = authService;
        _passwordResetService = passwordResetService;
        _logger = logger;
    }

    /// <summary>
    /// Registers a new user.
    /// </summary>
    [EnableRateLimiting(RateLimitPolicies.AuthStrict)]
    [HttpPost("register")]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Register([FromBody] RegisterRequest request)
    {
        _logger.LogInformation("Processing register request for username: {Username}", request.Username);
        await _authService.RegisterAsync(request);

        return Created(string.Empty, ApiResponse.Ok("Kullanıcı başarıyla kaydedildi."));
    }

    /// <summary>
    /// Authenticates user and returns JWT token.
    /// </summary>
    [EnableRateLimiting(RateLimitPolicies.AuthStrict)]
    [HttpPost("login")]
    [ProducesResponseType(typeof(ApiResponse<LoginResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Login([FromBody] LoginRequest request)
    {
        _logger.LogInformation("Processing login request for username: {Username}", request.Username);
        var response = await _authService.LoginAsync(request);
        return Ok(new ApiResponse<LoginResponse>(response, "Giriş başarılı."));
    }

    /// <summary>
    /// Verifies current password of the logged in user.
    /// </summary>
    [Authorize]
    [EnableRateLimiting(RateLimitPolicies.AuthUser)]
    [HttpPost("verify-password")]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> VerifyPassword([FromBody] VerifyPasswordRequest request)
    {
        if (!TryGetCurrentUserId(out var userId, out var authError)) return authError;

        if (request == null || string.IsNullOrWhiteSpace(request.Password))
        {
            return BadRequest(ApiResponse.Fail("Şifre alanı boş olamaz!"));
        }

        var isValid = await _authService.VerifyPasswordAsync(userId, request.Password);
        if (!isValid)
        {
            // 401 DEĞİL: oturum geçerli, yalnız girilen değer yanlış. İstemci 401'i oturum sonu sayar.
            return BadRequest(ApiResponse.Fail("Eski şifre hatalı!"));
        }

        return Ok(ApiResponse.Ok("Şifre doğrulandı."));
    }

    /// <summary>
    /// Changes password of the logged in user. Tüm eski oturumlar kapanır; mevcut cihaz için yeni token'lar döner.
    /// </summary>
    [Authorize]
    [EnableRateLimiting(RateLimitPolicies.AuthUser)]
    [HttpPost("change-password")]
    [ProducesResponseType(typeof(ApiResponse<LoginResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request)
    {
        if (!TryGetCurrentUserId(out var userId, out var authError)) return authError;

        if (request == null)
        {
            return BadRequest(ApiResponse.Fail(Messages.Common.MissingRequestData));
        }

        var session = await _authService.ChangePasswordAsync(userId, request.OldPassword, request.NewPassword, request.ConfirmNewPassword);
        return Ok(new ApiResponse<LoginResponse>(session, "Şifreniz başarıyla güncellendi."));
    }

    /// <summary>
    /// Refreshes JWT token with a valid refresh token.
    /// </summary>
    [EnableRateLimiting(RateLimitPolicies.AuthRefresh)]
    [HttpPost("refresh")]
    [ProducesResponseType(typeof(ApiResponse<LoginResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Refresh([FromBody] TokenRefreshRequest request)
    {
        if (request == null)
        {
            return BadRequest(ApiResponse.Fail("Yenileme isteği verisi eksik."));
        }

        try
        {
            var response = await _authService.RefreshTokenAsync(request);
            return Ok(new ApiResponse<LoginResponse>(response, "Oturum başarıyla yenilendi."));
        }
        catch (Microsoft.IdentityModel.Tokens.SecurityTokenException ex)
        {
            return Unauthorized(ApiResponse.Fail(ex.Message));
        }
        catch (UnauthorizedAccessException ex)
        {
            return Unauthorized(ApiResponse.Fail(ex.Message));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ApiResponse.Fail(ex.Message));
        }
    }

    /// <summary>
    /// Logs out current user. Access token'ın süresi dolmuşsa oturum, istekteki token ikilisiyle kapatılır.
    /// </summary>
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.AuthRefresh)]
    [HttpPost("logout")]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Logout([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] LogoutRequest? request)
    {
        if (TryGetCurrentUserId(out var userId, out var authError))
        {
            await _authService.LogoutAsync(userId, request?.RefreshToken);
        }
        else if (string.IsNullOrEmpty(request?.Token) || string.IsNullOrEmpty(request.RefreshToken))
        {
            return authError;
        }
        else
        {
            try
            {
                await _authService.LogoutExpiredSessionAsync(request.Token, request.RefreshToken);
            }
            catch (Microsoft.IdentityModel.Tokens.SecurityTokenException ex)
            {
                return Unauthorized(ApiResponse.Fail(ex.Message));
            }
        }

        return Ok(ApiResponse.Ok("Başarıyla çıkış yapıldı."));
    }

    /// <summary>
    /// Şifre sıfırlama bağlantısı ister. Yanıt, adresin kayıtlı olup olmadığını belli etmez.
    /// </summary>
    [EnableRateLimiting(RateLimitPolicies.AuthStrict)]
    [HttpPost("forgot-password")]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordRequest request, CancellationToken cancellationToken)
    {
        await _passwordResetService.RequestAsync(request.Email, cancellationToken);
        return Ok(ApiResponse.Ok(Messages.Auth.PasswordResetRequested));
    }

    /// <summary>E-postadaki tek kullanımlık token ile yeni şifre belirler; bütün oturumlar kapanır.</summary>
    [EnableRateLimiting(RateLimitPolicies.AuthStrict)]
    [HttpPost("reset-password")]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequest request, CancellationToken cancellationToken)
    {
        await _passwordResetService.ResetAsync(request.Token, request.NewPassword, request.ConfirmNewPassword, cancellationToken);
        return Ok(ApiResponse.Ok("Şifreniz güncellendi. Yeni şifrenizle giriş yapabilirsiniz."));
    }
}
