using UserManagement.Api.Common;
using UserManagement.Api.Contracts;

namespace UserManagement.Api.Services;

public interface IAuthService
{
    Task<ServiceResult<AuthResponse>> LoginAsync(LoginRequest request, CancellationToken ct = default);
}
