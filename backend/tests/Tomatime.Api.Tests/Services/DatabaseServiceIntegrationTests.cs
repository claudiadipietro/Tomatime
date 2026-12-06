using Microsoft.EntityFrameworkCore;
using Npgsql;
using Tomatime.Api.Context;
using Tomatime.Api.Models;
using Tomatime.Api.Services;

namespace Tomatime.Api.Tests;

[Collection("Database integration")]
public sealed class DatabaseServiceIntegrationTests
{
    [PushDatabaseFact]
    public async Task DatabaseServicesCreateFindUpdateAndDeleteEntities()
    {
        await using var db = await CreateDatabaseAsync();
        var users = new UserDatabaseService(new Repository<User>(db));
        var sessions = new SessionDatabaseService(new Repository<Session>(db));
        var rewards = new RewardDatabaseService(new Repository<Reward>(db));
        var themes = new ThemeDatabaseService(new Repository<Theme>(db));
        var userRewards = new UserRewardDatabaseService(new Repository<UserReward>(db));
        var user = new User
        {
            Name = "CRUD user", Email = $"{Guid.NewGuid()}@example.test",
            PasswordHash = "initial-hash", CurrentTheme = "default",
        };
        int rewardId = 50_000 + Random.Shared.Next(1_000_000);
        int themeId = rewardId + 1;
        try
        {
            Assert.Same(user, await users.CreateUserAsync(user));
            Assert.Null(await users.CreateUserAsync(new User
            {
                Name = "Duplicate", Email = user.Email, PasswordHash = "hash",
            }));
            var userUpdate = new User
            {
                Id = user.Id, Name = "Updated", Email = user.Email,
                PasswordHash = "updated-hash", PomoBalance = 12, CurrentTheme = "pink",
            };
            Assert.Equal("Updated", (await users.UpdateUserAsync(userUpdate))!.Name);
            Assert.Null(await users.UpdateUserAsync(new User { Id = user.Id + 1, Name = "Missing" }));
            Assert.Equal(12, (await users.GetUserByEmailAsync(user.Email))!.PomoBalance);

            var session = new Session
            {
                UserId = user.Id, Duration = 50, PlannedStartTime = DateTime.UtcNow.AddMinutes(5),
                Status = SessionStatus.Planned,
            };
            Assert.Same(session, await sessions.CreateSessionAsync(session));
            Assert.Equal(session.Id, (await sessions.GetSessionsByUserIdAsync(user.Id)).Single().Id);
            Assert.False(await sessions.StartPlannedAsync(user.Id + 1, session.Id, DateTime.UtcNow));
            var start = DateTime.UtcNow;
            Assert.True(await sessions.StartPlannedAsync(user.Id, session.Id, start));
            Assert.False(await sessions.StartPlannedAsync(user.Id, session.Id, start));
            db.ChangeTracker.Clear();
            var started = await sessions.GetSessionByIdAsync(session.Id);
            Assert.Equal(SessionStatus.InProgress, started!.Status);
            Assert.NotNull(started.ActualStartTime);
            Assert.NotNull(started.LastActivityAt);
            Assert.InRange(Math.Abs((started.ActualStartTime.Value - start).TotalMilliseconds), 0, 1);
            Assert.InRange(Math.Abs((started.LastActivityAt.Value - start).TotalMilliseconds), 0, 1);
            var update = new Session
            {
                Id = session.Id, ActualStartTime = start.AddMinutes(1), Duration = 75,
                Status = SessionStatus.Completed,
            };
            Assert.Equal(SessionStatus.Completed, (await sessions.UpdateSessionAsync(update))!.Status);
            Assert.Null(await sessions.UpdateSessionAsync(new Session { Id = -1 }));

            var reward = new Reward
            {
                Id = rewardId, Name = "test reward", Description = "test description",
                Cost = 5, Type = RewardType.Theme,
            };
            Assert.Same(reward, await rewards.CreateRewardAsync(reward));
            Assert.Null(await rewards.CreateRewardAsync(new Reward { Id = rewardId, Name = "duplicate" }));
            db.ChangeTracker.Clear();
            var rewardUpdate = new Reward
            {
                Id = rewardId, Name = "updated reward", Description = "updated description", Cost = 8,
                Type = RewardType.Theme,
            };
            var savedReward = await rewards.UpdateRewardAsync(rewardUpdate);
            Assert.Equal(("updated reward", "updated description", 8),
                (savedReward!.Name, savedReward.Description, savedReward.Cost));
            Assert.Null(await rewards.UpdateRewardAsync(new Reward { Id = rewardId + 2 }));
            Assert.Contains(await rewards.GetAllRewardsAsync(), item => item.Id == rewardId);

            var theme = new Theme { Id = themeId, Name = "test theme" };
            Assert.Same(theme, await themes.CreateThemeAsync(theme));
            var savedTheme = await themes.UpdateThemeAsync(new Theme { Id = themeId, Name = "updated theme" });
            Assert.Equal("updated theme", savedTheme!.Name);
            Assert.Null(await themes.UpdateThemeAsync(new Theme { Id = themeId + 2, Name = "missing" }));
            Assert.Equal(themeId, (await themes.GetAllThemesAsync()).Single(item => item.Id == themeId).Id);

            var userReward = new UserReward
            {
                OperationId = Guid.NewGuid(), UserId = user.Id, RewardId = RewardCatalog.ExtraBreak,
                Kind = "extra-break", CreatedAt = DateTime.UtcNow,
            };
            Assert.Same(userReward, await userRewards.CreateUserRewardAsync(userReward));
            Assert.Single(await userRewards.GetUserRewardsByUserIdAsync(user.Id));
            db.ChangeTracker.Clear();
            userReward.Kind = "updated-kind";
            Assert.Equal("updated-kind", (await userRewards.UpdateUserRewardAsync(userReward))!.Kind);
            Assert.Null(await userRewards.GetUserRewardByIdAsync(-1));
            Assert.True(await userRewards.DeleteUserRewardAsync(userReward.Id));
            Assert.False(await userRewards.DeleteUserRewardAsync(userReward.Id));
            Assert.True(await sessions.DeleteSessionAsync(session.Id));
            Assert.False(await sessions.DeleteSessionAsync(session.Id));
            Assert.True(await users.DeleteUserAsync(user.Id));
            Assert.False(await users.DeleteUserAsync(user.Id));
            user = null!;
        }
        finally
        {
            if (user is not null)
            {
                await db.Users.Where(item => item.Id == user.Id).ExecuteDeleteAsync();
            }
            await db.Rewards.Where(item => item.Id == rewardId).ExecuteDeleteAsync();
            await db.Themes.Where(item => item.Id == themeId).ExecuteDeleteAsync();
        }
    }

    private static async Task<AppDbContext> CreateDatabaseAsync()
    {
        string connection = Environment.GetEnvironmentVariable("TOMATIME_PUSH_TEST_CONNECTION")!;
        var parsed = new NpgsqlConnectionStringBuilder(connection);
        Assert.True(parsed.Host is "localhost" or "127.0.0.1" &&
                    parsed.Database!.EndsWith("_test", StringComparison.Ordinal));
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connection).Options);
        await db.Database.MigrateAsync();
        return db;
    }
}
