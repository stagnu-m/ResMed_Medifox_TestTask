using System.ComponentModel.DataAnnotations;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace UserManagement.Api.Services;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";
    public const int MinSigningKeyBytes = 32;

    [Required]
    public string Issuer { get; init; } = "UserManagement.Api";

    [Required]
    public string Audience { get; init; } = "UserManagement.Client";

    [Required]
    public string SigningKey { get; init; } = string.Empty;

    [Range(5, 1440)]
    public int ExpirationMinutes { get; init; } = 60;

    public bool HasValidSigningKey() =>
        Encoding.UTF8.GetByteCount(SigningKey ?? string.Empty) >= MinSigningKeyBytes;

    public SymmetricSecurityKey CreateSigningKey()
    {
        var keyBytes = Encoding.UTF8.GetBytes(SigningKey ?? string.Empty);
        if (keyBytes.Length < MinSigningKeyBytes)
        {
            throw new InvalidOperationException(
                $"Jwt:SigningKey must be at least {MinSigningKeyBytes} bytes long.");
        }

        return new SymmetricSecurityKey(keyBytes);
    }
}
