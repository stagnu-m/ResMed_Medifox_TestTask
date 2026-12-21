using Microsoft.AspNetCore.Mvc;
using UserManagement.Api.Contracts;

namespace UserManagement.Api.Common;

public static class ServiceResultActionExtensions
{
    public static ActionResult ToCreateUserResult(
        this ControllerBase controller,
        ServiceResult<CreateUserOutcome> result,
        string getByIdActionName)
    {
        if (!result.IsSuccess)
        {
            return controller.ToProblemResult(result);
        }

        var outcome = result.Value!;
        return outcome.IsAnonymousAccepted
            ? controller.Accepted(new CreateUserAcceptedResponse(outcome.AcceptedMessage!))
            : controller.CreatedAtAction(getByIdActionName, new { id = outcome.CreatedUser!.Id }, outcome.CreatedUser);
    }

    public static ActionResult ToProblemResult<T>(this ControllerBase controller, ServiceResult<T> result)
    {
        var (statusCode, title) = result.ErrorKind switch
        {
            ServiceErrorKind.Validation => (StatusCodes.Status400BadRequest, "Validation failed"),
            ServiceErrorKind.Unauthorized => (StatusCodes.Status401Unauthorized, "Unauthorized"),
            ServiceErrorKind.Forbidden => (StatusCodes.Status403Forbidden, "Forbidden"),
            ServiceErrorKind.NotFound => (StatusCodes.Status404NotFound, "Not Found"),
            ServiceErrorKind.Conflict => (StatusCodes.Status409Conflict, "Conflict"),
            _ => (StatusCodes.Status500InternalServerError, "Unexpected error")
        };

        return controller.Problem(
            title: title,
            detail: result.ErrorMessage,
            statusCode: statusCode);
    }
}
