using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using UserManagement.Api.Common;
using UserManagement.Api.Contracts;
using UserManagement.Api.Data;
using UserManagement.Api.Domain;

namespace UserManagement.Api.Services;

public sealed class UserService(
    AppDbContext db,
    IPasswordHasher<User> passwordHasher,
    IOptions<ApiMessageOptions> messageOptions) : IUserService
{
    private readonly ApiMessageOptions _messages = messageOptions.Value;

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
                _messages.RegularUsersCannotCreateAccounts);
        }

        if (!caller.IsAuthenticated && requestedRole == UserRole.Admin)
        {
            return ServiceResult<CreateUserOutcome>.Fail(
                ServiceErrorKind.Forbidden,
                _messages.OnlyAdminsCanAssignAdminRole);
        }

        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var exists = await db.Users.AnyAsync(u => u.Email == normalizedEmail, ct);
        if (exists)
        {
            if (caller.IsAdmin)
            {
                return ServiceResult<CreateUserOutcome>.Fail(
                    ServiceErrorKind.Conflict,
                    _messages.EmailAlreadyExists);
            }

            PasswordTimingGuard.SimulateHash(passwordHasher, request.Password);
            return ServiceResult<CreateUserOutcome>.Success(
                new CreateUserOutcome(true, null, _messages.AnonymousRegistrationAccepted));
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
                    _messages.EmailAlreadyExists);
            }

            return ServiceResult<CreateUserOutcome>.Success(
                new CreateUserOutcome(true, null, _messages.AnonymousRegistrationAccepted));
        }

        return caller.IsAdmin
            ? ServiceResult<CreateUserOutcome>.Success(
                new CreateUserOutcome(false, UserResponse.FromEntity(user), null))
            : ServiceResult<CreateUserOutcome>.Success(
                new CreateUserOutcome(true, null, _messages.AnonymousRegistrationAccepted));
    }

    public async Task<ServiceResult<UserResponse>> GetByIdAsync(
        Guid id,
        CallerContext caller,
        CancellationToken ct = default)
    {
        if (!caller.IsAuthenticated)
        {
            return ServiceResult<UserResponse>.Fail(ServiceErrorKind.Unauthorized, _messages.AuthenticationRequired);
        }

        // Enforce self-only RBAC before touching the database to prevent GUID enumeration.
        if (!caller.IsAdmin && caller.UserId != id)
        {
            return ServiceResult<UserResponse>.Fail(
                ServiceErrorKind.Forbidden,
                _messages.ForbiddenViewUser);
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
            ? ServiceResult<UserResponse>.Fail(ServiceErrorKind.NotFound, _messages.UserNotFound)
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
                _messages.AuthenticationRequired);
        }

        if (!caller.IsAdmin)
        {
            return ServiceResult<PagedResponse<UserResponse>>.Fail(
                ServiceErrorKind.Forbidden,
                _messages.AdminRequiredToListUsers);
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

    public async Task<ServiceResult<UserResponse>> UpdateAsync(
        Guid id,
        UpdateUserRequest request,
        CallerContext caller,
        CancellationToken ct = default)
    {
        if (!caller.IsAuthenticated)
        {
            return ServiceResult<UserResponse>.Fail(ServiceErrorKind.Unauthorized, _messages.AuthenticationRequired);
        }

        // Enforce self-or-Admin RBAC before touching the database to prevent GUID enumeration.
        if (!caller.IsAdmin && caller.UserId != id)
        {
            return ServiceResult<UserResponse>.Fail(ServiceErrorKind.Forbidden, _messages.ForbiddenUpdateUser);
        }

        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == id, ct);
        if (user is null)
        {
            return ServiceResult<UserResponse>.Fail(ServiceErrorKind.NotFound, _messages.UserNotFound);
        }

        user.FirstName = request.FirstName.Trim();
        user.LastName = request.LastName.Trim();
        await db.SaveChangesAsync(ct);

        return ServiceResult<UserResponse>.Success(UserResponse.FromEntity(user));
    }

    public async Task<ServiceResult<bool>> ChangePasswordAsync(
        Guid id,
        ChangePasswordRequest request,
        CallerContext caller,
        CancellationToken ct = default)
    {
        if (!caller.IsAuthenticated)
        {
            return ServiceResult<bool>.Fail(ServiceErrorKind.Unauthorized, _messages.AuthenticationRequired);
        }

        // Enforce self-or-Admin RBAC before touching the database to prevent GUID enumeration.
        if (!caller.IsAdmin && caller.UserId != id)
        {
            return ServiceResult<bool>.Fail(ServiceErrorKind.Forbidden, _messages.ForbiddenUpdateUser);
        }

        var isSelf = caller.UserId == id;
        if (isSelf && string.IsNullOrEmpty(request.CurrentPassword))
        {
            return ServiceResult<bool>.Fail(ServiceErrorKind.Validation, _messages.CurrentPasswordRequired);
        }

        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == id, ct);
        if (user is null)
        {
            return ServiceResult<bool>.Fail(ServiceErrorKind.NotFound, _messages.UserNotFound);
        }

        if (isSelf)
        {
            var verification = passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.CurrentPassword!);
            if (verification == PasswordVerificationResult.Failed)
            {
                return ServiceResult<bool>.Fail(ServiceErrorKind.Validation, _messages.InvalidCurrentPassword);
            }

            if (string.Equals(request.CurrentPassword, request.NewPassword, StringComparison.Ordinal))
            {
                return ServiceResult<bool>.Fail(ServiceErrorKind.Validation, _messages.NewPasswordMustDiffer);
            }
        }

        user.PasswordHash = passwordHasher.HashPassword(user, request.NewPassword);
        await db.SaveChangesAsync(ct);

        return ServiceResult<bool>.Success(true);
    }

    public async Task<ServiceResult<bool>> DeactivateAsync(
        Guid id,
        CallerContext caller,
        CancellationToken ct = default)
    {
        if (!caller.IsAuthenticated)
        {
            return ServiceResult<bool>.Fail(ServiceErrorKind.Unauthorized, _messages.AuthenticationRequired);
        }

        // Enforce self-or-Admin RBAC before touching the database to prevent GUID enumeration.
        if (!caller.IsAdmin && caller.UserId != id)
        {
            return ServiceResult<bool>.Fail(
                ServiceErrorKind.Forbidden,
                _messages.ForbiddenDeactivateUser);
        }

        if (caller.IsAdmin && caller.UserId == id)
        {
            return ServiceResult<bool>.Fail(
                ServiceErrorKind.Conflict,
                _messages.AdminCannotDeactivateSelf);
        }

        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == id, ct);
        if (user is null)
        {
            return ServiceResult<bool>.Fail(ServiceErrorKind.NotFound, _messages.UserNotFound);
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
