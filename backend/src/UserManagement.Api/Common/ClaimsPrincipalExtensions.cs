using System.Security.Claims;
using UserManagement.Api.Domain;
using UserManagement.Api.Services;

namespace UserManagement.Api.Common;

public static class ClaimsPrincipalExtensions
{
    public static CallerContext ToCallerContext(this ClaimsPrincipal principal)
    {
        if (principal.Identity?.IsAuthenticated != true)
        {
            return CallerContext.Anonymous;
        }

        var subValue = principal.FindFirst("sub")?.Value;
        var roleValue = principal.FindFirst("role")?.Value;

        var userId = Guid.TryParse(subValue, out var parsedId) ? parsedId : (Guid?)null;
        var role = Enum.TryParse<UserRole>(roleValue, ignoreCase: true, out var parsedRole)
            ? parsedRole
            : (UserRole?)null;

        return new CallerContext(userId, role);
    }
}
