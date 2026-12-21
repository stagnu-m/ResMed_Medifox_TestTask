using System.ComponentModel.DataAnnotations;
using UserManagement.Api.Domain;

namespace UserManagement.Api.Contracts;

public sealed record CreateUserRequest(
    [Required, EmailAddress, StringLength(320)]
    string Email,
    [Required, StringLength(128, MinimumLength = 16)]
    string Password,
    [Required, StringLength(100, MinimumLength = 1)]
    string FirstName,
    [Required, StringLength(100, MinimumLength = 1)]
    string LastName,
    [EnumDataType(typeof(UserRole))]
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

        if (!string.IsNullOrEmpty(Password) && !PasswordPolicy.MeetsComplexity(Password))
        {
            yield return new ValidationResult(PasswordPolicy.ComplexityErrorMessage, [nameof(Password)]);
        }
    }
}

public sealed record UpdateUserRequest(
    [Required, StringLength(100, MinimumLength = 1)]
    string FirstName,
    [Required, StringLength(100, MinimumLength = 1)]
    string LastName) : IValidatableObject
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
    }
}

public sealed record ChangePasswordRequest(
    [StringLength(128)]
    string? CurrentPassword,
    [Required, StringLength(128, MinimumLength = 16)]
    string NewPassword) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!string.IsNullOrEmpty(NewPassword) && !PasswordPolicy.MeetsComplexity(NewPassword))
        {
            yield return new ValidationResult(PasswordPolicy.ComplexityErrorMessage, [nameof(NewPassword)]);
        }
    }
}

internal static class PasswordPolicy
{
    public const string ComplexityErrorMessage =
        "Password must be 16-128 characters and include uppercase, lowercase, digit, and special characters.";

    public static bool MeetsComplexity(string password) =>
        password.Any(char.IsUpper) &&
        password.Any(char.IsLower) &&
        password.Any(char.IsDigit) &&
        password.Any(c => !char.IsLetterOrDigit(c));
}

public sealed record CreateUserAcceptedResponse(string Message);

public sealed record CreateUserOutcome(
    bool IsAnonymousAccepted,
    UserResponse? CreatedUser,
    string? AcceptedMessage);

public sealed class UserQueryParameters
{
    public const int MaxPage = 10_000;
    public const int MaxPageSize = 100;

    [Range(1, MaxPage)]
    public int Page { get; init; } = 1;

    [Range(1, MaxPageSize)]
    public int PageSize { get; init; } = 10;

    [StringLength(100)]
    public string? Search { get; init; }

    [EnumDataType(typeof(UserRole))]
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
