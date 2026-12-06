using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Tomatime.Api.Controllers;
using Tomatime.Api.DTOs;
using Tomatime.Api.Services;

namespace Tomatime.Api.Tests;

public sealed class AuthControllerTests
{
    private static readonly AuthSessionTokens Tokens = new(
        new AuthResponse(7, "Jane", "jane@example.com", "access", DateTimeOffset.UtcNow.AddMinutes(15)),
        "refresh-token",
        DateTimeOffset.UtcNow.AddDays(30));

    [Fact]
    public async Task SignupAndLoginMapMissingAccountsAndSetSecureRefreshCookiesOnSuccess()
    {
        var service = new FakeAuth { Session = null };
        var controller = CreateController(service);
        Assert.IsType<ConflictObjectResult>((await controller.Signup(new("Jane", "jane@example.com", "password"))).Result);
        Assert.True(string.IsNullOrEmpty(controller.Response.Headers.SetCookie.ToString()));

        service.Session = Tokens;
        var signup = Assert.IsType<OkObjectResult>((await controller.Signup(new("Jane", "jane@example.com", "password"))).Result);
        Assert.Equal(Tokens.Response, signup.Value);
        AssertSecureRefreshCookie(controller.Response.Headers.SetCookie!, "refresh-token");

        controller = CreateController(service);
        service.Session = null;
        Assert.IsType<UnauthorizedObjectResult>((await controller.Login(new("jane@example.com", "wrong"))).Result);
        service.Session = Tokens;
        var login = Assert.IsType<OkObjectResult>((await controller.Login(new("jane@example.com", "password"))).Result);
        Assert.Equal(Tokens.Response, login.Value);
        AssertSecureRefreshCookie(controller.Response.Headers.SetCookie!, "refresh-token");
        Assert.Equal("jane@example.com", service.LoginRequest!.Email);
    }

    [Fact]
    public async Task RefreshRequiresMarkerAndTokenThenRotatesOrClearsCookie()
    {
        var service = new FakeAuth { Session = Tokens };
        var controller = CreateController(service);
        controller.Request.Headers.Cookie = "__Secure-tomatime-refresh=old-token";
        Assert.IsType<BadRequestResult>((await controller.Refresh()).Result);
        Assert.Null(service.RefreshToken);

        controller.Request.Headers["X-Tomatime-Refresh"] = "1";
        var refreshed = Assert.IsType<OkObjectResult>((await controller.Refresh()).Result);
        Assert.Equal(Tokens.Response, refreshed.Value);
        Assert.Equal("old-token", service.RefreshToken);
        AssertSecureRefreshCookie(controller.Response.Headers.SetCookie!, "refresh-token");

        service.Session = null;
        controller = CreateController(service);
        controller.Request.Headers["X-Tomatime-Refresh"] = "1";
        controller.Request.Headers.Cookie = "__Secure-tomatime-refresh=expired-token";
        Assert.IsType<UnauthorizedResult>((await controller.Refresh()).Result);
        string clearCookie = controller.Response.Headers.SetCookie.ToString();
        Assert.Contains("Max-Age=0", clearCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("expires=Thu, 01 Jan 1970", clearCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("expired-token", service.RefreshToken);
    }

    [Fact]
    public async Task LogoutRequiresMarkerAndForgotAndResetReturnNonEnumeratingResponses()
    {
        var service = new FakeAuth();
        var controller = CreateController(service);
        Assert.IsType<BadRequestResult>(await controller.Logout());
        Assert.Null(service.RevokedToken);

        controller.Request.Headers["X-Tomatime-Refresh"] = "1";
        controller.Request.Headers.Cookie = "__Secure-tomatime-refresh=to-revoke";
        Assert.IsType<NoContentResult>(await controller.Logout());
        Assert.Equal("to-revoke", service.RevokedToken);
        Assert.Contains("Max-Age=0", controller.Response.Headers.SetCookie.ToString(), StringComparison.OrdinalIgnoreCase);

        var forgot = Assert.IsType<OkObjectResult>(await controller.ForgotPassword(new("missing@example.com")));
        Assert.Contains("If the email exists", forgot.Value!.GetType().GetProperty("message")!.GetValue(forgot.Value)!.ToString());
        Assert.Equal("missing@example.com", service.ForgotRequest!.Email);
        Assert.IsType<OkObjectResult>(await controller.ResetPassword(new("token", "new-password")));
        service.ResetResult = false;
        Assert.IsType<BadRequestObjectResult>(await controller.ResetPassword(new("expired", "new-password")));
    }

    private static AuthController CreateController(FakeAuth service) => new(service)
    {
        ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
    };

    private static void AssertSecureRefreshCookie(string cookie, string value)
    {
        Assert.Contains($"__Secure-tomatime-refresh={value}", cookie);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=lax", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/api/auth", cookie, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class FakeAuth : IAuthService
    {
        public AuthSessionTokens? Session { get; set; }
        public LoginRequest? LoginRequest { get; private set; }
        public string? RefreshToken { get; private set; }
        public string? RevokedToken { get; private set; }
        public ForgotPasswordRequest? ForgotRequest { get; private set; }
        public bool ResetResult { get; set; } = true;

        public Task<AuthSessionTokens?> SignupAsync(SignupRequest request) => Task.FromResult(Session);
        public Task<AuthSessionTokens?> LoginAsync(LoginRequest request)
        {
            LoginRequest = request;
            return Task.FromResult(Session);
        }
        public Task<AuthSessionTokens?> RefreshAsync(string? refreshToken)
        {
            RefreshToken = refreshToken;
            return Task.FromResult(Session);
        }
        public Task RevokeRefreshTokenAsync(string? refreshToken)
        {
            RevokedToken = refreshToken;
            return Task.CompletedTask;
        }
        public Task RequestPasswordResetAsync(ForgotPasswordRequest request)
        {
            ForgotRequest = request;
            return Task.CompletedTask;
        }
        public Task<bool> ResetPasswordAsync(ResetPasswordRequest request) => Task.FromResult(ResetResult);
    }
}
