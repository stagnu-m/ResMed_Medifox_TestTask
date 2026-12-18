using UserManagement.Api.Domain;

namespace UserManagement.Api.Services;

public interface IJwtTokenService
{
    (string Token, DateTimeOffset ExpiresAtUtc) CreateToken(User user);
}
