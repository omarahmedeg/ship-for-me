namespace ShipForMe.BuildingBlocks.Common;

/// <summary>
/// A business-rule failure that maps to a well-defined HTTP status (RFC 7807 problem details).
/// Throw from application code; <see cref="Hosting.GlobalExceptionHandler"/> converts it.
/// </summary>
public class AppException(int statusCode, string code, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
    public string Code { get; } = code;

    public static AppException BadRequest(string code, string message) => new(400, code, message);
    public static AppException Unauthorized(string message = "Authentication is required.") => new(401, "unauthorized", message);
    public static AppException Forbidden(string message = "You are not allowed to perform this action.") => new(403, "forbidden", message);
    public static AppException Forbidden(string code, string message) => new(403, code, message);
    public static AppException NotFound(string entity, object? id = null) =>
        new(404, "not_found", id is null ? $"{entity} was not found." : $"{entity} '{id}' was not found.");
    public static AppException Conflict(string code, string message) => new(409, code, message);
    public static AppException Unprocessable(string code, string message) => new(422, code, message);
    public static AppException TooManyRequests(string message = "Too many requests. Please try again later.") => new(429, "rate_limited", message);
    public static AppException Unavailable(string message) => new(503, "unavailable", message);
}
