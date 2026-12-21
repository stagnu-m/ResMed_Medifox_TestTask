using UserManagement.Api.Domain;

namespace UserManagement.Api.Services;

public readonly record struct CallerContext(Guid? UserId, UserRole? Role)
{
    public static CallerContext Anonymous => new(null, null);
    public bool IsAuthenticated => UserId.HasValue;
    public bool IsAdmin => Role == UserRole.Admin;
    public bool IsSelf(Guid targetUserId) => UserId == targetUserId;
    public bool CanAccessUser(Guid targetUserId) => IsAdmin || IsSelf(targetUserId);
}
