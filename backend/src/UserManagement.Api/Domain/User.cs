namespace UserManagement.Api.Domain;

public sealed class User
{
    public Guid Id { get; init; }
    public required string Email { get; set; }
    public required string FirstName { get; set; }
    public required string LastName { get; set; }
    public required string PasswordHash { get; set; }
    public UserRole Role { get; init; } = UserRole.User;
    public bool IsActive { get; set; } = true;
    public Guid SecurityStamp { get; set; } = Guid.NewGuid();
    public DateTimeOffset CreatedAtUtc { get; init; }
    public DateTimeOffset? DeactivatedAtUtc { get; set; }

    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();
}
