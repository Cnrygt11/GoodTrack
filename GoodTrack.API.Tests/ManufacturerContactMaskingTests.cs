using System.Collections.Generic;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using GoodTrack.API.Abstractions.Services;
using GoodTrack.API.Constants;
using GoodTrack.API.Controllers;
using GoodTrack.API.DTOs.Auth;
using GoodTrack.API.DTOs.Common;
using GoodTrack.API.Models;

namespace GoodTrack.API.Tests;

public class ManufacturerContactMaskingTests
{
    private const string Email = "atolye@example.com";

    private readonly Mock<IProfileService> _profiles = new();

    public ManufacturerContactMaskingTests()
    {
        _profiles
            .Setup(p => p.SearchManufacturersAsync(It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>()))
            .ReturnsAsync(() => new PagedResultDto<UserProfileDto>
            {
                Items = new List<UserProfileDto> { new() { Id = "m1", Username = "atolye", Email = Email } },
                TotalCount = 80,
                HasMore = true
            });
        _profiles.Setup(p => p.GetManufacturerGalleryAsync("m1")).ReturnsAsync(new List<string> { "gorsel" });
    }

    private ManufacturersController ControllerFor(string role, string plan)
    {
        var credits = new Mock<ICreditsService>();
        credits.Setup(c => c.GetOrCreateCreditsAsync("me", It.IsAny<CancellationToken>())).ReturnsAsync(new UserCredit { UserId = "me", Plan = plan });
        var identity = new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, "me"), new Claim(ClaimTypes.Role, role) }, "Test");
        return new ManufacturersController(_profiles.Object, credits.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) } }
        };
    }

    [Theory]
    [InlineData(Roles.Seller, SubscriptionPlan.Free, false)]
    [InlineData(Roles.Seller, SubscriptionPlan.Pro, true)]
    [InlineData(Roles.Seller, SubscriptionPlan.Enterprise, true)]
    [InlineData(Roles.Mfr, SubscriptionPlan.Free, false)]
    [InlineData(Roles.Admin, SubscriptionPlan.Free, true)]
    public async Task Directory_IsSearchableOnlyForPaidSellersAndAdmins(string role, string plan, bool allowed)
    {
        var controller = ControllerFor(role, plan);

        var response = await controller.Search("İzmir", "takı", "atolye", "name", true, true, page: 3, limit: 20);
        var gallery = await controller.GetGallery("m1");

        var body = response.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeOfType<ApiResponse<PagedResultDto<UserProfileDto>>>().Subject;
        (body.Data!.Items[0].Email == Email).Should().Be(allowed);
        body.Data.HasMore.Should().Be(allowed);
        body.Data.TotalCount.Should().Be(allowed ? 80 : 1);
        ((IStatusCodeActionResult)gallery).StatusCode.Should().Be(allowed ? StatusCodes.Status200OK : StatusCodes.Status403Forbidden);

        _profiles.Verify(p => p.SearchManufacturersAsync("İzmir", "takı", "atolye", "name", 3, 20, true, true), allowed ? Times.Once() : Times.Never());
        _profiles.Verify(p => p.GetManufacturerGalleryAsync("m1"), allowed ? Times.Once() : Times.Never());
    }
}
