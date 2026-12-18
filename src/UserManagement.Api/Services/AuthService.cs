using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using UserManagement.Api.Common;
using UserManagement.Api.Contracts;
using UserManagement.Api.Data;
using UserManagement.Api.Domain;

namespace UserManagement.Api.Services;

public sealed class AuthService(
    AppDbContext db,
    IPasswordHasher<User> passwordHasher,
    IJwtTokenService jwtTokenService) : IAuthService
{
    private const string InvalidCredentialsMessage = "Invalid email or password.";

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

    public async Task<ServiceResult<AuthResponse>> LoginAsync(LoginRequest request, CancellationToken ct = default)
    {
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var user = await db.Users.SingleOrDefaultAsync(u => u.Email == normalizedEmail, ct);

        if (user is null || !user.IsActive)
        {
            // Equalize timing across unknown emails and deactivated accounts.
            passwordHasher.VerifyHashedPassword(DummyUser, DummyHash, request.Password);
            return ServiceResult<AuthResponse>.Fail(ServiceErrorKind.Unauthorized, InvalidCredentialsMessage);
        }

        var verification = passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);
        if (verification == PasswordVerificationResult.Failed)
        {
            return ServiceResult<AuthResponse>.Fail(ServiceErrorKind.Unauthorized, InvalidCredentialsMessage);
        }

        if (verification == PasswordVerificationResult.SuccessRehashNeeded)
        {
            user.PasswordHash = passwordHasher.HashPassword(user, request.Password);
            await db.SaveChangesAsync(ct);
        }

        var (token, expiresAtUtc) = jwtTokenService.CreateToken(user);
        return ServiceResult<AuthResponse>.Success(
            new AuthResponse(token, expiresAtUtc, UserResponse.FromEntity(user)));
    }
}
