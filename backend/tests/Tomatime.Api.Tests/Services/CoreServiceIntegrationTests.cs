using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Tomatime.Api.Context;
using Tomatime.Api.DTOs;
using Tomatime.Api.Models;
using Tomatime.Api.Services;

namespace Tomatime.Api.Tests;

[Collection("Database integration")]
public sealed class CoreServiceIntegrationTests
{
    [PushDatabaseFact]
    public async Task ProfileAndRewardShopEnforceCredentialsOwnershipAndCatalogCosts()
    {
        await using var db = await CreateDatabaseAsync();
        var hasher = new PasswordHasher<User>();
        var user = new User { Name = "Business user", Email = $"{Guid.NewGuid()}@example.test", PomoBalance = 10 };
        user.PasswordHash = hasher.HashPassword(user, "current-password");
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var reset = new PasswordResetToken
        {
            UserId = user.Id, TokenHash = Guid.NewGuid().ToString("N"),
            ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(30),
        };
        db.PasswordResetTokens.Add(reset);
        await db.SaveChangesAsync();
        try
        {
            var profileService = new ProfileService(db, hasher);
            Assert.Equal(new ProfileInfo(user.Name, user.Email, 10, "default", true), await profileService.GetAsync(user.Id));
            Assert.Null(await profileService.GetAsync(user.Id + 1));
            Assert.True(await profileService.UpdateNotificationsAsync(user.Id, false));
            Assert.False(await profileService.UpdateNotificationsAsync(user.Id + 1, true));
            Assert.Equal(PasswordChangeStatus.UserNotFound,
                await profileService.ChangePasswordAsync(user.Id + 1, "current-password", "new-password"));
            Assert.Equal(PasswordChangeStatus.IncorrectPassword,
                await profileService.ChangePasswordAsync(user.Id, "wrong-password", "new-password"));
            Assert.Equal(PasswordChangeStatus.Success,
                await profileService.ChangePasswordAsync(user.Id, "current-password", "new-password"));
            db.ChangeTracker.Clear();
            var changedUser = await db.Users.SingleAsync(item => item.Id == user.Id);
            Assert.Equal(PasswordVerificationResult.Success,
                hasher.VerifyHashedPassword(changedUser, changedUser.PasswordHash, "new-password"));
            Assert.NotNull((await db.PasswordResetTokens.SingleAsync(item => item.Id == reset.Id)).UsedAt);

            var shop = new RewardShopService(db);
            Assert.Null(await shop.GetAsync(user.Id + 1));
            var initial = Assert.IsType<RewardShopState>(await shop.GetAsync(user.Id));
            Assert.Equal(10, initial.PomoBalance);
            Assert.Equal(0, initial.PendingExtraBreaks);

            Guid pinkOperation = Guid.NewGuid();
            Assert.Equal(RewardActionStatus.InvalidOperation,
                (await shop.PurchaseAsync(user.Id, "pink", Guid.Empty)).Status);
            Assert.Equal(RewardActionStatus.InvalidOperation,
                (await shop.PurchaseAsync(user.Id, "unknown", Guid.NewGuid())).Status);
            Assert.Equal(RewardActionStatus.Success,
                (await shop.PurchaseAsync(user.Id, "pink", pinkOperation)).Status);
            db.ChangeTracker.Clear();
            Assert.Equal(RewardActionStatus.Success,
                (await shop.PurchaseAsync(user.Id, "pink", pinkOperation)).Status);
            Assert.Equal(RewardActionStatus.InvalidOperation,
                (await shop.PurchaseAsync(user.Id, "pink", Guid.NewGuid())).Status);
            Assert.Equal(RewardActionStatus.Success, (await shop.ActivateAsync(user.Id, "pink")).Status);
            Assert.Equal(RewardActionStatus.InvalidOperation, (await shop.ActivateAsync(user.Id, "blue")).Status);
            Assert.Equal(RewardActionStatus.InvalidOperation, (await shop.ActivateAsync(user.Id, "unknown")).Status);

            Guid breakOperation = Guid.NewGuid();
            Assert.Equal(RewardActionStatus.Success,
                (await shop.PurchaseAsync(user.Id, "extra-break", breakOperation)).Status);
            db.ChangeTracker.Clear();
            var purchased = await shop.GetAsync(user.Id);
            Assert.Equal(0, purchased!.PomoBalance);
            Assert.Equal(1, purchased.PendingExtraBreaks);
            Assert.Equal(RewardActionStatus.InsufficientBalance,
                (await shop.PurchaseAsync(user.Id, "blue", Guid.NewGuid())).Status);
            Assert.Equal(RewardActionStatus.Success, (await shop.ActivateAsync(user.Id, "default")).Status);
        }
        finally
        {
            await db.Users.Where(item => item.Id == user.Id).ExecuteDeleteAsync();
        }
    }

