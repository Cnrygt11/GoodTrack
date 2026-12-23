using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using GoodTrack.API.Abstractions.Services;
using GoodTrack.API.Controllers;
using GoodTrack.API.DTOs.Etsy;
using GoodTrack.API.Models;

namespace GoodTrack.API.Tests;

/// <summary>Etsy izin sayfasından dönüş: her durumda satıcı GoodTrack ekranına geri gelir.</summary>
public class EtsyAuthControllerTests
{
    private const string Frontend = "https://goodtrack.example/seller/profile?tab=integrations";
    private readonly Mock<IEtsyService> _etsy = new();
    private readonly EtsyAuthController _controller;

    public EtsyAuthControllerTests()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Etsy:Keystring"] = "key",
            ["Etsy:SharedSecret"] = "secret",
            ["Cors:AllowedOrigins:0"] = "https://goodtrack-client.example"
        }).Build();
        _controller = new EtsyAuthController(_etsy.Object, NullLogger<EtsyAuthController>.Instance, configuration)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, "u1") }, "test"))
                }
            }
        };
        _controller.Request.Scheme = "https";
        _controller.Request.Host = new HostString("goodtrack.example");
        _etsy.Setup(e => e.ConsumeOAuthStateAsync("state-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PendingConnectionState
            {
                UserId = "u1",
                CodeVerifier = "verifier",
                CallbackUrl = "https://goodtrack.example/api/etsyauth/callback",
                FrontendUrl = Frontend
            });
        _etsy.Setup(e => e.GenerateOAuthUrlAsync("u1", "key", It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("https://www.etsy.com/oauth/connect?state=1");
    }

    [Fact]
    public async Task Callback_SellerDeniesAccess_ReturnsToTheAppAndEndsTheAttempt()
    {
        var result = await _controller.Callback(code: null, state: "state-1", error: "access_denied", CancellationToken.None);

        result.Should().BeOfType<RedirectResult>().Which.Url.Should().Be(Frontend + "&etsy_connected=false&reason=denied");
        _etsy.Verify(e => e.ConsumeOAuthStateAsync("state-1", It.IsAny<CancellationToken>()), Times.Once);
        _etsy.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Callback_UnknownState_ReturnsToTheAppInsteadOfRawJson()
    {
        var result = await _controller.Callback(code: "code", state: "stale", error: null, CancellationToken.None);

        result.Should().BeOfType<RedirectResult>().Which.Url
            .Should().Be("/seller/profile?tab=integrations&etsy_connected=false&reason=expired");
    }

    [Theory]
    [InlineData(false, "failed", null)]
    [InlineData(true, "failed", "Kullanıcıya ait Etsy mağazası bulunamadı.")]
    public async Task Callback_ConnectionFails_ShowsOnlyMessagesWrittenForUsers(bool businessError, string reason, string? shown)
    {
        Exception failure = businessError
            ? new BusinessRuleException(shown!)
            : new InvalidOperationException("Etsy token exchange failed: {secret detail}");
        _etsy.Setup(e => e.ExchangeCodeForTokensAsync("u1", "key", "secret", "code", "verifier", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(failure);

        var result = await _controller.Callback("code", "state-1", null, CancellationToken.None);

        var expected = $"{Frontend}&etsy_connected=false&reason={reason}" + (shown == null ? "" : "&error=" + Uri.EscapeDataString(shown));
        result.Should().BeOfType<RedirectResult>().Which.Url.Should().Be(expected);
    }

    [Theory]
    [InlineData("https://goodtrack.example/seller/profile", true)] // arayüz API ile aynı adreste sunulur
    [InlineData("https://goodtrack-client.example/seller/profile", true)]
    [InlineData("https://evil.example/seller/profile", false)]
    public async Task Connect_AcceptsOwnAddressAndListedOrigins(string frontendUrl, bool accepted)
    {
        var result = await _controller.Connect(
            new ConnectRequestDto { CallbackUrl = "https://goodtrack.example/api/etsyauth/callback", FrontendUrl = frontendUrl }, CancellationToken.None);

        (result is OkObjectResult).Should().Be(accepted);
    }
}
