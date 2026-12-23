using System.Collections.Generic;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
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

    [Theory]
    [InlineData(Roles.Seller, SubscriptionPlan.Free, false)]
    [InlineData(Roles.Seller, SubscriptionPlan.Pro, true)]
    [InlineData(Roles.Mfr, SubscriptionPlan.Free, false)]
    [InlineData(Roles.Admin, SubscriptionPlan.Free, true)]
    public async Task Search_ShowsContactsOnlyToPaidSellersAndAdmins(string role, string plan, bool visible)
    {
        var profiles = new Mock<IProfileService>();
        profiles
            .Setup(p => p.SearchManufacturersAsync(It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>()))
            .ReturnsAsync(new PagedResultDto<UserProfileDto> { Items = new List<UserProfileDto> { new() { Id = "m1", Username = "atolye", Email = Email } } });
        var credits = new Mock<ICreditsService>();
        credits.Setup(c => c.GetOrCreateCreditsAsync("me", It.IsAny<CancellationToken>())).ReturnsAsync(new UserCredit { UserId = "me", Plan = plan });
        var identity = new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, "me"), new Claim(ClaimTypes.Role, role) }, "Test");
        var controller = new ManufacturersController(Mock.Of<IConnectionService>(), profiles.Object, credits.Object, Mock.Of<ILogger<ManufacturersController>>())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) } }
        };

        var response = await controller.Search(null, null, null, null, false, false);

        var body = response.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeOfType<ApiResponse<PagedResultDto<UserProfileDto>>>().Subject;
        (body.Data!.Items[0].Email == Email).Should().Be(visible);
    }
}
