using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UserManagement.Api.Common;
using UserManagement.Api.Contracts;
using UserManagement.Api.Services;

namespace UserManagement.Api.Controllers;

/// <summary>
/// User lifecycle and profile endpoints with role-based access control (Admin vs. Regular User).
/// </summary>
[ApiController]
[Route("api/users")]
public sealed class UsersController(IUserService userService) : ControllerBase
{
    /// <summary>
    /// Registers a new user (anonymous, returns 202 Accepted to prevent email enumeration)
    /// or creates a user as an authenticated Admin (returns 201 Created or 409 Conflict).
    /// </summary>
    [HttpPost]
    [AllowAnonymous]
    [ProducesResponseType(typeof(UserResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(CreateUserAcceptedResponse), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(
        [FromBody] CreateUserRequest request,
        CancellationToken ct)
    {
        var caller = User.ToCallerContext();
        var result = await userService.CreateAsync(request, caller, ct);

        if (!result.IsSuccess)
        {
            return this.ToProblemResult(result);
        }

        var outcome = result.Value!;
        if (outcome.IsAnonymousAccepted)
        {
            return Accepted(new CreateUserAcceptedResponse(outcome.AcceptedMessage!));
        }

        return CreatedAtAction(
            nameof(GetById),
            new { id = outcome.CreatedUser!.Id },
            outcome.CreatedUser);
    }

    /// <summary>
    /// Fetches a single user by ID. Admins may view any user; regular users may only view their own profile.
    /// </summary>
    [HttpGet("{id:guid}")]
    [Authorize]
    [ProducesResponseType(typeof(UserResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<UserResponse>> GetById(
        Guid id,
        CancellationToken ct)
    {
        var result = await userService.GetByIdAsync(id, User.ToCallerContext(), ct);
        return result.IsSuccess ? Ok(result.Value) : this.ToProblemResult(result);
    }

    /// <summary>
    /// Lists users with pagination and optional search, role, and active-status filters. Admin role required.
    /// </summary>
    [HttpGet]
    [Authorize(Roles = "Admin")]
    [ProducesResponseType(typeof(PagedResponse<UserResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<PagedResponse<UserResponse>>> List(
        [FromQuery] UserQueryParameters query,
        CancellationToken ct)
    {
        var result = await userService.ListAsync(query, User.ToCallerContext(), ct);
        return result.IsSuccess ? Ok(result.Value) : this.ToProblemResult(result);
    }

    /// <summary>
    /// Soft-deletes (deactivates) a user account. Admins may deactivate other users;
    /// regular users may deactivate their own account.
    /// </summary>
    [HttpDelete("{id:guid}")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Deactivate(
        Guid id,
        CancellationToken ct)
    {
        var result = await userService.DeactivateAsync(id, User.ToCallerContext(), ct);
        return result.IsSuccess ? NoContent() : this.ToProblemResult(result);
    }
}
