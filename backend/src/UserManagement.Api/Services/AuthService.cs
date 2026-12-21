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
    IOptions<ApiMessageOptions> messageOptions,
    ILogger<AuthService> logger) : IAuthService
{
    private readonly ApiMessageOptions _messages = messageOptions.Value;

    public async Task<ServiceResult<AuthResponse>> LoginAsync(LoginRequest request, CancellationToken ct = default)
    {
        var normalizedEmail = User.NormalizeEmail(request.Email);
        var user = await db.Users.SingleOrDefaultAsync(u => u.Email == normalizedEmail, ct);

        if (user is null || !user.IsActive)
        {
            PasswordTimingGuard.SimulateVerify(passwordHasher, request.Password);
            logger.LogWarning("SecurityAudit: LoginFailed Reason={Reason}", user is null ? "UnknownAccount" : "InactiveAccount");
            return ServiceResult<AuthResponse>.Fail(ServiceErrorKind.Unauthorized, _messages.InvalidCredentials);
        }

        var verification = passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);
        if (verification == PasswordVerificationResult.Failed)
        {
            logger.LogWarning("SecurityAudit: LoginFailed UserId={UserId} Reason=InvalidPassword", user.Id);
            return ServiceResult<AuthResponse>.Fail(ServiceErrorKind.Unauthorized, _messages.InvalidCredentials);
        }

        if (verification == PasswordVerificationResult.SuccessRehashNeeded)
        {
            user.PasswordHash = passwordHasher.HashPassword(user, request.Password);
            await db.SaveChangesAsync(ct);
        }

        var (token, expiresAtUtc) = jwtTokenService.CreateToken(user);
        logger.LogInformation("SecurityAudit: LoginSucceeded UserId={UserId} Role={Role}", user.Id, user.Role);
        return ServiceResult<AuthResponse>.Success(
            new AuthResponse(token, expiresAtUtc, UserResponse.FromEntity(user)));
    }
}
