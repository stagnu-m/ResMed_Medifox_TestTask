using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using UserManagement.Api.Domain;

namespace UserManagement.Api.Data;

public static class DbInitializer
{
    public const string DemoAdminEmail = "admin@medifox.local";
    public const string DemoAdminPassword = "Admin!Medifox2026#";
    public const string DemoUserEmail = "user@medifox.local";
    public const string DemoUserPassword = "User!Medifox2026#";

    public static async Task InitializeAsync(
        AppDbContext db,
        IPasswordHasher<User> passwordHasher,
        bool seedDemoUsers,
        CancellationToken ct = default)
    {
        EnsureSqliteDirectoryExists(db.Database.GetConnectionString());
        await db.Database.MigrateAsync(ct);

        if (!seedDemoUsers)
        {
            return;
        }

        await EnsureUserAsync(
            db,
            passwordHasher,
            DemoAdminEmail,
            DemoAdminPassword,
            "System",
            "Admin",
            UserRole.Admin,
            ct);

        await EnsureUserAsync(
            db,
            passwordHasher,
            DemoUserEmail,
            DemoUserPassword,
            "Regular",
            "User",
            UserRole.User,
            ct);

        await db.SaveChangesAsync(ct);
    }

    private static async Task EnsureUserAsync(
        AppDbContext db,
        IPasswordHasher<User> passwordHasher,
        string email,
        string password,
        string firstName,
        string lastName,
        UserRole role,
        CancellationToken ct)
    {
        var normalizedEmail = User.NormalizeEmail(email);
        if (await db.Users.AnyAsync(u => u.Email == normalizedEmail, ct))
        {
            return;
        }

        var user = new User
        {
            Id = Guid.NewGuid(),
            Email = normalizedEmail,
            FirstName = firstName,
            LastName = lastName,
            PasswordHash = string.Empty,
            Role = role,
            IsActive = true,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };
        user.PasswordHash = passwordHasher.HashPassword(user, password);
        db.Users.Add(user);
    }

    private static void EnsureSqliteDirectoryExists(string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        var csb = new SqliteConnectionStringBuilder(connectionString);
        if (string.IsNullOrWhiteSpace(csb.DataSource) || csb.DataSource == ":memory:")
        {
            return;
        }

        var directory = Path.GetDirectoryName(csb.DataSource);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }
    }
}
