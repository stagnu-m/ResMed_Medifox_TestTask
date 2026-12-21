using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using UserManagement.Api.Data;
using UserManagement.Api.Domain;

namespace UserManagement.Api.Tests.Unit;

public sealed class AppDbContextTests
{
    [Fact]
    public async Task MigrateAsync_CreatesUsersTable_AndPersistsUser()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;

        await using var db = new AppDbContext(options);
        await db.Database.MigrateAsync();

        var user = new User
        {
            Id = Guid.NewGuid(),
            Email = "alice@example.com",
            FirstName = "Alice",
            LastName = "Smith",
            PasswordHash = "hashed-secret",
            Role = UserRole.User,
            IsActive = true,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };

        db.Users.Add(user);
        await db.SaveChangesAsync();

        var loaded = await db.Users.AsNoTracking().SingleAsync(u => u.Id == user.Id);
        Assert.Equal("alice@example.com", loaded.Email);
        Assert.Equal("Alice", loaded.FirstName);
        Assert.Equal("Smith", loaded.LastName);
        Assert.Equal(UserRole.User, loaded.Role);
        Assert.True(loaded.IsActive);
        Assert.NotEqual(Guid.Empty, loaded.SecurityStamp);
        Assert.Null(loaded.DeactivatedAtUtc);
    }

    [Fact]
    public async Task SaveChangesAsync_ThrowsDbUpdateException_WhenEmailIsDuplicate()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;

        await using var db = new AppDbContext(options);
        await db.Database.MigrateAsync();

        var first = new User
        {
            Id = Guid.NewGuid(),
            Email = "dup@example.com",
            FirstName = "First",
            LastName = "User",
            PasswordHash = "hash-1",
            Role = UserRole.User,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };
        var second = new User
        {
            Id = Guid.NewGuid(),
            Email = "dup@example.com",
            FirstName = "Second",
            LastName = "User",
            PasswordHash = "hash-2",
            Role = UserRole.Admin,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };

        db.Users.Add(first);
        await db.SaveChangesAsync();

        db.Users.Add(second);
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task SeedDummyUsersSqlScript_IsIdempotent_HasValidPasswordHash_AndRollsBackCleanly()
    {
        var seedsDir = FindSeedsDirectory();
        var upSql = await File.ReadAllTextAsync(Path.Combine(seedsDir, "SeedDummyUsers.sql"));
        var downSql = await File.ReadAllTextAsync(Path.Combine(seedsDir, "SeedDummyUsers.down.sql"));

        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;

        await using var db = new AppDbContext(options);
        await db.Database.MigrateAsync();

        // Execute twice to verify idempotency (INSERT OR IGNORE).
        await db.Database.ExecuteSqlRawAsync(upSql);
        await db.Database.ExecuteSqlRawAsync(upSql);

        var users = await db.Users
            .AsNoTracking()
            .OrderByDescending(u => u.CreatedAtUtc)
            .ToListAsync();

        Assert.Equal(50, users.Count);
        Assert.Equal(5, users.Count(u => u.Role == UserRole.Admin));
        Assert.Equal(45, users.Count(u => u.Role == UserRole.User));
        Assert.Equal(40, users.Count(u => u.IsActive));
        Assert.Equal(10, users.Count(u => !u.IsActive && u.DeactivatedAtUtc.HasValue));
        Assert.All(users, u => Assert.NotEqual(Guid.Empty, u.SecurityStamp));
        Assert.Equal("greta.schulz@demo.medifox.local", users[0].Email);
        Assert.Equal("anna.mueller@demo.medifox.local", users[^1].Email);

        var hasher = new PasswordHasher<User>();
        var activeSample = users.First(u => u.IsActive);
        Assert.Equal(
            PasswordVerificationResult.Success,
            hasher.VerifyHashedPassword(activeSample, activeSample.PasswordHash, "Dummy!Medifox2026#"));

        await db.Database.ExecuteSqlRawAsync(downSql);
        Assert.Equal(0, await db.Users.CountAsync());
    }

    private static string FindSeedsDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "seeds");
            if (File.Exists(Path.Combine(candidate, "SeedDummyUsers.sql")))
            {
                return candidate;
            }
            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate backend/seeds directory.");
    }
}
