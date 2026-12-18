using Microsoft.AspNetCore.Identity;
using UserManagement.Api.Domain;

namespace UserManagement.Api.Services;

/// <summary>
/// Equalizes PBKDF2 execution time on failure/duplicate paths to prevent email enumeration via latency side channels.
/// </summary>
internal static class PasswordTimingGuard
{
    private static readonly User DummyUser = new()
    {
        Id = Guid.Empty,
        Email = "dummy@invalid.local",
        FirstName = "Dummy",
        LastName = "User",
        PasswordHash = string.Empty,
        CreatedAtUtc = DateTimeOffset.UnixEpoch
    };

    private static readonly string DummyHash =
        new PasswordHasher<User>().HashPassword(DummyUser, "Dummy!TimingGuard2026#");

    public static void SimulateVerify(IPasswordHasher<User> passwordHasher, string password) =>
        passwordHasher.VerifyHashedPassword(DummyUser, DummyHash, password);

    public static void SimulateHash(IPasswordHasher<User> passwordHasher, string password) =>
        passwordHasher.HashPassword(DummyUser, password);
}
