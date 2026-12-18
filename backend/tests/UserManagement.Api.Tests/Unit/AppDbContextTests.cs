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
}
