using Microsoft.AspNetCore.Mvc;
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
using GoodTrack.API.DTOs.Product;
using GoodTrack.API.Constants;
using GoodTrack.API.DTOs.Common;

namespace GoodTrack.API.Controllers;

[Authorize]
[EnableRateLimiting("api-general")]
public class ProductsController : BaseApiController
{
    private readonly IProductService _productService;
    private readonly IOrderWorkflowService _orderWorkflowService;
    private readonly ILogger<ProductsController> _logger;

    private static readonly HashSet<string> ValidStatuses = new(StringComparer.OrdinalIgnoreCase)
    {
        OrderStatus.Awaiting,
        OrderStatus.Production,
        OrderStatus.Completed,
        OrderStatus.Delivered,
        OrderStatus.Broken,
        OrderStatus.Corrected,
        OrderStatus.Defective,
        OrderStatus.Missing,
        OrderStatus.ToShip,
        OrderStatus.Shipped,
        OrderStatus.Cancelled
    };

    public ProductsController(
        IProductService productService,
        IOrderWorkflowService orderWorkflowService,
        ILogger<ProductsController> logger)
    {
        _productService = productService;
        _orderWorkflowService = orderWorkflowService;
        _logger = logger;
    }

    /// <summary>Yayından önce açılmış sekmeler için (bkz. <see cref="IProductService.GetUserProductsAsync"/>).</summary>
    [HttpGet]
    public async Task<IActionResult> GetAll(CancellationToken cancellationToken)
    {
        if (!TryGetCurrentUser(out var userId, out var role, out var authError)) return authError;

        var products = await _productService.GetUserProductsAsync(userId, role, cancellationToken);
        return Ok(new ApiResponse<List<ProductResponseDto>>(products));
    }

    [HttpGet("active")]
    public async Task<IActionResult> GetActive([FromQuery] ActiveOrdersRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetCurrentUser(out var userId, out var role, out var authError)) return authError;

        if (!ValidStatuses.Contains(request.Tab))
        {
            return BadRequest(ApiResponse.Fail($"Geçersiz durum bilgisi: {request.Tab}"));
        }

