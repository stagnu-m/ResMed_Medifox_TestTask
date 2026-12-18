using System.ComponentModel.DataAnnotations;

namespace UserManagement.Api.Services;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    [Required]
    public string Issuer { get; init; } = "UserManagement.Api";

    [Required]
    public string Audience { get; init; } = "UserManagement.Client";

    [Required, MinLength(32)]
    public string SigningKey { get; init; } = string.Empty;

    [Range(5, 1440)]
    public int ExpirationMinutes { get; init; } = 60;
}
