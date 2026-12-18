using Microsoft.AspNetCore.Mvc;

namespace UserManagement.Api.Common;

public static class ServiceResultActionExtensions
{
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
