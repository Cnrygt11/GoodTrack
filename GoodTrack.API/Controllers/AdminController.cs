using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.Tasks;
using System.Threading;
using GoodTrack.API.Abstractions.Services;
using GoodTrack.API.DTOs.Credits;
using System.Collections.Generic;
using Microsoft.Extensions.Logging;
using GoodTrack.API.Abstractions.Repositories;
using GoodTrack.API.Constants;
using GoodTrack.API.DTOs.Auth;
using GoodTrack.API.DTOs.Common;
using GoodTrack.API.Models;

namespace GoodTrack.API.Controllers;

[Authorize(Roles = Roles.Admin)]
[EnableRateLimiting("api-general")]
public class AdminController : BaseApiController
{
    private readonly IUserRepository _userRepository;
    private readonly IFeedbackRepository _feedbackRepository;
    private readonly ICreditsService _creditsService;
    private readonly IAuthService _authService;
    private readonly IUserDeletionService _userDeletionService;
    private readonly IPasswordResetService _passwordResetService;
    private readonly ILogger<AdminController> _logger;

    public AdminController(
        IUserRepository userRepository,
        IFeedbackRepository feedbackRepository,
        ICreditsService creditsService,
        IAuthService authService,
        IUserDeletionService userDeletionService,
        IPasswordResetService passwordResetService,
        ILogger<AdminController> logger)
    {
        _userRepository = userRepository;
        _feedbackRepository = feedbackRepository;
        _creditsService = creditsService;
        _authService = authService;
        _userDeletionService = userDeletionService;
        _passwordResetService = passwordResetService;
        _logger = logger;
    }

    [HttpGet("users/page")]
    public async Task<IActionResult> GetUsers([FromQuery] AdminUsersRequest request, CancellationToken cancellationToken)
    {
        _logger.LogInformation("Admin {AdminId} requested users page {Page}.", GetCurrentUserId(), request.Page);

        var (items, totalCount) = await _userRepository.GetAdminUsersPageAsync(request.Search, request.Page, request.PageSize, cancellationToken);
        return Ok(ApiResponse<PagedResultDto<UserAdminDto>>.Ok(new PagedResultDto<UserAdminDto>
        {
            Items = items,
            TotalCount = totalCount,
            HasMore = request.Page * request.PageSize < totalCount
        }));
    }

    [HttpGet("users/stats")]
    public async Task<IActionResult> GetUserStats(CancellationToken cancellationToken)
        => Ok(ApiResponse<UserStatsDto>.Ok(await _userRepository.GetUserStatsAsync(cancellationToken)));

    [HttpPut("users/{id}/plan")]
    public async Task<IActionResult> AssignPlan(string id, [FromBody] UpgradePlanRequest request, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByIdAsync(id, cancellationToken);
        if (user == null)
        {
            return NotFound(ApiResponse.Fail(Messages.Auth.UserNotFound));
        }

        await _creditsService.AssignPlanAsync(user, request.Plan, cancellationToken);
        _logger.LogInformation("Admin {AdminId} assigned plan {Plan} to user {UserId}.", GetCurrentUserId(), request.Plan, id);
        return NoContent();
    }

    [HttpPost("users/{id}/credits")]
    public async Task<IActionResult> GrantCredits(string id, [FromBody] GrantCreditsRequest request, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByIdAsync(id, cancellationToken);
        if (user == null)
        {
            return NotFound(ApiResponse.Fail(Messages.Auth.UserNotFound));
        }

        var balance = await _creditsService.GrantCreditsAsync(user, request.Amount, request.RequestId, cancellationToken);
        _logger.LogInformation(
            "Admin {AdminId} granted {Amount} credits to user {UserId}. New balance: {Balance}.",
            GetCurrentUserId(), request.Amount, id, balance);
        return Ok(ApiResponse<int>.Ok(balance));
    }

    [HttpPost("users/{id}/promote")]
    public async Task<IActionResult> PromoteToAdmin(string id)
    {
        var username = await _authService.PromoteToAdminAsync(id);
        _logger.LogWarning("Admin {AdminId} promoted user {UserId} to admin.", GetCurrentUserId(), id);
        return Ok(ApiResponse.Ok($"'{username}' artık yönetici."));
    }

    [HttpPost("password-reset-links")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> CreatePasswordResetLink([FromBody] CreatePasswordResetLinkRequest request, CancellationToken cancellationToken)
    {
        var link = await _passwordResetService.CreateForUserAsync(request.Username, cancellationToken);
        _logger.LogWarning("Admin {AdminId} created a password reset link for {Username}.", GetCurrentUserId(), link.Username);
        return Ok(ApiResponse<PasswordResetLinkResponse>.Ok(link));
    }

    [HttpDelete("users/{id}")]
    public async Task<IActionResult> DeleteUser(string id, CancellationToken cancellationToken)
    {
        var currentAdminId = GetCurrentUserId();
        _logger.LogWarning("Admin {AdminId} is deleting user {UserId}.", currentAdminId, id);

        if (currentAdminId == id)
        {
            return BadRequest(ApiResponse.Fail("Kendi yönetici hesabınızı silemezsiniz."));
        }

        var username = await _userDeletionService.DeleteAsync(id, cancellationToken);
        return Ok(ApiResponse.Ok($"'{username}' kullanıcısı başarıyla silindi."));
    }

    [HttpGet("feedbacks")]
    public async Task<IActionResult> GetFeedbacks()
    {
        var currentAdminId = GetCurrentUserId();
        _logger.LogInformation("Admin {AdminId} requested feedbacks list.", currentAdminId);

        var feedbacks = await _feedbackRepository.GetAllFeedbacksAsync();
        return Ok(new ApiResponse<List<Feedback>>(feedbacks));
    }
}
