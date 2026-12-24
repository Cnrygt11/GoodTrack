using System;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using Moq;
using Xunit;
using GoodTrack.API.Abstractions.Repositories;
using GoodTrack.API.Abstractions.Services;
using GoodTrack.API.Constants;
using GoodTrack.API.Models;
using GoodTrack.API.Services;
using GoodTrack.API.DTOs.Auth;

namespace GoodTrack.API.Tests;

public class AuthServiceTests
{
    private readonly Mock<IUserRepository> _userRepositoryMock;
    private readonly Mock<IPasswordHasher<User>> _passwordHasherMock;
    private readonly Mock<IEtsyConnectionRepository> _etsyConnectionRepositoryMock;
    private readonly Mock<IConfiguration> _configurationMock;
    private readonly Mock<ILogger<AuthService>> _loggerMock;
    private readonly AuthService _authService;

    public AuthServiceTests()
    {
        _userRepositoryMock = new Mock<IUserRepository>();
        _passwordHasherMock = new Mock<IPasswordHasher<User>>();
        _etsyConnectionRepositoryMock = new Mock<IEtsyConnectionRepository>();
        _configurationMock = new Mock<IConfiguration>();
        _loggerMock = new Mock<ILogger<AuthService>>();

        _authService = new AuthService(
            _userRepositoryMock.Object,
            _passwordHasherMock.Object,
            _etsyConnectionRepositoryMock.Object,
            _configurationMock.Object,
            _loggerMock.Object);
    }

    [Theory]
    [InlineData("123", "Şifre en az 8, en fazla 20 karakter uzunluğunda olmalı")] // too short
    [InlineData("lowercase123!", "Şifre en az 8, en fazla 20 karakter uzunluğunda olmalı")] // no uppercase
    [InlineData("UPPERCASE123!", "Şifre en az 8, en fazla 20 karakter uzunluğunda olmalı")] // no lowercase
    [InlineData("NoSpecialChar123", "Şifre en az 8, en fazla 20 karakter uzunluğunda olmalı")] // no special character
    public async Task RegisterAsync_InvalidPasswordPolicy_ShouldThrowArgumentException(string password, string expectedMessagePart)
    {
        // Arrange
        var request = new RegisterRequest
        {
            Username = "testuser",
            Password = password,
            ConfirmPassword = password,
            Email = "test@example.com",
            PhoneNumber = "+905555555555",
            FirstName = "Test",
            LastName = "User",
            Role = Roles.Seller
        };

        // Act & Assert
        var act = () => _authService.RegisterAsync(request);
        var exception = await act.Should().ThrowAsync<ArgumentException>();
        exception.And.Message.Should().Contain(expectedMessagePart);
    }

