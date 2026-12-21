using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using UserManagement.Api.Common;
using UserManagement.Api.Contracts;
using UserManagement.Api.Extensions;
using UserManagement.Api.Services;

namespace UserManagement.Api.Controllers;

/// <summary>
/// Authentication endpoints issuing signed JWT Bearer access tokens.
/// </summary>
[ApiController]
[Route("api/auth")]
public sealed class AuthController(IAuthService authService) : ControllerBase
{
    /// <summary>
    /// Authenticates a user by email and password and returns a signed JWT access token.
    /// </summary>
    /// <remarks>
    /// The returned JWT intentionally omits PII (such as email or display name) and contains only
    /// <c>sub</c>, <c>role</c>, <c>jti</c>, <c>iss</c>, <c>aud</c>, and <c>exp</c>.
    /// </remarks>
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(ServiceCollectionExtensions.AuthRateLimitPolicy)]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<AuthResponse>> Login(
        [FromBody] LoginRequest request,
        CancellationToken ct)
    {
        var result = await authService.LoginAsync(request, ct);
        return result.IsSuccess ? Ok(result.Value) : this.ToProblemResult(result);
    }
}
