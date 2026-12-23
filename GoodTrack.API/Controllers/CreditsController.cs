using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Http;
using System.Threading.Tasks;
using GoodTrack.API.DTOs.Common;
using GoodTrack.API.DTOs.Credits;
using GoodTrack.API.Models;
using GoodTrack.API.Abstractions.Services;
using GoodTrack.API.Constants;
using System.Threading;

namespace GoodTrack.API.Controllers;

[Authorize(Roles = Roles.Seller)]
[EnableRateLimiting("api-general")]
public class CreditsController : BaseApiController
{
    private readonly ICreditsService _creditsService;

    public CreditsController(ICreditsService creditsService)
    {
        _creditsService = creditsService;
    }

    /// <summary>
    /// Gets current credits for the authenticated user.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<UserCredit>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetCredits(CancellationToken cancellationToken)
    {
        if (!TryGetCurrentUserId(out var userId, out var authError)) return authError;

        var credits = await _creditsService.GetOrCreateCreditsAsync(userId, cancellationToken);
        return Ok(ApiResponse<UserCredit>.Ok(credits));
    }

    /// <summary>
    /// Upgrades the user plan.
    /// </summary>
    [HttpPost("upgrade")]
    [ProducesResponseType(typeof(ApiResponse<UserCredit>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> UpgradePlan([FromBody] UpgradePlanRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetCurrentUserId(out var userId, out var authError)) return authError;

        var updatedCredits = await _creditsService.UpgradePlanAsync(userId, request.Plan, cancellationToken);
        return Ok(ApiResponse<UserCredit>.Ok(updatedCredits));
    }

    /// <summary>Kullanım geçmişi: kredi harcamaları, iadeler ve yüklemeler.</summary>
    [HttpGet("history")]
    [ProducesResponseType(typeof(ApiResponse<PagedResult<CreditUsageDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetUsageHistory(CancellationToken cancellationToken, [FromQuery] int page = 1)
    {
        if (!TryGetCurrentUserId(out var userId, out var authError)) return authError;

        return Ok(ApiResponse<PagedResult<CreditUsageDto>>.Ok(await _creditsService.GetUsageHistoryAsync(userId, page, cancellationToken)));
    }

    /// <summary>Ödeme geçmişi: satın alınan planlar, yenilemeler ve kredi paketleri.</summary>
    [HttpGet("payments")]
    [ProducesResponseType(typeof(ApiResponse<PagedResult<CreditPaymentDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetPaymentHistory(CancellationToken cancellationToken, [FromQuery] int page = 1)
    {
        if (!TryGetCurrentUserId(out var userId, out var authError)) return authError;

        return Ok(ApiResponse<PagedResult<CreditPaymentDto>>.Ok(await _creditsService.GetPaymentHistoryAsync(userId, page, cancellationToken)));
    }

    /// <summary>Cancels the paid plan at the end of the current period.</summary>
    [HttpPost("cancel-plan")]
    [ProducesResponseType(typeof(ApiResponse<UserCredit>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status401Unauthorized)]
    public Task<IActionResult> CancelPlan(CancellationToken cancellationToken)
        => SetPlanCancellationAsync(cancelAtPeriodEnd: true, cancellationToken);

    /// <summary>Withdraws a cancellation that has not taken effect yet.</summary>
    [HttpPost("resume-plan")]
    [ProducesResponseType(typeof(ApiResponse<UserCredit>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status401Unauthorized)]
    public Task<IActionResult> ResumePlan(CancellationToken cancellationToken)
        => SetPlanCancellationAsync(cancelAtPeriodEnd: false, cancellationToken);

    private async Task<IActionResult> SetPlanCancellationAsync(bool cancelAtPeriodEnd, CancellationToken cancellationToken)
    {
        if (!TryGetCurrentUserId(out var userId, out var authError)) return authError;

        var credits = await _creditsService.SetPlanCancellationAsync(userId, cancelAtPeriodEnd, cancellationToken);
        return Ok(ApiResponse<UserCredit>.Ok(credits));
    }

    /// <summary>
    /// Gets available subscription plans.
    /// </summary>
    [HttpGet("plans")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ApiResponse<System.Collections.Generic.List<SubscriptionPlanDetail>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPlans(CancellationToken cancellationToken)
    {
        var plans = await _creditsService.GetPlansAsync(cancellationToken);
        return Ok(ApiResponse<System.Collections.Generic.List<SubscriptionPlanDetail>>.Ok(plans));
    }

    /// <summary>Satın alınabilir tek seferlik kredi paketlerini döner.</summary>
    [HttpGet("packages")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ApiResponse<System.Collections.Generic.List<CreditPackage>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPackages(CancellationToken cancellationToken)
    {
        var packages = await _creditsService.GetPackagesAsync(cancellationToken);
        return Ok(ApiResponse<System.Collections.Generic.List<CreditPackage>>.Ok(packages));
    }

    /// <summary>Kredi paketi satın alımı: paket kredisi bakiyeye eklenir.</summary>
    [HttpPost("topup")]
    [ProducesResponseType(typeof(ApiResponse<UserCredit>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> TopUp([FromBody] TopUpRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetCurrentUserId(out var userId, out var authError)) return authError;

        if (request == null || string.IsNullOrWhiteSpace(request.PackageId))
        {
            return BadRequest(ApiResponse.Fail(Messages.Common.MissingRequestData));
        }

        var updated = await _creditsService.TopUpAsync(userId, request.PackageId, cancellationToken);
        var package = SubscriptionPlanCatalog.FindPackage(request.PackageId);
        return Ok(new ApiResponse<UserCredit>(updated, $"{package!.Credits} kredi hesabınıza eklendi!"));
    }
}
