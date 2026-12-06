using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Tomatime.Api.Controllers;
using Tomatime.Api.DTOs;
using Tomatime.Api.Models;
using Tomatime.Api.Services;

namespace Tomatime.Api.Tests;

public sealed class RewardControllerTests
{
    [Fact]
    public async Task CatalogAndThemeQueriesMapFoundAndMissingItems()
    {
        var rewards = new FakeRewards();
        var themes = new FakeThemes();
        var controller = new RewardController(rewards, new FakeShop(), themes);
        Assert.IsType<List<Reward>>(Assert.IsType<OkObjectResult>(await controller.GetAllRewards()).Value);
        Assert.IsType<Reward>(Assert.IsType<OkObjectResult>(await controller.GetRewardById(2)).Value);
        rewards.Item = null;
        Assert.IsType<NotFoundResult>(await controller.GetRewardById(99));
        Assert.IsType<List<Theme>>(Assert.IsType<OkObjectResult>(await controller.GetThemes()).Value);
        Assert.IsType<Theme>(Assert.IsType<OkObjectResult>(await controller.GetTheme(3)).Value);
        themes.Item = null;
        Assert.IsType<NotFoundResult>(await controller.GetTheme(99));
    }

    [Theory]
    [InlineData(RewardCatalog.Pink, "pink")]
    [InlineData(RewardCatalog.Blue, "blue")]
    [InlineData(RewardCatalog.ExtraBreak, "extra-break")]
    public async Task RedeemMapsCatalogRewardToItsShopAction(int rewardId, string kind)
    {
        var shop = new FakeShop();
        var controller = AuthenticatedController(shop, "17");
        var operation = Guid.NewGuid();
        var response = Assert.IsType<OkObjectResult>(
            await controller.Redeem(rewardId, new RewardPurchaseRequest(operation)));
        Assert.Equal(FakeShop.State, response.Value);
        Assert.Equal(17, shop.UserId);
        Assert.Equal(kind, shop.Kind);
        Assert.Equal(operation, shop.OperationId);
    }

    [Fact]
    public async Task RedeemRejectsUnknownRewardsAndMapsShopFailures()
    {
        var shop = new FakeShop();
        var controller = AuthenticatedController(shop, "17");
        Assert.IsType<BadRequestObjectResult>(await controller.Redeem(999, new(Guid.NewGuid())));
        Assert.Null(shop.Kind);

        controller = AuthenticatedController(shop, null);
        Assert.IsType<UnauthorizedResult>(await controller.Redeem(RewardCatalog.Pink, new(Guid.NewGuid())));

        controller = AuthenticatedController(shop, "17");
        shop.Result = new(RewardActionStatus.NotFound);
        Assert.IsType<UnauthorizedResult>(await controller.Redeem(RewardCatalog.Pink, new(Guid.NewGuid())));
        shop.Result = new(RewardActionStatus.InsufficientBalance);
        Assert.IsType<ConflictObjectResult>(await controller.Redeem(RewardCatalog.Pink, new(Guid.NewGuid())));
        shop.Result = new(RewardActionStatus.InvalidOperation);
        Assert.IsType<BadRequestObjectResult>(await controller.Redeem(RewardCatalog.Pink, new(Guid.NewGuid())));
        shop.Result = new(RewardActionStatus.Success);
        Assert.IsType<BadRequestObjectResult>(await controller.Redeem(RewardCatalog.Pink, new(Guid.NewGuid())));
    }

    private static RewardController AuthenticatedController(FakeShop shop, string? userId) => new(
        new FakeRewards(), shop, new FakeThemes())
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

    private sealed class FakeRewards : IRewardDatabaseService
    {
        public Reward? Item { get; set; } = new() { Id = 2 };
        public Task<Reward?> GetRewardByIdAsync(int rewardId) => Task.FromResult(Item);
        public Task<List<Reward>> GetAllRewardsAsync() => Task.FromResult(new List<Reward> { new() { Id = 2 } });
        public Task<Reward?> CreateRewardAsync(Reward reward) => throw new NotImplementedException();
        public Task<Reward?> UpdateRewardAsync(Reward reward) => throw new NotImplementedException();
        public Task<bool> DeleteRewardAsync(int rewardId) => throw new NotImplementedException();
    }

    private sealed class FakeThemes : IThemeDatabaseService
    {
        public Theme? Item { get; set; } = new() { Id = 3, Name = "test" };
        public Task<Theme?> GetThemeByIdAsync(int themeId) => Task.FromResult(Item);
        public Task<List<Theme>> GetAllThemesAsync() => Task.FromResult(new List<Theme> { new() { Id = 3 } });
        public Task<Theme?> CreateThemeAsync(Theme theme) => throw new NotImplementedException();
        public Task<Theme?> UpdateThemeAsync(Theme theme) => throw new NotImplementedException();
        public Task<bool> DeleteThemeAsync(int themeId) => throw new NotImplementedException();
    }

    private sealed class FakeShop : IRewardShopService
    {
        public static readonly RewardShopState State = new(20, 1, "default", true, false);
        public RewardActionResult Result { get; set; } = new(RewardActionStatus.Success, State);
        public int UserId { get; private set; }
        public string? Kind { get; private set; }
        public Guid OperationId { get; private set; }
        public Task<RewardShopState?> GetAsync(int userId) => Task.FromResult<RewardShopState?>(State);
        public Task<RewardActionResult> PurchaseAsync(int userId, string kind, Guid operationId)
        {
            UserId = userId;
            Kind = kind;
            OperationId = operationId;
            return Task.FromResult(Result);
        }
        public Task<RewardActionResult> ActivateAsync(int userId, string theme) => throw new NotImplementedException();
    }
}
