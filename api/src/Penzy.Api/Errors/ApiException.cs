namespace Penzy.Api.Errors;

/// <summary>The Error schema in openapi.yaml.</summary>
public sealed record ApiError(string Code, string Message);

/// <summary>Thrown for an expected failure; the error handler turns it into an ApiError response.</summary>
public sealed class ApiException(int status, string code, string message) : Exception(message)
{
    public int Status { get; } = status;
    public string Code { get; } = code;

    public static ApiException BadRequest(string message) => new(StatusCodes.Status400BadRequest, "bad_request", message);
    public static ApiException NotFound(string message = "Not found.") => new(StatusCodes.Status404NotFound, "not_found", message);
    public static ApiException Conflict(string code, string message) => new(StatusCodes.Status409Conflict, code, message);
}
