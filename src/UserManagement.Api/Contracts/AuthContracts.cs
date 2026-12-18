using System.ComponentModel.DataAnnotations;

namespace UserManagement.Api.Contracts;

public sealed record LoginRequest(
    [Required, EmailAddress, StringLength(320)]
    string Email,
    [Required, StringLength(128, MinimumLength = 1)]
    string Password);

public sealed record AuthResponse(
    string AccessToken,
    DateTimeOffset ExpiresAtUtc,
    UserResponse User);
