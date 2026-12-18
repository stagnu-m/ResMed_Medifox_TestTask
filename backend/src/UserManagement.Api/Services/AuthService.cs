using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using UserManagement.Api.Common;
using UserManagement.Api.Contracts;
using UserManagement.Api.Data;
using UserManagement.Api.Domain;

namespace UserManagement.Api.Services;

public sealed class AuthService(
    AppDbContext db,
    IPasswordHasher<User> passwordHasher,
    IJwtTokenService jwtTokenService,
    IOptions<ApiMessageOptions> messageOptions) : IAuthService
{
    private readonly ApiMessageOptions _messages = messageOptions.Value;

    public async Task<ServiceResult<AuthResponse>> LoginAsync(LoginRequest request, CancellationToken ct = default)
    {
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var user = await db.Users.SingleOrDefaultAsync(u => u.Email == normalizedEmail, ct);

        if (user is null || !user.IsActive)
        {
            PasswordTimingGuard.SimulateVerify(passwordHasher, request.Password);
            return ServiceResult<AuthResponse>.Fail(ServiceErrorKind.Unauthorized, _messages.InvalidCredentials);
        }

        var verification = passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);
        if (verification == PasswordVerificationResult.Failed)
        {
            return ServiceResult<AuthResponse>.Fail(ServiceErrorKind.Unauthorized, _messages.InvalidCredentials);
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