    [Fact]
    public async Task RegisterAsync_ValidRequest_ShouldHashPasswordAndSaveUser()
    {
        // Arrange
        var request = new RegisterRequest
        {
            Username = "validuser",
            Password = "ValidPassword123!",
            ConfirmPassword = "ValidPassword123!",
            Email = "valid@example.com",
            PhoneNumber = "+905555555555",
            FirstName = "Valid",
            LastName = "User",
            Role = Roles.Seller
        };

        _userRepositoryMock
            .Setup(r => r.GetByUsernameAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((User)null!);

        _userRepositoryMock
            .Setup(r => r.GetByEmailAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((User)null!);

        _passwordHasherMock
            .Setup(h => h.HashPassword(It.IsAny<User>(), It.IsAny<string>()))
            .Returns("hashed_password");

        // Act
        await _authService.RegisterAsync(request);

        // Assert
        _userRepositoryMock.Verify(r => r.SaveAsync(It.Is<User>(u =>
            u.Username == "validuser" &&
            u.Email == "valid@example.com" &&
            u.PasswordHash == "hashed_password" &&
            u.Role == Roles.Seller
        )), Times.Once);
    }

    [Theory]
    [InlineData("ayse@atolye.istanbul", true)]
    [InlineData("ayse@atolye.com.tr", true)]
    [InlineData("ayse@atolye", false)]
    [InlineData("ayse@atolye.c", false)]
    [InlineData("ayse@atolye..com", false)]
    public void EmailPattern_AcceptsEveryRealTopLevelDomain(string email, bool isValid)
    {
        ValidationPatterns.Email().IsMatch(email).Should().Be(isValid);
    }

    [Fact]
    public async Task RegisterAsync_AdminRole_ShouldBeRejectedEvenWhenLegacySecretIsConfigured()
    {
        _configurationMock.Setup(c => c["ADMIN_REGISTRATION_SECRET"]).Returns("legacy-secret");
        var request = new RegisterRequest
        {
            Username = "wannabe",
            Password = "ValidPassword123!",
            ConfirmPassword = "ValidPassword123!",
            Email = "wannabe@example.com",
            PhoneNumber = "+905555555555",
            FirstName = "Wanna",
            LastName = "Be",
            Role = Roles.Admin
        };

        var act = () => _authService.RegisterAsync(request);

        (await act.Should().ThrowAsync<ArgumentException>()).And.Message.Should().Contain("Geçersiz rol");
        _userRepositoryMock.Verify(r => r.SaveAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(Roles.Seller)]
    [InlineData(Roles.Mfr)]
    public async Task PromoteToAdminAsync_ActiveUser_ShouldSetRoleAndRevokeRefreshToken(string role)
    {
        var user = new User
        {
            Id = "u1",
            Username = "member",
            Role = role,
            RefreshToken = "hash",
            RefreshTokenExpiryTime = DateTime.UtcNow.AddDays(1)
        };
        _userRepositoryMock.Setup(r => r.GetByIdAsync("u1", It.IsAny<CancellationToken>())).ReturnsAsync(user);
        _etsyConnectionRepositoryMock.Setup(r => r.GetAllForUserAsync("u1", It.IsAny<CancellationToken>())).ReturnsAsync(new List<EtsyConnection>());

        (await _authService.PromoteToAdminAsync("u1")).Should().Be("member");

        user.Role.Should().Be(Roles.Admin);
        user.RefreshToken.Should().BeEmpty();
        user.RefreshTokenExpiryTime.Should().BeNull();
        _userRepositoryMock.Verify(r => r.SaveAsync(user, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task PromoteToAdminAsync_IneligibleUser_ShouldThrowWithoutSaving()
    {
        var users = new Dictionary<string, User>
        {
            ["admin"] = new() { Id = "admin", Role = Roles.Admin },
            ["unverified"] = new() { Id = "unverified", Role = Roles.Seller, IsActive = false },
            ["deactivated"] = new() { Id = "deactivated", Role = Roles.Seller, DeactivatedAt = DateTime.UtcNow }
        };
        _userRepositoryMock.Setup(r => r.GetByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string id, CancellationToken _) => users.GetValueOrDefault(id));

        foreach (var id in users.Keys)
        {
            await Assert.ThrowsAsync<BusinessRuleException>(() => _authService.PromoteToAdminAsync(id));
        }
        await Assert.ThrowsAsync<KeyNotFoundException>(() => _authService.PromoteToAdminAsync("missing"));

        _userRepositoryMock.Verify(r => r.SaveAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task RefreshTokenAsync_ValidTokenAndHashedRefreshTokenMatches_ShouldSucceed()
    {
        // Arrange
        var userId = "user-123";
        var plainRefreshToken = "plain_refresh_token_123";
        var bytes = System.Text.Encoding.UTF8.GetBytes(plainRefreshToken);
        var hash = System.Security.Cryptography.SHA256.HashData(bytes);
        var hashedToken = Convert.ToHexString(hash);

        var user = new User
        {
            Id = userId,
            Username = "testuser",
            Role = Roles.Seller,
            RefreshToken = hashedToken,
            RefreshTokenExpiryTime = DateTime.UtcNow.AddDays(1),
            IsActive = true
        };

        _userRepositoryMock
            .Setup(r => r.GetByIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        var jwtKey = "super_secret_key_123_super_secret_key_123";
        Environment.SetEnvironmentVariable("JWT_KEY", jwtKey);

        _configurationMock.Setup(c => c["Jwt:Key"]).Returns(jwtKey);
        _configurationMock.Setup(c => c["Jwt:Issuer"]).Returns("GoodTrack");
        _configurationMock.Setup(c => c["Jwt:Audience"]).Returns("GoodTrackUsers");

        _userRepositoryMock
            .Setup(r => r.GetByUsernameAsync("testuser", It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);
        _passwordHasherMock
            .Setup(h => h.VerifyHashedPassword(user, user.PasswordHash, "password"))
            .Returns(PasswordVerificationResult.Success);

        var loginRes = await _authService.LoginAsync(new LoginRequest { Username = "testuser", Password = "password" });
        var jwtToken = loginRes.Token;
        var returnedRefreshToken = loginRes.RefreshToken;

        var refreshRequest = new TokenRefreshRequest
        {
            Token = jwtToken,
            RefreshToken = returnedRefreshToken
        };

        // Act
        var refreshRes = await _authService.RefreshTokenAsync(refreshRequest);

        // Assert
        refreshRes.Should().NotBeNull();
        refreshRes.Token.Should().NotBeNullOrEmpty();
        refreshRes.RefreshToken.Should().NotBeNullOrEmpty();
        refreshRes.RefreshToken.Should().NotBe(returnedRefreshToken);

        // Clean up env
        Environment.SetEnvironmentVariable("JWT_KEY", null);
    }

    [Fact]
    public async Task Login_DeactivatedUser_CorrectPassword_ReactivatesAndReenablesEtsy()
    {
        var user = new User
        {
            Id = "u1",
            Username = "testuser",
            PasswordHash = "hash",
            Role = Roles.Seller,
            IsActive = true,
            DeactivatedAt = DateTime.UtcNow.AddDays(-3) // deaktive
        };

        var jwtKey = "super_secret_key_123_super_secret_key_123";
        Environment.SetEnvironmentVariable("JWT_KEY", jwtKey);
        _configurationMock.Setup(c => c["Jwt:Key"]).Returns(jwtKey);

        _userRepositoryMock.Setup(r => r.GetByUsernameAsync("testuser", It.IsAny<CancellationToken>())).ReturnsAsync(user);
        _passwordHasherMock.Setup(h => h.VerifyHashedPassword(user, "hash", "password")).Returns(PasswordVerificationResult.Success);

        var connections = new List<EtsyConnection> { new() { IsActive = false } };
        _etsyConnectionRepositoryMock.Setup(r => r.GetAllForUserAsync("u1", It.IsAny<CancellationToken>())).ReturnsAsync(connections);

        var result = await _authService.LoginAsync(new LoginRequest { Username = "testuser", Password = "password" });

        result.Token.Should().NotBeNullOrEmpty();
        user.DeactivatedAt.Should().BeNull();                 // reaktive oldu
        connections.Should().OnlyContain(c => c.IsActive);    // Etsy geri açıldı
        _etsyConnectionRepositoryMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);

        Environment.SetEnvironmentVariable("JWT_KEY", null);
    }

    private User SetupUser(string refreshToken)
    {
        var user = new User
        {
            Id = "u1",
            Username = "ayse",
            Role = Roles.Seller,
            PasswordHash = "hash",
            RefreshToken = AuthService.HashToken(refreshToken),
            RefreshTokenExpiryTime = DateTime.UtcNow.AddDays(1)
        };
        _userRepositoryMock.Setup(r => r.GetByIdAsync("u1", It.IsAny<CancellationToken>())).ReturnsAsync(user);
        _configurationMock.Setup(c => c["Jwt:Key"]).Returns("test_jwt_key_with_at_least_32_characters");
        _configurationMock.Setup(c => c["Jwt:Issuer"]).Returns("issuer");
        _configurationMock.Setup(c => c["Jwt:Audience"]).Returns("audience");
        return user;
    }

    [Fact]
    public async Task Logout_WithTokenOfAnotherDevice_KeepsCurrentSession()
    {
        var user = SetupUser("new-device");

        await _authService.LogoutAsync("u1", "old-device");
        user.RefreshToken.Should().NotBeEmpty();

        await _authService.LogoutAsync("u1", "new-device");
        user.RefreshToken.Should().BeEmpty();
    }

    [Fact]
    public async Task ChangePassword_InvalidatesOldTokensAndReturnsNewSession()
    {
        var user = SetupUser("current");
        var oldRefreshHash = user.RefreshToken;
        _passwordHasherMock.Setup(h => h.VerifyHashedPassword(user, "hash", "OldPass123!")).Returns(PasswordVerificationResult.Success);
        _passwordHasherMock.Setup(h => h.HashPassword(user, "NewPass123!")).Returns("new-hash");

        var session = await _authService.ChangePasswordAsync("u1", "OldPass123!", "NewPass123!", "NewPass123!");

        user.TokenVersion.Should().Be(1);
        user.PasswordHash.Should().Be("new-hash");
        user.RefreshToken.Should().NotContain(oldRefreshHash).And.Contain(AuthService.HashToken(session.RefreshToken));
        session.Token.Should().NotBeNullOrEmpty();
    }

    /// <summary>Şifresi "password" olan ve giriş yapabilen kullanıcı.</summary>
    private User SetupSignIn()
    {
        var user = SetupUser("unused");
        user.RefreshToken = string.Empty;
        _userRepositoryMock.Setup(r => r.GetByUsernameAsync("ayse", It.IsAny<CancellationToken>())).ReturnsAsync(user);
        _passwordHasherMock.Setup(h => h.VerifyHashedPassword(user, It.IsAny<string>(), "password")).Returns(PasswordVerificationResult.Success);
        return user;
    }

    private Task<LoginResponse> SignInAsync() => _authService.LoginAsync(new LoginRequest { Username = "ayse", Password = "password" });

    private Task<LoginResponse> RefreshAsync(LoginResponse session)
        => _authService.RefreshTokenAsync(new TokenRefreshRequest { Token = session.Token, RefreshToken = session.RefreshToken });

    [Fact]
    public async Task Refresh_SignedInOnPhoneAndComputer_BothStaySignedIn()
    {
        SetupSignIn();
        var computer = await SignInAsync();
        var phone = await SignInAsync();

        computer = await RefreshAsync(computer);
        await RefreshAsync(phone);
        var act = () => RefreshAsync(computer);

        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task Refresh_AfterTheNewTokenIsUsed_OldTokenIsRejected()
    {
        SetupSignIn();
        var first = await SignInAsync();
        var second = await RefreshAsync(first);
        await RefreshAsync(second);

        var act = () => RefreshAsync(first);

        await act.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [Fact]
    public async Task Refresh_PageClosedBeforeTheAnswerArrived_SessionContinues()
    {
        SetupSignIn();
        var session = await SignInAsync();
        await RefreshAsync(session); // yanıt tarayıcıya ulaşmadı

        var renewed = await RefreshAsync(session);

        await ((Func<Task>)(() => RefreshAsync(renewed))).Should().NotThrowAsync();
    }

    [Fact]
    public async Task Refresh_SentTwiceAtOnce_BothAnswersCarryTheSameToken()
    {
        SetupSignIn();
        var session = await SignInAsync();

        var first = await RefreshAsync(session);
        var second = await RefreshAsync(session);

        // Hangi yanıt sayfaya ulaşırsa ulaşsın oturum sürer.
        second.RefreshToken.Should().Be(first.RefreshToken).And.NotBe(session.RefreshToken);
    }

    [Fact]
    public async Task Refresh_AnswerLostManyTimes_DoesNotSignOutOtherDevices()
    {
        SetupSignIn();
        var computer = await SignInAsync();
        var phone = await SignInAsync();

        for (var i = 0; i < 20; i++) await RefreshAsync(phone);

        await ((Func<Task>)(() => RefreshAsync(computer))).Should().NotThrowAsync();
    }

    [Fact]
    public async Task Refresh_AnotherRequestSavedTheUserMeanwhile_IsRetried()
    {
        SetupSignIn();
        var session = await SignInAsync();
        _userRepositoryMock.SetupSequence(r => r.SaveAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException())
            .Returns(Task.CompletedTask);

        var act = () => RefreshAsync(session);

        await act.Should().NotThrowAsync();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Logout_AfterRenewal_NeitherTokenWorks(bool withNewToken)
    {
        SetupSignIn();
        var session = await SignInAsync();
        var renewed = await RefreshAsync(session);

        await _authService.LogoutAsync("u1", (withNewToken ? renewed : session).RefreshToken);

        await ((Func<Task>)(() => RefreshAsync(session))).Should().ThrowAsync<UnauthorizedAccessException>();
        await ((Func<Task>)(() => RefreshAsync(renewed))).Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [Fact]
    public async Task Logout_EndsOnlyThatDevice()
    {
        SetupSignIn();
        var computer = await SignInAsync();
        var phone = await SignInAsync();

        await _authService.LogoutAsync("u1", phone.RefreshToken);

        await ((Func<Task>)(() => RefreshAsync(phone))).Should().ThrowAsync<UnauthorizedAccessException>();
        await ((Func<Task>)(() => RefreshAsync(computer))).Should().NotThrowAsync();
    }

    [Fact]
    public async Task LogoutExpiredSession_ExpiredAccessToken_EndsOnlyThatDevice()
    {
        var user = SetupSignIn();
        var computer = await SignInAsync();
        var phone = await SignInAsync();

        await _authService.LogoutExpiredSessionAsync(CreateExpiredToken(user.Id), phone.RefreshToken);

        await ((Func<Task>)(() => RefreshAsync(phone))).Should().ThrowAsync<UnauthorizedAccessException>();
        await ((Func<Task>)(() => RefreshAsync(computer))).Should().NotThrowAsync();
    }

    [Fact]
    public async Task LogoutExpiredSession_TokenSignedWithAnotherKey_IsRejected()
    {
        var user = SetupSignIn();
        var session = await SignInAsync();
        var forged = CreateExpiredToken(user.Id, "another_jwt_key_with_at_least_32_characters");

        var act = () => _authService.LogoutExpiredSessionAsync(forged, session.RefreshToken);

        await act.Should().ThrowAsync<SecurityTokenException>();
        await ((Func<Task>)(() => RefreshAsync(session))).Should().NotThrowAsync();
    }

    private static string CreateExpiredToken(string userId, string key = "test_jwt_key_with_at_least_32_characters")
    {
        var credentials = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)), SecurityAlgorithms.HmacSha256);
        return new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(
            "issuer",
            "audience",
            [new Claim(ClaimTypes.NameIdentifier, userId)],
            expires: DateTime.UtcNow.AddHours(-1),
            signingCredentials: credentials));
    }

    [Theory]
    [InlineData("password", Messages.Auth.AccountInactive)]
    [InlineData("wrong", Messages.Auth.InvalidCredentials)] // Kapalı hesabın varlığı şifreyi bilmeyene söylenmez.
    public async Task Login_ClosedAccount_IsExplainedOnlyToItsOwner(string password, string expectedMessage)
    {
        var user = SetupSignIn();
        user.IsActive = false;

        var act = () => _authService.LoginAsync(new LoginRequest { Username = "ayse", Password = password });

        (await act.Should().ThrowAsync<UnauthorizedAccessException>()).WithMessage(expectedMessage);
    }

    [Fact]
    public async Task ChangePassword_SignsOutOtherDevices()
    {
        var user = SetupSignIn();
        var phone = await SignInAsync();
        _passwordHasherMock.Setup(h => h.VerifyHashedPassword(user, It.IsAny<string>(), "OldPass123!")).Returns(PasswordVerificationResult.Success);
        _passwordHasherMock.Setup(h => h.HashPassword(user, "NewPass123!")).Returns("new-hash");

        await _authService.ChangePasswordAsync("u1", "OldPass123!", "NewPass123!", "NewPass123!");

        await ((Func<Task>)(() => RefreshAsync(phone))).Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [Fact]
    public async Task Refresh_SessionOpenedBeforeMultiDeviceSupport_Continues()
    {
        var user = SetupSignIn();
        var session = await SignInAsync();
        user.RefreshToken = AuthService.HashToken(session.RefreshToken); // önceki sürümün sakladığı biçim
        user.RefreshTokenExpiryTime = DateTime.UtcNow.AddDays(1);

        var act = () => RefreshAsync(session);

        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task Refresh_ExpiredSession_IsRejected()
    {
        var user = SetupSignIn();
        var session = await SignInAsync();
        user.RefreshToken = AuthService.HashToken(session.RefreshToken);
        user.RefreshTokenExpiryTime = DateTime.UtcNow.AddMinutes(-1);

        var act = () => RefreshAsync(session);

        await act.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [Fact]
    public async Task Login_OnManyDevices_KeepsTheNewestAndFitsTheColumn()
    {
        var user = SetupSignIn();
        var oldest = await SignInAsync();
        LoginResponse newest = oldest;
        for (var i = 0; i < 20; i++) newest = await SignInAsync();

        user.RefreshToken.Length.Should().BeLessThanOrEqualTo(500);
        await ((Func<Task>)(() => RefreshAsync(newest))).Should().NotThrowAsync();
        await ((Func<Task>)(() => RefreshAsync(oldest))).Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [Fact]
    public async Task Register_SameUsernameTakenMeanwhile_IsReportedAsTaken()
    {
        var request = new RegisterRequest
        {
            Username = "ayse",
            Email = "ayse@example.com",
            Password = "Password123!",
            ConfirmPassword = "Password123!",
            PhoneNumber = "+905551112233",
            FirstName = "Ayşe",
            LastName = "Yılmaz",
            Role = Roles.Seller
        };
        _userRepositoryMock.SetupSequence(r => r.GetByUsernameAsync("ayse", It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null)
            .ReturnsAsync(new User { Username = "ayse" });
        _userRepositoryMock.Setup(r => r.SaveAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new Microsoft.EntityFrameworkCore.DbUpdateException());

        var act = () => _authService.RegisterAsync(request);

        await act.Should().ThrowAsync<ArgumentException>().WithMessage(Messages.Auth.UsernameInUse);
    }
}
