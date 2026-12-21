namespace UserManagement.Api.Common;

public sealed class ApiMessageOptions
{
    public const string SectionName = "Messages";

    public string InvalidCredentials { get; init; } = "Invalid email or password.";
    public string AnonymousRegistrationAccepted { get; init; } =
        "If the provided email is eligible, the account has been registered.";
    public string AuthenticationRequired { get; init; } = "Authentication is required.";
    public string RegularUsersCannotCreateAccounts { get; init; } =
        "Regular users cannot create new user accounts.";
    public string OnlyAdminsCanAssignAdminRole { get; init; } =
        "Only administrators can assign the Admin role.";
    public string EmailAlreadyExists { get; init; } =
        "A user with this email address already exists.";
    public string ForbiddenViewUser { get; init; } =
        "You are not authorized to view this user.";
    public string AdminRequiredToListUsers { get; init; } =
        "Administrator privileges are required to list users.";
    public string ForbiddenDeactivateUser { get; init; } =
        "You are not authorized to deactivate this user.";
    public string ForbiddenUpdateUser { get; init; } =
        "You are not authorized to update this user.";
    public string CurrentPasswordRequired { get; init; } =
        "Current password is required to change your own password.";
    public string InvalidCurrentPassword { get; init; } =
        "Current password is incorrect.";
    public string NewPasswordMustDiffer { get; init; } =
        "New password must be different from your current password.";
    public string AdminCannotDeactivateSelf { get; init; } =
        "Administrators cannot deactivate their own account.";
    public string CannotResetOtherAdminPassword { get; init; } =
        "Administrators cannot reset another administrator's password.";
    public string CannotDeactivateLastAdmin { get; init; } =
        "Cannot deactivate the last active administrator.";
    public string UserNotFound { get; init; } = "User not found.";
    public string TooManyRequests { get; init; } = "Too many requests. Please try again later.";
    public string UnexpectedError { get; init; } = "An unexpected error occurred.";
}
