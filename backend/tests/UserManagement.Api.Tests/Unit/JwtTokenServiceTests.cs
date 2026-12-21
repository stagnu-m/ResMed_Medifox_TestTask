using System.IdentityModel.Tokens.Jwt;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using UserManagement.Api.Domain;
using UserManagement.Api.Services;

namespace UserManagement.Api.Tests.Unit;

public sealed class JwtTokenServiceTests
{
    private const string ValidSigningKey = "super-secret-signing-key-at-least-32-bytes-long!";

    [Fact]
    public void CreateToken_IncludesSubRoleJtiIssuerAudienceAndExpiry_WithoutEmailPii()
    {
        var options = Options.Create(new JwtOptions
        {
            Issuer = "UserManagement.Api",
            Audience = "UserManagement.Client",
            SigningKey = ValidSigningKey,
            ExpirationMinutes = 60
        });

        var service = new JwtTokenService(options);
        var user = new User
        {
            Id = Guid.NewGuid(),
            Email = "admin@medifox.local",
            FirstName = "System",
            LastName = "Admin",
            PasswordHash = "hash",
            Role = UserRole.Admin,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };

        var (token, expiresAtUtc) = service.CreateToken(user);

        Assert.False(string.IsNullOrWhiteSpace(token));
        Assert.True(expiresAtUtc > DateTimeOffset.UtcNow.AddMinutes(55));

        var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
        var validationParams = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = "UserManagement.Api",
            ValidateAudience = true,
            ValidAudience = "UserManagement.Client",
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(ValidSigningKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30)
        };

        var principal = handler.ValidateToken(token, validationParams, out var securityToken);
        var jwt = Assert.IsType<JwtSecurityToken>(securityToken);

        Assert.Equal(user.Id.ToString(), principal.FindFirst("sub")?.Value);
        Assert.Equal("Admin", principal.FindFirst("role")?.Value);
        Assert.Equal(user.SecurityStamp.ToString(), principal.FindFirst("sstamp")?.Value);
        Assert.False(string.IsNullOrWhiteSpace(jwt.Id));
        Assert.DoesNotContain(jwt.Claims, c => c.Type is "email" or "unique_name" or "given_name" or "family_name");
    }

    [Fact]
    public void Constructor_Throws_WhenSigningKeyShorterThan32Bytes()
    {
        var options = Options.Create(new JwtOptions
        {
            Issuer = "UserManagement.Api",
            Audience = "UserManagement.Client",
            SigningKey = "too-short-key",
            ExpirationMinutes = 60
        });

        Assert.Throws<InvalidOperationException>(() => new JwtTokenService(options));
    }
}
