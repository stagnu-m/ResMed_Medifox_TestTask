using UserManagement.Api.Common;
using UserManagement.Api.Contracts;

namespace UserManagement.Api.Services;

public interface IUserService
{
    Task<ServiceResult<CreateUserOutcome>> CreateAsync(
        CreateUserRequest request,
        CallerContext caller,
        CancellationToken ct = default);

    Task<ServiceResult<UserResponse>> GetByIdAsync(
        Guid id,
        CallerContext caller,
        CancellationToken ct = default);

    Task<ServiceResult<PagedResponse<UserResponse>>> ListAsync(
        UserQueryParameters query,
        CallerContext caller,
        CancellationToken ct = default);

    Task<ServiceResult<UserResponse>> UpdateAsync(
        Guid id,
        UpdateUserRequest request,
        CallerContext caller,
        CancellationToken ct = default);

    Task<ServiceResult<bool>> ChangePasswordAsync(
        Guid id,
        ChangePasswordRequest request,
        CallerContext caller,
        CancellationToken ct = default);

    Task<ServiceResult<bool>> DeactivateAsync(
        Guid id,
        CallerContext caller,
        CancellationToken ct = default);
}
