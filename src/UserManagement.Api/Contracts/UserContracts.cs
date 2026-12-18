using System.ComponentModel.DataAnnotations;
using UserManagement.Api.Domain;

namespace UserManagement.Api.Contracts;

public sealed record CreateUserRequest(
    [property: Required, EmailAddress, StringLength(320)]
    string Email,
    [property: Required, StringLength(128, MinimumLength = 16)]
    string Password,
    [property: Required, StringLength(100, MinimumLength = 1)]
    string FirstName,
    [property: Required, StringLength(100, MinimumLength = 1)]
    string LastName,
    UserRole? Role = null) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (string.IsNullOrWhiteSpace(FirstName))
        {
            yield return new ValidationResult("First name is required.", [nameof(FirstName)]);
        }

        if (string.IsNullOrWhiteSpace(LastName))
        {
            yield return new ValidationResult("Last name is required.", [nameof(LastName)]);
        }

        if (!string.IsNullOrEmpty(Password))
        {
            var hasUpper = Password.Any(char.IsUpper);
            var hasLower = Password.Any(char.IsLower);
            var hasDigit = Password.Any(char.IsDigit);
            var hasSpecial = Password.Any(c => !char.IsLetterOrDigit(c));

            if (!hasUpper || !hasLower || !hasDigit || !hasSpecial)
            {
                yield return new ValidationResult(
                    "Password must be 16-128 characters and include uppercase, lowercase, digit, and special characters.",
                    [nameof(Password)]);
            }
        }
    }
}

public sealed record CreateUserAcceptedResponse(string Message);

public sealed record CreateUserOutcome(
    bool IsAnonymousAccepted,
    UserResponse? CreatedUser,
    string? AcceptedMessage);

public sealed class UserQueryParameters
{
    [Range(1, int.MaxValue)]
    public int Page { get; init; } = 1;

    [Range(1, 100)]
    public int PageSize { get; init; } = 10;

    [StringLength(100)]
    public string? Search { get; init; }

    public UserRole? Role { get; init; }

    public bool? IsActive { get; init; }
}

public sealed record UserResponse(
    Guid Id,
    string Email,
    string FirstName,
    string LastName,
    UserRole Role,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? DeactivatedAtUtc)
{
    public static UserResponse FromEntity(User user) => new(
        user.Id,
        user.Email,
        user.FirstName,
        user.LastName,
        user.Role,
        user.IsActive,
        user.CreatedAtUtc,
        user.DeactivatedAtUtc);
}

public sealed record PagedResponse<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages);
