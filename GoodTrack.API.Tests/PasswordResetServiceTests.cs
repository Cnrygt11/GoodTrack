using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using GoodTrack.API.Abstractions.Repositories;
using GoodTrack.API.Abstractions.Services;
using GoodTrack.API.Constants;
using GoodTrack.API.Models;
using GoodTrack.API.Services;

namespace GoodTrack.API.Tests;

public class PasswordResetServiceTests
{
    private const string NewPassword = "YeniSifre1!";

    private readonly Mock<IUserRepository> _users = new();
    private readonly Mock<IEmailOutboxRepository> _outbox = new();
    private readonly PasswordHasher<User> _hasher = new();
    private readonly User _user = new() { Id = "u1", Username = "ayse", Email = "ayse@example.com", RefreshToken = "R" };
    private OutboxEmail? _sent;

    private PasswordResetService Create(bool configured = true)
    {
        var values = configured
            ? new Dictionary<string, string?>
            {
                ["App:PublicUrl"] = "https://app.example.com/",
                ["EmailSettings:SmtpServer"] = "smtp",
                ["EmailSettings:SenderEmail"] = "no-reply@example.com",
            }
            : new Dictionary<string, string?>();
        _users.Setup(r => r.GetByEmailAsync("ayse@example.com", It.IsAny<CancellationToken>())).ReturnsAsync(_user);
        _users.Setup(r => r.GetByPasswordResetTokenHashAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string hash, CancellationToken _) => hash == _user.PasswordResetTokenHash ? _user : null);
        _outbox.Setup(o => o.Add(It.IsAny<OutboxEmail>())).Callback<OutboxEmail>(m => _sent = m);
        return new PasswordResetService(_users.Object, _hasher, _outbox.Object, Mock.Of<IEmailOutboxSignal>(),
            new ConfigurationBuilder().AddInMemoryCollection(values).Build(), Mock.Of<ILogger<PasswordResetService>>());
    }

    private string SentToken()
    {
        var body = _sent!.HtmlBody;
        var start = body.IndexOf("#token=", StringComparison.Ordinal) + "#token=".Length;
        return body[start..body.IndexOf('"', start)];
    }

    [Fact]
    public async Task ResetLink_ChangesPassword_EndsSessions_AndWorksOnce()
    {
        var service = Create();
        await service.RequestAsync(" Ayse@Example.com ");
        var token = SentToken();
        _sent!.HtmlBody.Should().Contain("https://app.example.com/reset-password#token=");
        _user.PasswordResetTokenHash.Should().NotBe(token);

        await service.ResetAsync(token, NewPassword, NewPassword);

        _hasher.VerifyHashedPassword(_user, _user.PasswordHash, NewPassword).Should().Be(PasswordVerificationResult.Success);
        _user.TokenVersion.Should().Be(1);
        _user.RefreshToken.Should().BeEmpty();
        var again = () => service.ResetAsync(token, NewPassword, NewPassword);
        await again.Should().ThrowAsync<BusinessRuleException>();
    }

    [Fact]
    public async Task ExpiredLink_IsRejected()
    {
        var service = Create();
        await service.RequestAsync(_user.Email);
        _user.PasswordResetExpiresAt = DateTime.UtcNow.AddSeconds(-1);

        var act = () => service.ResetAsync(SentToken(), NewPassword, NewPassword);

        (await act.Should().ThrowAsync<BusinessRuleException>()).WithMessage(Messages.Auth.PasswordResetInvalid);
    }

    [Fact]
    public async Task UnknownEmail_LooksTheSame_AndSendsNothing()
    {
        await Create().RequestAsync("yok@example.com");
        _sent.Should().BeNull();
    }

    [Theory]
    [InlineData(Roles.Seller, true, true)]
    [InlineData(Roles.Mfr, true, true)]
    [InlineData(Roles.Admin, true, false)]
    [InlineData(Roles.Seller, false, false)]
    public async Task AdminLink_WorksWithoutEmailSettings_OnlyForActiveNonAdmins(string role, bool active, bool allowed)
    {
        var service = Create(configured: false);
        _user.Role = role;
        _user.IsActive = active;
        _users.Setup(r => r.GetByUsernameAsync("ayse", It.IsAny<CancellationToken>())).ReturnsAsync(_user);

        var create = () => service.CreateForUserAsync(" Ayse ");

        if (!allowed)
        {
            await create.Should().ThrowAsync<BusinessRuleException>();
            _user.PasswordResetTokenHash.Should().BeNull();
            return;
        }

        var first = await create();
        var second = await create();
        var useFirst = () => service.ResetAsync(first.Token, NewPassword, NewPassword);
        await useFirst.Should().ThrowAsync<BusinessRuleException>();
        await service.ResetAsync(second.Token, NewPassword, NewPassword);
        _user.TokenVersion.Should().Be(1);
        _sent.Should().BeNull();
    }

    [Fact]
    public async Task AdminLink_UnknownUser_IsReported()
    {
        var act = () => Create(configured: false).CreateForUserAsync("yok");
        await act.Should().ThrowAsync<KeyNotFoundException>();
    }

    [Fact]
    public async Task MissingEmailConfiguration_IsReported()
    {
        var act = () => Create(configured: false).RequestAsync(_user.Email);
        (await act.Should().ThrowAsync<BusinessRuleException>()).WithMessage(Messages.Auth.PasswordResetUnavailable);
    }
}
