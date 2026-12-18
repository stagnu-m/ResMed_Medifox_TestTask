namespace UserManagement.Api.Common;

public enum ServiceErrorKind
{
    Validation,
    Unauthorized,
    Forbidden,
    NotFound,
    Conflict
}

public sealed record ServiceResult<T>
{
    private ServiceResult(T? value, ServiceErrorKind? errorKind, string? errorMessage)
    {
        Value = value;
        ErrorKind = errorKind;
        ErrorMessage = errorMessage;
    }

    public T? Value { get; }
    public ServiceErrorKind? ErrorKind { get; }
    public string? ErrorMessage { get; }
    public bool IsSuccess => ErrorKind is null;

    public static ServiceResult<T> Success(T value) => new(value, null, null);
    public static ServiceResult<T> Fail(ServiceErrorKind kind, string message) => new(default, kind, message);
}
