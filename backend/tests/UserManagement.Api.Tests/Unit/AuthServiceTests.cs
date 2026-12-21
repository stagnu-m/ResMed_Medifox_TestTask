using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using UserManagement.Api.Common;
using UserManagement.Api.Contracts;
using UserManagement.Api.Data;
using UserManagement.Api.Domain;
using UserManagement.Api.Services;

namespace UserManagement.Api.Tests.Unit;

public sealed class AuthServiceTests : IAsyncLifetime
{
    private SqliteConnection _connection = null!;
    private AppDbContext _db = null!;
    private PasswordHasher<User> _passwordHasher = null!;
    private AuthService _authService = null!;

    public async Task InitializeAsync()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        await _connection.OpenAsync();

        var dbOptions = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _db = new AppDbContext(dbOptions);
        await _db.Database.MigrateAsync();

        _passwordHasher = new PasswordHasher<User>();
        var jwtService = new JwtTokenService(Options.Create(new JwtOptions
        {
            Issuer = "UserManagement.Api",
            Audience = "UserManagement.Client",
            SigningKey = "super-secret-signing-key-at-least-32-bytes-long!",
            ExpirationMinutes = 60
        }));

        _authService = new AuthService(
            _db,
            _passwordHasher,
            jwtService,
            Options.Create(new ApiMessageOptions()),
            NullLogger<AuthService>.Instance);
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }

    [Fact]
    public async Task LoginAsync_ReturnsAuthResponse_WithNormalizedEmailAndValidPassword()
    {
        var user = CreateUser("alice@example.com", "Alice!Password2026#", UserRole.User);
        _db.Users.Add(user);
        await _db.SaveChangesAsync();

        var result = await _authService.LoginAsync(new LoginRequest("  ALICE@Example.COM ", "Alice!Password2026#"));

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.False(string.IsNullOrWhiteSpace(result.Value.AccessToken));
        Assert.Equal(user.Id, result.Value.User.Id);
        Assert.Equal("alice@example.com", result.Value.User.Email);
        Assert.Equal(UserRole.User, result.Value.User.Role);
    }

    [Fact]
    public async Task LoginAsync_ReturnsIdenticalUnauthorized_ForWrongPasswordUnknownEmailAndDeactivatedUser()
    {
        var activeUser = CreateUser("active@example.com", "Active!Password2026#", UserRole.User, isActive: true);
        var inactiveUser = CreateUser("inactive@example.com", "Inactive!Pass2026#", UserRole.User, isActive: false);
        _db.Users.AddRange(activeUser, inactiveUser);
        await _db.SaveChangesAsync();

        var wrongPass = await _authService.LoginAsync(new LoginRequest("active@example.com", "Wrong!Password2026#"));
        var unknownEmail = await _authService.LoginAsync(new LoginRequest("missing@example.com", "Active!Password2026#"));
        var deactivated = await _authService.LoginAsync(new LoginRequest("inactive@example.com", "Inactive!Pass2026#"));

        Assert.Equal(ServiceErrorKind.Unauthorized, wrongPass.ErrorKind);
        Assert.Equal(ServiceErrorKind.Unauthorized, unknownEmail.ErrorKind);
        Assert.Equal(ServiceErrorKind.Unauthorized, deactivated.ErrorKind);
        Assert.Equal(wrongPass.ErrorMessage, unknownEmail.ErrorMessage);
        Assert.Equal(wrongPass.ErrorMessage, deactivated.ErrorMessage);
    }

    [Fact]
    public void PasswordHasher_GeneratesUniqueSaltedHashes_AndValidatesCorrectly()
    {
        var user = new User
        {
            Id = Guid.NewGuid(),
            Email = "salt@example.com",
            FirstName = "Salt",
            LastName = "Check",
            PasswordHash = string.Empty,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };

        var hash1 = _passwordHasher.HashPassword(user, "P@ssw0rd!Medifox26");
        var hash2 = _passwordHasher.HashPassword(user, "P@ssw0rd!Medifox26");

        Assert.NotEqual(hash1, hash2);
        Assert.Equal(PasswordVerificationResult.Success, _passwordHasher.VerifyHashedPassword(user, hash1, "P@ssw0rd!Medifox26"));
        Assert.Equal(PasswordVerificationResult.Failed, _passwordHasher.VerifyHashedPassword(user, hash1, "Wrong!Passw0rd2026"));
    }

    [Fact]
    public async Task LoginAsync_UsesConfiguredInvalidCredentialsMessageFromOptions()
    {
        var jwtService = new JwtTokenService(Options.Create(new JwtOptions
        {
            Issuer = "UserManagement.Api",
            Audience = "UserManagement.Client",
            SigningKey = "super-secret-signing-key-at-least-32-bytes-long!",
            ExpirationMinutes = 60
        }));
        var customMessages = Options.Create(new ApiMessageOptions
        {
            InvalidCredentials = "Custom login failure message."
        });

        var service = new AuthService(
            _db,
            _passwordHasher,
            jwtService,
            customMessages,
            NullLogger<AuthService>.Instance);
        var result = await service.LoginAsync(new LoginRequest("nobody@example.com", "Wrong!Password2026#"));

        Assert.Equal(ServiceErrorKind.Unauthorized, result.ErrorKind);
        Assert.Equal("Custom login failure message.", result.ErrorMessage);
    }

    [Fact]
    public async Task LoginAsync_RehashesAndPersistsPassword_WhenHasherReturnsSuccessRehashNeeded()
    {
        var user = CreateUser("rehash@example.com", "Legacy!Password2026#", UserRole.User);
        _db.Users.Add(user);
        await _db.SaveChangesAsync();

        var jwtService = new JwtTokenService(Options.Create(new JwtOptions
        {
            Issuer = "UserManagement.Api",
            Audience = "UserManagement.Client",
            SigningKey = "super-secret-signing-key-at-least-32-bytes-long!",
            ExpirationMinutes = 60
        }));
        var rehashService = new AuthService(
            _db,
            new RehashNeededPasswordHasher(),
            jwtService,
            Options.Create(new ApiMessageOptions()),
            NullLogger<AuthService>.Instance);

        var result = await rehashService.LoginAsync(new LoginRequest("rehash@example.com", "Legacy!Password2026#"));

        Assert.True(result.IsSuccess);
        var reloaded = await _db.Users.AsNoTracking().SingleAsync(u => u.Id == user.Id);
        Assert.Equal("upgraded-hash-v2", reloaded.PasswordHash);
    }

    private sealed class RehashNeededPasswordHasher : IPasswordHasher<User>
    {
        public string HashPassword(User user, string password) => "upgraded-hash-v2";

        public PasswordVerificationResult VerifyHashedPassword(User user, string hashedPassword, string providedPassword) =>
            PasswordVerificationResult.SuccessRehashNeeded;
    }

    private User CreateUser(string email, string password, UserRole role, bool isActive = true)
    {
        var user = new User
        {
            Id = Guid.NewGuid(),
            Email = email,
            FirstName = "Test",
            LastName = "User",
            PasswordHash = string.Empty,
            Role = role,
            IsActive = isActive,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            DeactivatedAtUtc = isActive ? null : DateTimeOffset.UtcNow
        };
        user.PasswordHash = _passwordHasher.HashPassword(user, password);
        return user;
    }
}