        var result = await _productService.GetActiveOrdersAsync(userId, role, request, cancellationToken);
        return Ok(new ApiResponse<DTOs.Auth.PagedResultDto<ProductResponseDto>>(result));
    }

    [HttpGet("active/counts")]
    public async Task<IActionResult> GetActiveCounts(CancellationToken cancellationToken)
    {
        if (!TryGetCurrentUser(out var userId, out var role, out var authError)) return authError;

        return Ok(new ApiResponse<ActiveOrderCountsDto>(await _productService.GetActiveOrderCountsAsync(userId, role, cancellationToken)));
    }

    /// <summary>
    /// Arşivlenmiş (kargolandı/iptal) siparişlerin sayfalı listesi. Ana liste (GET /) yalnız
    /// aktif akışı döndürür; arşiv süresiz saklanır ve 30 gün sonra küçültülmüş (fotoğrafsız,
    /// müşteri bilgisi temizlenmiş) halde döner.
    /// </summary>
    [HttpGet("archived")]
    public async Task<IActionResult> GetArchived(
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken cancellationToken = default)
    {
        if (!TryGetCurrentUser(out var userId, out var role, out var authError)) return authError;

        var result = await _productService.GetArchivedProductsAsync(userId, role, page, pageSize, cancellationToken);
        return Ok(new ApiResponse<DTOs.Auth.PagedResultDto<ProductResponseDto>>(result));
    }

    [HttpPost]
    [Authorize(Roles = Roles.Seller)]
    public async Task<IActionResult> Create([FromBody] CreateProductDto dto)
    {
        var userId = GetCurrentUserId();
        var userName = User.FindFirst(ClaimTypes.Name)?.Value ?? "Satıcı";

        if (userId is null)
        {
            return Unauthorized(ApiResponse.Fail(Messages.Auth.Unauthorized));
        }

        if (dto == null)
        {
            return BadRequest(ApiResponse.Fail(Messages.Common.MissingRequestData));
        }

        _logger.LogInformation("Creating order code {Code} for Seller: {SellerId}", dto.Code, userId);
        var product = await _productService.CreateOrderAsync(userId, userName, dto);

        return CreatedAtAction(nameof(GetById), new { id = product.Id },
            new ApiResponse<ProductResponseDto>(product, "Sipariş başarıyla üretime gönderildi."));
    }

    [HttpPut("{id}/status")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> UpdateStatus(string id, [FromBody] UpdateStatusRequest request)
    {
        if (!TryGetCurrentUser(out var userId, out var role, out var authError)) return authError;

        if (request == null || string.IsNullOrWhiteSpace(request.Status))
        {
            return BadRequest(ApiResponse.Fail("Hedef durum bilgisi eksik."));
        }

        if (!ValidStatuses.Contains(request.Status.Trim()))
        {
            return BadRequest(ApiResponse.Fail($"Geçersiz durum bilgisi: {request.Status}"));
        }

        _logger.LogInformation("Updating status of order {Id} to {Status} by User {UserId}", id, request.Status, userId);
        await _orderWorkflowService.UpdateOrderStatusAsync(userId, role, id, request.Status, request.DefectNote, request.DefectImage);
        return Ok(new ApiResponse<object>(new { id, status = request.Status }, "Sipariş durumu başarıyla güncellendi."));
    }

    [HttpPut("{id}")]
    [Authorize(Roles = Roles.Seller)]
    public async Task<IActionResult> Update(string id, [FromBody] UpdateProductDto dto, CancellationToken cancellationToken)
    {
        if (!TryGetCurrentUserId(out var userId, out var authError)) return authError;

        if (dto == null)
        {
            return BadRequest(ApiResponse.Fail(Messages.Common.MissingRequestData));
        }

        if (string.IsNullOrWhiteSpace(id))
        {
            return BadRequest(ApiResponse.Fail(Messages.Order.InvalidId));
        }

        _logger.LogInformation("Seller user {UserId} is updating production order: {Id}", userId, id);
        var response = await _productService.UpdateProductAsync(userId, id, dto, cancellationToken);

        return Ok(new ApiResponse<ProductResponseDto>(response, "Sipariş başarıyla güncellendi."));
    }

    /// <summary>
    /// Siparişin ayrıntısı. <paramref name="summary"/> verilirse listedeki hâli döner (tam görsel taşınmaz);
    /// canlı bildirim gelince kart bununla yenilenir.
    /// </summary>
    [HttpGet("{id}")]
    public async Task<IActionResult> GetById(string id, [FromQuery] bool summary = false, CancellationToken cancellationToken = default)
    {
        if (!TryGetCurrentUser(out var userId, out var role, out var authError)) return authError;

        if (string.IsNullOrWhiteSpace(id))
        {
            return BadRequest(ApiResponse.Fail(Messages.Order.InvalidId));
        }

        _logger.LogInformation("User {UserId} is retrieving single production order details: {Id}", userId, id);
        var response = summary
            ? await _productService.GetProductSummaryAsync(userId, role, id, cancellationToken)
            : await _productService.GetProductByIdAsync(userId, role, id, cancellationToken);
        if (response == null)
        {
            return NotFound(ApiResponse.Fail("Sipariş bulunamadı veya erişim yetkiniz yok."));
        }

        return Ok(new ApiResponse<ProductResponseDto>(response));
    }

    [HttpPost("read-status")]
    public async Task<IActionResult> MarkStatusAsRead([FromBody] MarkStatusReadRequest request)
    {
        if (!TryGetCurrentUser(out var userId, out var role, out var authError)) return authError;

        if (request == null || string.IsNullOrWhiteSpace(request.Status))
        {
            return BadRequest(ApiResponse.Fail("Geçersiz istek veya eksik durum (status) alanı."));
        }

        _logger.LogInformation("Marking status {Status} as read for User: {UserId} with Role: {Role}", request.Status, userId, role);
        var orderIds = await _productService.MarkStatusAsReadAsync(userId, role, request.Status);
        return Ok(new ApiResponse<object>(new { orderIds }, "Siparişler başarıyla okundu olarak işaretlendi."));
    }

    [HttpPost("{id}/cancellation-requests")]
    [Authorize(Roles = Roles.Seller)]
    public async Task<IActionResult> RequestCancellation(string id)
    {
        if (!TryGetCurrentUserId(out var userId, out var authError)) return authError;

        if (string.IsNullOrWhiteSpace(id))
        {
            return BadRequest(ApiResponse.Fail(Messages.Order.InvalidId));
        }

        _logger.LogInformation("Seller {UserId} requesting cancellation for order {Id}", userId, id);
        await _orderWorkflowService.RequestOrderCancellationAsync(userId, id);
        return Ok(ApiResponse.Ok("İptal talebi üreticiye iletildi."));
    }

    [HttpPatch("{id}/cancellation-requests")]
    [Authorize(Roles = Roles.Mfr)]
    public async Task<IActionResult> RespondToCancellation(string id, [FromBody] RespondToCancellationRequest request)
    {
        if (!TryGetCurrentUserId(out var userId, out var authError)) return authError;

        if (string.IsNullOrWhiteSpace(id))
        {
            return BadRequest(ApiResponse.Fail(Messages.Order.InvalidId));
        }

        if (request == null)
        {
            return BadRequest(ApiResponse.Fail(Messages.Common.MissingRequestData));
        }

        _logger.LogInformation("Manufacturer {UserId} responding to cancellation for order {Id} with: {Approve}", userId, id, request.Approve);
        await _orderWorkflowService.RespondToOrderCancellationAsync(userId, id, request.Approve);
        string msg = request.Approve ? "İptal talebi onaylandı, sipariş iptal edildi." : "İptal talebi reddedildi, üretime devam ediliyor.";
        return Ok(ApiResponse.Ok(msg));
    }
}