    [PushDatabaseFact]
    public async Task CalendarAndHistoryFilterByUserStatusAndDateAndPreservePlannedStart()
    {
        await using var db = await CreateDatabaseAsync();
        var user = new User { Name = "History user", Email = $"{Guid.NewGuid()}@example.test", PasswordHash = "test" };
        var other = new User { Name = "Other user", Email = $"{Guid.NewGuid()}@example.test", PasswordHash = "test" };
        db.Users.AddRange(user, other);
        await db.SaveChangesAsync();
        var now = DateTime.UtcNow;
        var planned = new Session
        {
            UserId = user.Id, Duration = 50, PlannedStartTime = now.AddHours(1), Status = SessionStatus.Planned,
        };
        var active = new Session
        {
            UserId = user.Id, Duration = 50, PlannedStartTime = now.AddHours(-2),
            ActualStartTime = now.AddHours(-2), Status = SessionStatus.InProgress,
        };
        var completed = new Session
        {
            UserId = user.Id, Duration = 50, PlannedStartTime = now.AddHours(-3),
            ActualStartTime = now.AddHours(-1), EndedAt = now, PomosEarned = 4, Status = SessionStatus.Completed,
        };
        var cancelledStarted = new Session
        {
            UserId = user.Id, Duration = 75, PlannedStartTime = now.AddHours(-4),
            ActualStartTime = now.AddMinutes(-30), EndedAt = now, Status = SessionStatus.Cancelled,
        };
        var cancelledPlanned = new Session
        {
            UserId = user.Id, Duration = 25, PlannedStartTime = now.AddMinutes(-15),
            EndedAt = now, Status = SessionStatus.Cancelled,
        };
        var otherSession = new Session
        {
            UserId = other.Id, Duration = 25, PlannedStartTime = now.AddHours(1), Status = SessionStatus.Planned,
        };
        db.Sessions.AddRange(planned, active, completed, cancelledStarted, cancelledPlanned, otherSession);
        await db.SaveChangesAsync();
        try
        {
            var calendar = new SessionCalendarService(db);
            var items = await calendar.GetSessionsAsync(user.Id, now.AddDays(-1), now.AddDays(1));
            Assert.Equal(5, items.Count);
            Assert.Equal(new[] { active.Id, completed.Id, cancelledStarted.Id, cancelledPlanned.Id, planned.Id },
                items.Select(item => item.Id));
            Assert.Equal(SessionStatus.Planned.ToString(), items.Single(item => item.Id == planned.Id).Status);
            Assert.InRange(
                Math.Abs((items.Single(item => item.Id == planned.Id).PlannedStartTime - planned.PlannedStartTime).TotalMilliseconds),
                0, 1);

            var history = new SessionHistoryService(db);
            var entries = await history.GetHistoryAsync(user.Id);
            Assert.Equal(new[] { cancelledPlanned.Id, cancelledStarted.Id, completed.Id },
                entries.Select(item => item.Id));
            var unstarted = await history.GetHistoryItemAsync(user.Id, cancelledPlanned.Id);
            Assert.NotNull(unstarted);
            Assert.Null(unstarted.ActualStartTime);
            Assert.InRange(
                Math.Abs((unstarted.PlannedStartTime - cancelledPlanned.PlannedStartTime).TotalMilliseconds),
                0, 1);
            Assert.Equal(SessionStatus.Cancelled.ToString(), unstarted.Status);
            Assert.Null(await history.GetHistoryItemAsync(other.Id, cancelledPlanned.Id));
            Assert.Null(await history.GetHistoryItemAsync(user.Id, active.Id));
            Assert.Empty(await calendar.GetSessionsAsync(user.Id, now.AddDays(2), now.AddDays(3)));
        }
        finally
        {
            await db.Users.Where(item => item.Id == user.Id || item.Id == other.Id).ExecuteDeleteAsync();
        }
    }

    [PushDatabaseFact]
    public async Task PushSubscriptionsUpsertByEndpointAndOnlyUnsubscribeForTheOwner()
    {
        await using var db = await CreateDatabaseAsync();
        var first = new User { Name = "Push owner", Email = $"{Guid.NewGuid()}@example.test", PasswordHash = "test" };
        var second = new User { Name = "Second owner", Email = $"{Guid.NewGuid()}@example.test", PasswordHash = "test" };
        db.Users.AddRange(first, second);
        await db.SaveChangesAsync();
        string endpoint = $"https://fcm.googleapis.com/push/{Guid.NewGuid()}";
        var service = new PushSubscriptionService(db, new ConfigurationBuilder().Build());
        try
        {
            var firstRequest = new PushDeviceRequest(endpoint, "first-key", "first-auth", "es");
            await service.SaveAsync(first.Id, firstRequest);
            Assert.True(await service.IsRegisteredAsync(first.Id, endpoint));
            Assert.False(await service.IsRegisteredAsync(second.Id, endpoint));
            Assert.Equal(0, await service.RemoveAsync(second.Id, endpoint));

            var updated = new PushDeviceRequest(endpoint, "second-key", "second-auth", "en");
            await service.SaveAsync(second.Id, updated);
            Assert.False(await service.IsRegisteredAsync(first.Id, endpoint));
            Assert.True(await service.IsRegisteredAsync(second.Id, endpoint));
            var saved = await db.PushDevices.SingleAsync(device => device.Endpoint == endpoint);
            Assert.Equal(second.Id, saved.UserId);
            Assert.Equal("second-key", saved.P256dh);
            Assert.Equal("en", saved.Language);
            Assert.Equal(1, await service.RemoveAsync(second.Id, endpoint));
            Assert.False(await service.IsRegisteredAsync(second.Id, endpoint));
            Assert.Equal(0, await service.RemoveAsync(second.Id, endpoint));
        }
        finally
        {
            await db.Users.Where(item => item.Id == first.Id || item.Id == second.Id).ExecuteDeleteAsync();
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
