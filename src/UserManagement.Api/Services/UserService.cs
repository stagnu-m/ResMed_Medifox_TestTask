using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using UserManagement.Api.Common;
using UserManagement.Api.Contracts;
using UserManagement.Api.Data;
using UserManagement.Api.Domain;

namespace UserManagement.Api.Services;

public sealed class UserService(
    AppDbContext db,
    IPasswordHasher<User> passwordHasher) : IUserService
{
    public const string AnonymousAcceptedMessage =
        "If the provided email is eligible, the account has been registered.";

    private static readonly User DummyUser = new()
    {
        Id = Guid.Empty,
        Email = "dummy@invalid.local",
        FirstName = "Dummy",
        LastName = "User",
        PasswordHash = string.Empty,
        CreatedAtUtc = DateTimeOffset.UnixEpoch
    };

    public async Task<ServiceResult<CreateUserOutcome>> CreateAsync(
        CreateUserRequest request,
        CallerContext caller,
        CancellationToken ct = default)
    {
        var requestedRole = request.Role ?? UserRole.User;

        if (caller.IsAuthenticated && !caller.IsAdmin)
        {
            return ServiceResult<CreateUserOutcome>.Fail(
                ServiceErrorKind.Forbidden,
                "Regular users cannot create new user accounts.");
        }

        if (!caller.IsAuthenticated && requestedRole == UserRole.Admin)
        {
            return ServiceResult<CreateUserOutcome>.Fail(
                ServiceErrorKind.Forbidden,
                "Only administrators can assign the Admin role.");
        }

        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var exists = await db.Users.AnyAsync(u => u.Email == normalizedEmail, ct);
        if (exists)
        {
            if (caller.IsAdmin)
            {
                return ServiceResult<CreateUserOutcome>.Fail(
                    ServiceErrorKind.Conflict,
                    "A user with this email address already exists.");
            }

            // Equalize timing and avoid leaking account existence to anonymous callers.
            passwordHasher.HashPassword(DummyUser, request.Password);
            return ServiceResult<CreateUserOutcome>.Success(
                new CreateUserOutcome(true, null, AnonymousAcceptedMessage));
        }

        var user = new User
        {
            Id = Guid.NewGuid(),
            Email = normalizedEmail,
            FirstName = request.FirstName.Trim(),
            LastName = request.LastName.Trim(),
            PasswordHash = string.Empty,
            Role = caller.IsAdmin ? requestedRole : UserRole.User,
            IsActive = true,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };
        user.PasswordHash = passwordHasher.HashPassword(user, request.Password);

        db.Users.Add(user);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            if (caller.IsAdmin)
            {
                return ServiceResult<CreateUserOutcome>.Fail(
                    ServiceErrorKind.Conflict,
                    "A user with this email address already exists.");
            }

            return ServiceResult<CreateUserOutcome>.Success(
                new CreateUserOutcome(true, null, AnonymousAcceptedMessage));
        }

        return caller.IsAdmin
            ? ServiceResult<CreateUserOutcome>.Success(
                new CreateUserOutcome(false, UserResponse.FromEntity(user), null))
            : ServiceResult<CreateUserOutcome>.Success(
                new CreateUserOutcome(true, null, AnonymousAcceptedMessage));
    }

    public async Task<ServiceResult<UserResponse>> GetByIdAsync(
        Guid id,
        CallerContext caller,
        CancellationToken ct = default)
    {
        if (!caller.IsAuthenticated)
        {
            return ServiceResult<UserResponse>.Fail(ServiceErrorKind.Unauthorized, "Authentication is required.");
        }

        // Enforce self-only RBAC before touching the database to prevent GUID enumeration.
        if (!caller.IsAdmin && caller.UserId != id)
        {
            return ServiceResult<UserResponse>.Fail(
                ServiceErrorKind.Forbidden,
                "You are not authorized to view this user.");
        }

        var user = await db.Users
            .AsNoTracking()
            .Where(u => u.Id == id)
            .Select(u => new UserResponse(
                u.Id,
                u.Email,
                u.FirstName,
                u.LastName,
                u.Role,
                u.IsActive,
                u.CreatedAtUtc,
                u.DeactivatedAtUtc))
            .SingleOrDefaultAsync(ct);

        return user is null
            ? ServiceResult<UserResponse>.Fail(ServiceErrorKind.NotFound, "User not found.")
            : ServiceResult<UserResponse>.Success(user);
    }

    public async Task<ServiceResult<PagedResponse<UserResponse>>> ListAsync(
        UserQueryParameters query,
        CallerContext caller,
        CancellationToken ct = default)
    {
        if (!caller.IsAuthenticated)
        {
            return ServiceResult<PagedResponse<UserResponse>>.Fail(
                ServiceErrorKind.Unauthorized,
                "Authentication is required.");
        }

        if (!caller.IsAdmin)
        {
            return ServiceResult<PagedResponse<UserResponse>>.Fail(
                ServiceErrorKind.Forbidden,
                "Administrator privileges are required to list users.");
        }

        var usersQuery = db.Users.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim().ToLowerInvariant();
            usersQuery = usersQuery.Where(u =>
                u.Email.ToLower().Contains(term) ||
                u.FirstName.ToLower().Contains(term) ||
                u.LastName.ToLower().Contains(term));
        }

        if (query.Role.HasValue)
        {
            usersQuery = usersQuery.Where(u => u.Role == query.Role.Value);
        }

        if (query.IsActive.HasValue)
        {
            usersQuery = usersQuery.Where(u => u.IsActive == query.IsActive.Value);
        }

        var totalCount = await usersQuery.CountAsync(ct);
        var totalPages = totalCount == 0
            ? 0
            : (int)Math.Ceiling(totalCount / (double)query.PageSize);

        var items = await usersQuery
            .OrderByDescending(u => u.CreatedAtUtc)
            .ThenBy(u => u.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(u => new UserResponse(
                u.Id,
                u.Email,
                u.FirstName,
                u.LastName,
                u.Role,
                u.IsActive,
                u.CreatedAtUtc,
                u.DeactivatedAtUtc))
            .ToListAsync(ct);

        return ServiceResult<PagedResponse<UserResponse>>.Success(
            new PagedResponse<UserResponse>(items, query.Page, query.PageSize, totalCount, totalPages));
    }

    public async Task<ServiceResult<bool>> DeactivateAsync(
        Guid id,
        CallerContext caller,
        CancellationToken ct = default)
    {
        if (!caller.IsAuthenticated)
        {
            return ServiceResult<bool>.Fail(ServiceErrorKind.Unauthorized, "Authentication is required.");
        }

        // Enforce self-or-Admin RBAC before touching the database to prevent GUID enumeration.
        if (!caller.IsAdmin && caller.UserId != id)
        {
            return ServiceResult<bool>.Fail(
                ServiceErrorKind.Forbidden,
                "You are not authorized to deactivate this user.");
        }

        if (caller.IsAdmin && caller.UserId == id)
        {
            return ServiceResult<bool>.Fail(
                ServiceErrorKind.Conflict,
                "Administrators cannot deactivate their own account.");
        }

        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == id, ct);
        if (user is null)
        {
            return ServiceResult<bool>.Fail(ServiceErrorKind.NotFound, "User not found.");
        }

        if (user.IsActive)
        {
            user.IsActive = false;
            user.DeactivatedAtUtc = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
        }

        return ServiceResult<bool>.Success(true);
    }
}
