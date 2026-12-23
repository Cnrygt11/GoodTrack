using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using System;
using System.Collections.Generic;
using System.Net;
using Microsoft.Extensions.Configuration;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using GoodTrack.API.Abstractions.Services;
using GoodTrack.API.Configuration;
using GoodTrack.API.Infrastructure;
using GoodTrack.API.Models;
using GoodTrack.API.DTOs.Product;
using GoodTrack.API.DTOs.Common;
using GoodTrack.API.Constants;
using GoodTrack.API.DTOs.Etsy;

namespace GoodTrack.API.Controllers;

[Authorize(Roles = Roles.Seller)]
[EnableRateLimiting("api-general")]
public class EtsySyncController : BaseApiController
{
    private readonly IEtsyService _etsyService;
    private readonly IProductService _productService;
    private readonly IConfiguration _configuration;
    private readonly ILogger<EtsySyncController> _logger;

    public EtsySyncController(
        IEtsyService etsyService,
        IProductService productService,
        IConfiguration configuration,
        ILogger<EtsySyncController> logger)
    {
        _etsyService = etsyService;
        _productService = productService;
        _configuration = configuration;
        _logger = logger;
    }

    /// <summary>
    /// Etsy webhook yapılandırma durumu. Platform (uygulama) düzeyinde bir signing secret
    /// tanımlıysa (commercial mod), satıcıların mağaza-başı manuel secret girmesine gerek yoktur;
    /// UI bu bilgiye göre manuel alanı gizler.
    /// </summary>
    [HttpGet("webhook-config")]
    public IActionResult GetWebhookConfig()
    {
        var platformConfigured = EtsySettings.ResolvePlatformSigningSecret(_configuration) != null;

        return Ok(new ApiResponse<object>(new { platformConfigured }));
    }

    [HttpGet("connections")]
    public async Task<IActionResult> GetConnections(CancellationToken cancellationToken)
    {
        if (!TryGetCurrentUserId(out var userId, out var authError)) return authError;

        var connections = await _etsyService.GetConnectionsAsync(userId, cancellationToken);
        // Secret istemciye asla geri dönmez (yazılabilir, okunamaz — standart secret semantiği);
        // UI yalnız kayıtlı olup olmadığını bilir.
        var result = connections.Select(c => new
        {
            shopId = c.EtsyShopId,
            shopName = c.EtsyShopName,
            isActive = c.IsActive,
            tokenExpiresAt = c.TokenExpiresAt,
            hasWebhookSecret = !string.IsNullOrEmpty(c.WebhookSigningSecret)
        }).ToList();

        return Ok(new ApiResponse<object>(result));
    }

    [HttpPost("connection/webhook-secret")]
    public async Task<IActionResult> UpdateWebhookSecret([FromBody] UpdateWebhookSecretDto dto, CancellationToken cancellationToken)
    {
        if (!TryGetCurrentUserId(out var userId, out var authError)) return authError;

        if (string.IsNullOrEmpty(dto.EtsyShopId))
        {
            return BadRequest(ApiResponse.Fail("Mağaza bilgisi eksik."));
        }

        var updated = await _etsyService.UpdateWebhookSecretAsync(
            userId, dto.EtsyShopId, dto.WebhookSigningSecret, cancellationToken);

        if (!updated)
        {
            return BadRequest(ApiResponse.Fail("Belirtilen mağaza için aktif bir Etsy bağlantısı bulunamadı."));
        }

        return Ok(ApiResponse.Ok("Bildirim imza anahtarı başarıyla güncellendi."));
    }

    [HttpPost("connection/disconnect")]
    public async Task<IActionResult> DisconnectShop([FromBody] DisconnectShopDto dto, CancellationToken cancellationToken)
    {
        if (!TryGetCurrentUserId(out var userId, out var authError)) return authError;

        if (string.IsNullOrEmpty(dto.EtsyShopId))
        {
            return BadRequest(ApiResponse.Fail("Mağaza bilgisi eksik."));
        }

        await _etsyService.DisconnectShopAsync(userId, dto.EtsyShopId, cancellationToken);

        return Ok(ApiResponse.Ok("Etsy mağaza bağlantısı başarıyla kesildi."));
    }

    [HttpPost("sync-listings")]
    [EnableRateLimiting("etsy-sync")]
    public async Task<IActionResult> SyncListings(CancellationToken cancellationToken)
    {
        if (!TryGetCurrentUserId(out var userId, out var authError)) return authError;

        _logger.LogInformation("User {UserId} requested Etsy listings synchronization.", userId);

        try
        {
            var imported = await _etsyService.FetchAndImportEtsyListingsAsync(userId, cancellationToken);
            return Ok(new ApiResponse<object>(
                new { count = imported.Count },
                "Etsy mağazanızdaki ürünler başarıyla GoodTrack kataloğuna çekildi. Lütfen katalog sayfasından üretici atamalarını tamamlayınız."));
        }
        catch (BusinessRuleException ex)
        {
            return BadRequest(ApiResponse.Fail(ex.Message));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Listings sync failed for user {UserId}", userId);
            return BadRequest(ApiResponse.Fail(Messages.Etsy.ListingsUnavailable));
        }
    }

    /// <summary>Kredi yetmediği için aktarılamayan ve hâlâ bekleyen sipariş sayısı.</summary>
    [HttpGet("waiting-orders")]
    public async Task<IActionResult> GetOrdersWaitingForCredits(CancellationToken cancellationToken)
    {
        if (!TryGetCurrentUserId(out var userId, out var authError)) return authError;

        return Ok(ApiResponse<int>.Ok(await _etsyService.CountOrdersWaitingForCreditsAsync(userId, cancellationToken)));
    }

    [HttpGet("older-orders")]
    [EnableRateLimiting("etsy-sync")]
    public Task<IActionResult> PreviewOlderOrders(CancellationToken cancellationToken)
        => RunOrderSyncAsync(userId => _etsyService.PreviewOlderOrdersAsync(userId, cancellationToken));

    [HttpPost("older-orders")]
    [EnableRateLimiting("etsy-sync")]
    public Task<IActionResult> ImportOlderOrders(CancellationToken cancellationToken)
        => RunOrderSyncAsync(userId => _etsyService.ImportOlderOrdersAsync(userId, cancellationToken));

    [HttpPost("sync-orders")]
    [EnableRateLimiting("etsy-sync")]
    public Task<IActionResult> SyncOrders(CancellationToken cancellationToken)
        => RunOrderSyncAsync(userId => _etsyService.SyncRecentOrdersAsync(userId, cancellationToken));

    private async Task<IActionResult> RunOrderSyncAsync<T>(Func<string, Task<T>> run)
    {
        if (!TryGetCurrentUserId(out var userId, out var authError)) return authError;

        _logger.LogInformation("User {UserId} requested Etsy orders synchronization.", userId);

        try
        {
            // Metni istemci sayaçlardan kurar (iki dilli); atlanan siparişler kaybolmaz, sonraki eşitleme yeniden dener.
            return Ok(new ApiResponse<T>(await run(userId)));
        }
        catch (BusinessRuleException ex)
        {
            return BadRequest(ApiResponse.Fail(ex.Message));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Orders sync failed for user {UserId}", userId);
            return BadRequest(ApiResponse.Fail(Messages.Etsy.OrdersUnavailable));
        }
    }

}
