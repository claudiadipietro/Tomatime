using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Tomatime.Api.Context;
using Tomatime.Api.DTOs;
using Tomatime.Api.Models;
using Tomatime.Api.Services;

namespace Tomatime.Api.Tests;

[Collection("Database integration")]
public sealed class AuthServiceIntegrationTests
{
    [PushDatabaseFact]
    public async Task RefreshRotatesTokensOnceAndLogoutRevokesTheReplacement()
    {
        await using var db = await CreateDatabaseAsync();
        var users = new UserDatabaseService(new Repository<User>(db));
        var service = CreateService(db, users, new PasswordResetEmailQueue());
        User? created = null;
        try
        {
            var signup = Assert.IsType<AuthSessionTokens>(
                await service.SignupAsync(new("Refresh user", $"{Guid.NewGuid()}@example.test", "password-123")));
            created = await users.GetUserByIdAsync(signup.Response.UserId);
            Assert.NotNull(created);
            Assert.Null(await service.RefreshAsync(null));

            var replacement = Assert.IsType<AuthSessionTokens>(await service.RefreshAsync(signup.RefreshToken));
            Assert.Equal(1, await db.RefreshTokens.CountAsync(token =>
                token.UserId == created.Id && token.RevokedAt == null));
            Assert.NotEqual(signup.RefreshToken, replacement.RefreshToken);
            Assert.Null(await service.RefreshAsync(signup.RefreshToken));

            await service.RevokeRefreshTokenAsync(replacement.RefreshToken);
            Assert.Null(await service.RefreshAsync(replacement.RefreshToken));
            Assert.Equal(2, await db.RefreshTokens.CountAsync(token =>
                token.UserId == created.Id && token.RevokedAt != null));
        }
        finally
        {
            if (created is not null)
            {
                await db.Users.Where(user => user.Id == created.Id).ExecuteDeleteAsync();
            }
        }
    }

    [PushDatabaseFact]
    public async Task PasswordResetIsSingleUseAndRevokesAllActiveRefreshTokens()
    {
        await using var db = await CreateDatabaseAsync();
        var users = new UserDatabaseService(new Repository<User>(db));
        var queue = new PasswordResetEmailQueue();
        var service = CreateService(db, users, queue);
        User? user = null;
        try
        {
            var signup = Assert.IsType<AuthSessionTokens>(
                await service.SignupAsync(new("Reset user", $"{Guid.NewGuid()}@example.test", "old-password")));
            user = await users.GetUserByIdAsync(signup.Response.UserId);
            Assert.NotNull(user);
            Assert.Null(await service.RefreshAsync("unknown-token"));

            await service.RequestPasswordResetAsync(new ForgotPasswordRequest(user.Email));
            await using var messages = queue.ReadAllAsync(CancellationToken.None).GetAsyncEnumerator();
            Assert.True(await messages.MoveNextAsync());
            var query = new Uri(messages.Current.ResetUrl).Query;
            string rawToken = Uri.UnescapeDataString(query["?token=".Length..]);
            var stored = await db.PasswordResetTokens.SingleAsync(token => token.UserId == user.Id);
            Assert.Equal(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken))), stored.TokenHash);
            Assert.NotEqual(rawToken, stored.TokenHash);

            Assert.True(await service.ResetPasswordAsync(new ResetPasswordRequest(rawToken, "new-password")));
            Assert.False(await service.ResetPasswordAsync(new ResetPasswordRequest(rawToken, "another-password")));
            Assert.NotNull(await service.LoginAsync(new LoginRequest(user.Email, "new-password")));
            Assert.Null(await service.LoginAsync(new LoginRequest(user.Email, "old-password")));
            Assert.Null(await service.RefreshAsync(signup.RefreshToken));
            Assert.True(await db.RefreshTokens.Where(token => token.UserId == user.Id)
                .AllAsync(token => token.RevokedAt != null));
            Assert.NotNull((await db.PasswordResetTokens.SingleAsync(token => token.UserId == user.Id)).UsedAt);
        }
        finally
        {
            if (user is not null)
            {
                await db.Users.Where(item => item.Id == user.Id).ExecuteDeleteAsync();
            }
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

    private static AuthService CreateService(AppDbContext db, IUserDatabaseService users, PasswordResetEmailQueue queue)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Key"] = "integration-test-signing-key-with-at-least-32-characters",
            ["Frontend:ResetPasswordUrl"] = "https://example.test/reset-password",
        }).Build();
        return new AuthService(users, new Repository<PasswordResetToken>(db), new Repository<RefreshToken>(db),
            db, new PasswordHasher<User>(), queue, configuration, new TestEnvironment(),
            NullLogger<AuthService>.Instance);
    }

    private sealed class TestEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Development";
        public string ApplicationName { get; set; } = "Tomatime.Api.Tests";
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
