using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Tomatime.Api.Controllers;
using Tomatime.Api.DTOs;
using Tomatime.Api.Models;
using Tomatime.Api.Services;

namespace Tomatime.Api.Tests;

public class SessionRunControllerTests
{
    [Fact]
    public async Task RequiresAuthenticationAndUsesAuthenticatedUserForTransitions()
    {
        var service = new FakeRuns();
        var controller = new SessionController(null!, null!, null!, null!, null!, service)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };
        Assert.NotEmpty(typeof(SessionController).GetCustomAttributes(typeof(AuthorizeAttribute), true));
        Assert.IsType<UnauthorizedResult>(await controller.Heartbeat(9));
        Assert.IsType<UnauthorizedResult>(await controller.Cancel(9));
        Assert.IsType<UnauthorizedResult>(await controller.Complete(9));
        Assert.IsType<UnauthorizedResult>(await controller.ExtendBreak(9, new(Guid.NewGuid())));
        Assert.Equal(0, service.Calls);

        controller.HttpContext.User = new ClaimsPrincipal(
            new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "7")], "test"));
        Assert.IsType<NoContentResult>(await controller.Cancel(9));
        Assert.Equal(7, service.UserId);
        Assert.Equal(9, service.SessionId);
        Assert.IsType<NotFoundResult>(await controller.Heartbeat(9));
        service.Active = new ActiveSession(9, 50, DateTime.UtcNow, DateTime.UtcNow, [], 5, 3);
        Assert.Equal(service.Active, Assert.IsType<OkObjectResult>(await controller.Heartbeat(9)).Value);
        service.Result = new(CompletionStatus.TooEarly);
        Assert.IsType<ConflictObjectResult>(await controller.Complete(9));
        service.Result = new(CompletionStatus.NotFound);
        Assert.IsType<NotFoundResult>(await controller.Complete(9));
        service.Result = new(CompletionStatus.Completed, new SessionCompletion(4));
        Assert.Equal(4, Assert.IsType<SessionCompletion>(
            Assert.IsType<OkObjectResult>(await controller.Complete(9)).Value).PomosEarned);
        var operation = Guid.NewGuid();
        service.RewardResult = new(RewardActionStatus.NotFound);
        Assert.IsType<NotFoundResult>(await controller.ExtendBreak(9, new(operation)));
        service.RewardResult = new(RewardActionStatus.InsufficientBalance);
        Assert.IsType<ConflictObjectResult>(await controller.ExtendBreak(9, new(operation)));
        service.RewardResult = new(RewardActionStatus.InvalidOperation);
        Assert.IsType<BadRequestObjectResult>(await controller.ExtendBreak(9, new(operation)));
        service.RewardResult = new(RewardActionStatus.Success, new RewardShopState(5, 0, "default", false, false));
        Assert.IsType<OkObjectResult>(await controller.ExtendBreak(9, new(operation)));
        Assert.Equal(operation, service.OperationId);
    }

    private sealed class FakeRuns : ISessionRunService
    {
        public int Calls { get; private set; }
        public int UserId { get; private set; }
        public int SessionId { get; private set; }
        public CompletionResult Result { get; set; } = new(CompletionStatus.NotFound);
        public ActiveSession? Active { get; set; }
        public RewardActionResult RewardResult { get; set; } = new(RewardActionStatus.InvalidOperation);
        public Guid OperationId { get; private set; }

        public Task<ActiveSession?> HeartbeatAsync(int userId, int sessionId) =>
            Task.FromResult(Active);

        public Task<bool> CancelAsync(int userId, int sessionId)
        {
            Calls++;
            UserId = userId;
            SessionId = sessionId;
            return Task.FromResult(true);
        }

        public Task<CompletionResult> CompleteAsync(int userId, int sessionId)
        {
            Calls++;
            UserId = userId;
            SessionId = sessionId;
            return Task.FromResult(Result);
        }

        public Task<RewardActionResult> ExtendBreakAsync(int userId, int sessionId, Guid operationId)
        {
            UserId = userId;
            SessionId = sessionId;
            OperationId = operationId;
            return Task.FromResult(RewardResult);
        }
    }
}
