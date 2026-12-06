using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Tomatime.Api.Controllers;
using Tomatime.Api.Models;
using Tomatime.Api.Services;

namespace Tomatime.Api.Tests;

public sealed class SessionBasicControllerTests
{
    [Fact]
    public async Task SessionLookupAndListUseTheAuthenticatedUser()
    {
        var service = new FakeSessions();
        var controller = new SessionController(service, null!, null!, null!, null!, null!)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };
        Assert.IsType<UnauthorizedResult>(await controller.GetSessionById(1));
        Assert.IsType<UnauthorizedResult>(await controller.GetAllSessionsByUserId(null));

        controller.HttpContext.User = User(7);
        Assert.IsType<NotFoundResult>(await controller.GetSessionById(99));
        Assert.IsType<UnauthorizedResult>(await controller.GetAllSessionsByUserId(8));
        Assert.Equal(1, service.Calls);

        Assert.IsType<OkObjectResult>(await controller.GetSessionById(1));
        Assert.Equal(1, service.RequestedSessionId);
        Assert.IsType<OkObjectResult>(await controller.GetAllSessionsByUserId(null));
        Assert.Equal(7, service.UserId);
        Assert.IsType<OkObjectResult>(await controller.GetAllSessionsByUserId(7));
        Assert.Equal(7, service.UserId);
    }

    [Fact]
    public async Task SessionLookupRejectsSessionsOwnedByAnotherUser()
    {
        var service = new FakeSessions();
        var controller = new SessionController(service, null!, null!, null!, null!, null!)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = User(7) } },
        };
        Assert.IsType<NotFoundResult>(await controller.GetSessionById(2));
        Assert.Equal(2, service.RequestedSessionId);
    }

    private static ClaimsPrincipal User(int id) =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, id.ToString())], "test"));

    private sealed class FakeSessions : ISessionDatabaseService
    {
        public int Calls { get; private set; }
        public int UserId { get; private set; }
        public int RequestedSessionId { get; private set; }

        public Task<Session?> GetSessionByIdAsync(int sessionId)
        {
            Calls++;
            RequestedSessionId = sessionId;
            return Task.FromResult<Session?>(sessionId is 1 or 2
                ? new Session { Id = sessionId, UserId = sessionId == 1 ? 7 : 8 }
                : null);
        }

        public Task<List<Session>> GetSessionsByUserIdAsync(int userId)
        {
            Calls++;
            UserId = userId;
            return Task.FromResult(new List<Session> { new() { Id = 1, UserId = userId } });
        }

        public Task<Session?> CreateSessionAsync(Session session) => throw new NotImplementedException();
        public Task<Session?> UpdateSessionAsync(Session session) => throw new NotImplementedException();
        public Task<bool> StartPlannedAsync(int userId, int sessionId, DateTime startedAt) => throw new NotImplementedException();
        public Task<bool> DeleteSessionAsync(int sessionId) => throw new NotImplementedException();
    }
}
