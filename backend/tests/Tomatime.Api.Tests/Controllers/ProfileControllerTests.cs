using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Tomatime.Api.Controllers;
using Tomatime.Api.DTOs;
using Tomatime.Api.Models;
using Tomatime.Api.Services;

namespace Tomatime.Api.Tests;

public class ProfileControllerTests
{
    [Fact]
    public async Task UsesOnlyAuthenticatedUserForProfileOperations()
    {
        var service = new FakeProfile();
        var controller = new UserController(null!, service, null!)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };
        Assert.NotEmpty(typeof(UserController).GetCustomAttributes(typeof(AuthorizeAttribute), true));
        Assert.IsType<UnauthorizedResult>(await controller.Get());
        Assert.IsType<UnauthorizedResult>(await controller.UpdateNotifications(new(true)));
        Assert.IsType<UnauthorizedResult>(await controller.ChangePassword(new("old-password", "new-password")));
        Assert.Equal(0, service.Calls);

        controller.HttpContext.User = new ClaimsPrincipal(
            new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "7")], "test"));
        var profile = Assert.IsType<ProfileInfo>(Assert.IsType<OkObjectResult>(await controller.Get()).Value);
        Assert.Equal("Jane", profile.Name);
        Assert.Equal(7, service.UserId);
        Assert.IsType<NoContentResult>(await controller.UpdateNotifications(new(false)));
        Assert.False(service.Enabled);
        Assert.Equal(7, service.UserId);
        service.PasswordResult = PasswordChangeStatus.IncorrectPassword;
        Assert.IsType<BadRequestObjectResult>(await controller.ChangePassword(new("wrong-password", "new-password")));
        service.PasswordResult = PasswordChangeStatus.Success;
        Assert.IsType<NoContentResult>(await controller.ChangePassword(new("old-password", "new-password")));
        Assert.Equal(7, service.UserId);
    }

    [Fact]
    public async Task UserControllerCoversRewardNotificationAndThemeEndpoints()
    {
        var profile = new FakeProfile();
        var rewards = new FakeUserRewards();
        var shop = new FakeShop();
        var controller = new UserController(rewards, profile, shop)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(
                        new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "7")], "test")),
                },
            },
        };

        Assert.Equal(true, Assert.IsType<OkObjectResult>(await controller.GetNotifications()).Value);
        Assert.Equal(shop.CurrentState, Assert.IsType<OkObjectResult>(await controller.GetRewardState()).Value);
        Assert.Equal(new[] { 7 }, shop.ReadUsers);
        Assert.Equal(7, profile.UserId);

        profile.Profile = null;
        Assert.IsType<UnauthorizedResult>(await controller.Get());
        Assert.IsType<UnauthorizedResult>(await controller.GetNotifications());
        shop.CurrentState = null;
        Assert.IsType<UnauthorizedResult>(await controller.GetRewardState());
        shop.CurrentState = FakeShop.State;
        Assert.IsType<NotFoundResult>(await controller.GetUserById(7));
        Assert.IsType<NotFoundResult>(await controller.GetUserNotifications(7));
        profile.Profile = new("Jane", "jane@example.com", 5, "default", true);

        Assert.IsType<UnauthorizedResult>(await controller.GetUserById(8));
        Assert.IsType<UnauthorizedResult>(await controller.GetUserRewards(8));
        Assert.IsType<UnauthorizedResult>(await controller.GetUserNotifications(8));
        Assert.IsType<UnauthorizedResult>(await controller.UpdateUserNotifications(8, false));
        Assert.IsType<ProfileInfo>(Assert.IsType<OkObjectResult>(await controller.GetUserById(7)).Value);
        Assert.IsType<List<UserReward>>(Assert.IsType<OkObjectResult>(await controller.GetUserRewards(7)).Value);
        Assert.Equal(true, Assert.IsType<OkObjectResult>(await controller.GetUserNotifications(7)).Value);
        Assert.Equal(true, Assert.IsType<OkObjectResult>(await controller.UpdateUserNotifications(7, true)).Value);
        profile.NotificationUpdateResult = false;
        Assert.IsType<NotFoundResult>(await controller.UpdateUserNotifications(7, false));

        shop.CurrentState = null;
        Assert.IsType<UnauthorizedResult>(await controller.GetRewardState());
        shop.Result = new(RewardActionStatus.InsufficientBalance);
        Assert.IsType<ConflictObjectResult>(await controller.UpdateTheme(new("pink")));
        shop.Result = new(RewardActionStatus.NotFound);
        Assert.IsType<UnauthorizedResult>(await controller.UpdateTheme(new("pink")));
        shop.Result = new(RewardActionStatus.InvalidOperation);
        Assert.IsType<BadRequestObjectResult>(await controller.UpdateTheme(new("pink")));
        shop.Result = new(RewardActionStatus.Success, FakeShop.State);
        Assert.Equal(FakeShop.State, Assert.IsType<OkObjectResult>(await controller.UpdateTheme(new("pink"))).Value);
        Assert.Equal("pink", shop.Theme);
    }

    private sealed class FakeProfile : IProfileService
    {
        public int Calls { get; private set; }
        public int UserId { get; private set; }
        public bool Enabled { get; private set; }
        public bool NotificationUpdateResult { get; set; } = true;
        public PasswordChangeStatus PasswordResult { get; set; }
        public ProfileInfo? Profile { get; set; } = new("Jane", "jane@example.com", 5, "default", true);

        public Task<ProfileInfo?> GetAsync(int userId)
        {
            Calls++; UserId = userId;
            return Task.FromResult(Profile);
        }
        public Task<bool> UpdateNotificationsAsync(int userId, bool enabled)
        {
            Calls++; UserId = userId; Enabled = enabled;
            return Task.FromResult(NotificationUpdateResult);
        }
        public Task<PasswordChangeStatus> ChangePasswordAsync(int userId, string currentPassword, string newPassword)
        {
            Calls++; UserId = userId;
            return Task.FromResult(PasswordResult);
        }
    }

    private sealed class FakeUserRewards : IUserRewardDatabaseService
    {
        public Task<UserReward?> GetUserRewardByIdAsync(int userRewardId) => throw new NotImplementedException();
        public Task<UserReward?> CreateUserRewardAsync(UserReward userReward) => throw new NotImplementedException();
        public Task<UserReward?> UpdateUserRewardAsync(UserReward userReward) => throw new NotImplementedException();
        public Task<bool> DeleteUserRewardAsync(int userRewardId) => throw new NotImplementedException();
        public Task<List<UserReward>> GetUserRewardsByUserIdAsync(int userId) =>
            Task.FromResult(new List<UserReward> { new() { UserId = userId } });
    }

    private sealed class FakeShop : IRewardShopService
    {
        public static readonly RewardShopState State = new(5, 0, "default", false, false);
        public RewardShopState? CurrentState { get; set; } = State;
        public RewardActionResult Result { get; set; } = new(RewardActionStatus.Success, State);
        public string? Theme { get; private set; }
        public List<int> ReadUsers { get; } = [];
        public Task<RewardShopState?> GetAsync(int userId)
        {
            ReadUsers.Add(userId);
            return Task.FromResult(CurrentState);
        }
        public Task<RewardActionResult> PurchaseAsync(int userId, string kind, Guid operationId) =>
            throw new NotImplementedException();
        public Task<RewardActionResult> ActivateAsync(int userId, string theme)
        {
            Theme = theme;
            return Task.FromResult(Result);
        }
    }
}
