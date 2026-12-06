using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Tomatime.Api.Controllers;
using Tomatime.Api.DTOs;
using Tomatime.Api.Services;

namespace Tomatime.Api.Tests;

public sealed class PushControllerTests
{
    [Fact]
    public void KeyReportsMissingConfigurationOrReturnsPublicKey()
    {
        var unconfigured = CreateController(new Dictionary<string, string?>());
        Assert.Equal(503, Assert.IsType<ObjectResult>(unconfigured.Key()).StatusCode);

        var configured = CreateController(ValidSettings());
        var response = Assert.IsType<OkObjectResult>(configured.Key());
        Assert.Equal("public-key", response.Value!.GetType().GetProperty("publicKey")!.GetValue(response.Value));
    }

    [Fact]
    public async Task SubscriptionRequiresIdentityConfigurationAndValidEndpoint()
    {
        var request = new PushDeviceRequest("https://fcm.googleapis.com/push/send/token", Key(65), Key(16), "es");
        var unconfigured = CreateController(new Dictionary<string, string?>(), "7");
        Assert.Equal(503, Assert.IsType<ObjectResult>(await unconfigured.Subscribe(request)).StatusCode);
        Assert.IsType<UnauthorizedResult>(await CreateController(ValidSettings()).Subscribe(request));

        var configured = CreateController(ValidSettings(), "7");
        Assert.IsType<BadRequestResult>(await configured.Subscribe(request with { Endpoint = "http://fcm.googleapis.com/push/send/token" }));
        Assert.IsType<BadRequestResult>(await configured.Subscribe(request with { Language = "fr" }));
    }

    [Fact]
    public async Task UnsubscribeAndStatusValidateIdentityAndEndpointBeforeDatabaseAccess()
    {
        var request = new RemovePushDeviceRequest("https://fcm.googleapis.com/push/send/token");
        var controller = CreateController(ValidSettings());
        Assert.IsType<UnauthorizedResult>(await controller.Unsubscribe(request));
        Assert.IsType<UnauthorizedResult>(await controller.Status(request));

        controller = CreateController(ValidSettings(), "7");
        Assert.IsType<BadRequestResult>(await controller.Unsubscribe(new(" ")));
        Assert.IsType<BadRequestResult>(await controller.Unsubscribe(new(null!)));
        Assert.IsType<BadRequestResult>(await controller.Status(new(" ")));
        Assert.IsType<BadRequestResult>(await controller.Status(new(null!)));
        Assert.IsType<BadRequestResult>(await controller.Unsubscribe(new(new string('x', 2049))));
        Assert.IsType<BadRequestResult>(await controller.Status(new(new string('x', 2049))));
    }

    private static PushController CreateController(Dictionary<string, string?> settings, string? userId = null)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        return new PushController(new PushSubscriptionService(null!, config))
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = userId is null
                        ? new ClaimsPrincipal()
                        : new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId)], "test")),
                },
            },
        };
    }

    private static Dictionary<string, string?> ValidSettings() => new()
    {
        ["WebPush:PublicKey"] = "public-key",
        ["WebPush:PrivateKey"] = "private-key",
        ["WebPush:Subject"] = "mailto:test@example.com",
    };

    private static string Key(int length) =>
        Convert.ToBase64String(Enumerable.Range(0, length).Select(i => (byte)(i + 1)).ToArray())
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
