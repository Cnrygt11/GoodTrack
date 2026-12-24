using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Http;
using System;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Linq;
using GoodTrack.API.Abstractions.Services;
using GoodTrack.API.Constants;
using GoodTrack.API.Models;
using GoodTrack.API.DTOs.Auth;
using GoodTrack.API.DTOs.Common;

namespace GoodTrack.API.Controllers;

[Authorize]
[EnableRateLimiting("api-general")]
public class ManufacturersController : BaseApiController
{
    /// <summary>Rehber hakkı olmayanın gördüğü sabit önizlemedeki üretici sayısı.</summary>
    private const int PreviewSize = 9;

    private readonly IProfileService _profileService;
    private readonly ICreditsService _creditsService;

    public ManufacturersController(
        IProfileService profileService,
        ICreditsService creditsService)
    {
        _profileService = profileService;
        _creditsService = creditsService;
    }

    /// <summary>
    /// Free plandaki satıcılar için üretici bilgileri maskelenir; bu, isteği yapan
    /// kullanıcının satıcı + free-plan olup olmadığını tek noktadan belirler.
    /// </summary>
    private async Task<bool> IsCallerFreePlanSellerAsync(CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();
        var role = GetCurrentUserRole();

        if (!Roles.Seller.Equals(role, StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(userId))
        {
            return false;
        }

        var credits = await _creditsService.GetOrCreateCreditsAsync(userId, cancellationToken);
        return credits.Plan.Equals(SubscriptionPlan.Free, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Üretici iletişim bilgileri ücretli satıcı planının parçasıdır. Üretici hesapları da maskeli görür;
    /// aksi halde ücretsiz satıcı, üretici hesabı açarak plan sınırını aşar ve rakipler birbirini görür.
    /// </summary>
    private async Task<bool> MustMaskContactsAsync(CancellationToken cancellationToken)
    {
        var role = GetCurrentUserRole();
        if (Roles.Admin.Equals(role, StringComparison.OrdinalIgnoreCase)) return false;
        if (!Roles.Seller.Equals(role, StringComparison.OrdinalIgnoreCase)) return true;
        return await IsCallerFreePlanSellerAsync(cancellationToken);
    }

    [HttpGet("search")]
    public async Task<IActionResult> Search(
        [FromQuery] string? city,
        [FromQuery] string? keyword,
        [FromQuery] string? name,
        [FromQuery] string? sort,
        [FromQuery] bool mustHaveGallery,
        [FromQuery] bool mustHaveAvatar,
        [FromQuery] int page = 1,
        [FromQuery] int limit = 10,
        CancellationToken cancellationToken = default)
    {
        bool maskContacts = await MustMaskContactsAsync(cancellationToken);

        limit = Math.Clamp(limit, 1, 50);
        // Sayfalama 1-tabanlıdır (arşivle tutarlı): ilk sayfa page=1.
        if (page < 1) page = 1;
        // Arama ücretli planın parçasıdır. Rehber hakkı olmayan için filtre ve sayfa dikkate alınmaz: yalnız kilitli
        // ekranın arkasındaki sabit önizleme döner. Filtrelenebilseydi maskelenen bilgi deneme yoluyla bulunabilirdi.
        var results = maskContacts
            ? await GetPreviewAsync()
            : await _profileService.SearchManufacturersAsync(city, keyword, name, sort, page, limit, mustHaveGallery, mustHaveAvatar);

        if (maskContacts)
        {
            foreach (var item in results.Items)
            {
                item.Username = "mfr_" + (item.Username.Length > 4 ? item.Username.Substring(0, 3) : "hidden") + "•••";
                item.FirstName = MaskFirstName(item.FirstName);
                item.LastName = MaskLastName(item.LastName);
                item.PhoneNumber = MaskPhoneNumber(item.PhoneNumber);
                item.Email = MaskEmail(item.Email);
                item.Address = "Planınızı yükselterek adresi görüntüleyin.";
            }
        }

        return Ok(new ApiResponse<PagedResultDto<UserProfileDto>>(results));
    }

    private async Task<PagedResultDto<UserProfileDto>> GetPreviewAsync()
    {
        var preview = await _profileService.SearchManufacturersAsync(
            city: null, keyword: null, name: null, sort: null, page: 1, PreviewSize, mustHaveGallery: false, mustHaveAvatar: false);
        preview.HasMore = false;
        preview.TotalCount = preview.Items.Count;
        return preview;
    }

    /// <summary>
    /// Bir üreticinin ürün galerisini talep üzerine döner (dizinde galeri artık liste yanıtında
    /// taşınmıyor; kart açılınca buradan çekilir). Yalnız görünür/aktif üreticiler ve rehber hakkı
    /// olan kullanıcılar için çalışır.
    /// </summary>
    [HttpGet("{id}/gallery")]
    [ProducesResponseType(typeof(ApiResponse<List<string>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetGallery(string id, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return BadRequest(ApiResponse.Fail("Geçersiz üretici kimliği."));
        }

        if (await MustMaskContactsAsync(cancellationToken))
        {
            return StatusCode(StatusCodes.Status403Forbidden, ApiResponse.Fail(Messages.Auth.Forbidden));
        }

        // KeyNotFoundException → 404 eşlemesini ExceptionHandlingMiddleware yapar.
        var gallery = await _profileService.GetManufacturerGalleryAsync(id);
        return Ok(new ApiResponse<List<string>>(gallery));
    }

    private static string MaskFirstName(string? firstName)
    {
        if (string.IsNullOrWhiteSpace(firstName)) return "Üretici";
        return firstName.Substring(0, 1) + "•••";
    }

    private static string MaskLastName(string? lastName)
    {
        if (string.IsNullOrWhiteSpace(lastName)) return "";
        return lastName.Substring(0, 1) + "•••";
    }

    private static string MaskPhoneNumber(string? phone)
    {
        return "+90 (•••) ••• •• ••";
    }

    private static string MaskEmail(string? email)
    {
        return "•••••@•••••.com";
    }
}
