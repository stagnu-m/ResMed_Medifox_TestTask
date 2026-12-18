using System.ComponentModel.DataAnnotations;

namespace UserManagement.Api.Contracts;

public sealed record LoginRequest(
    [property: Required, EmailAddress, StringLength(320)]
    string Email,
    [property: Required, StringLength(128, MinimumLength = 1)]
    string Password);

public sealed record AuthResponse(
    string AccessToken,
    DateTimeOffset ExpiresAtUtc,
    UserResponse User);
