using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ShipForMe.BuildingBlocks.Common;

namespace ShipForMe.BuildingBlocks.Hosting;

/// <summary>Maps exceptions to RFC 7807 problem details. Unexpected errors never leak internals.</summary>
public sealed class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger, IProblemDetailsService problemDetails)
    : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        ProblemDetails problem;

        switch (exception)
        {
            case AppException app:
                problem = new ProblemDetails { Status = app.StatusCode, Title = app.Message };
                problem.Extensions["code"] = app.Code;
                if (app.StatusCode >= 500) logger.LogError(exception, "Application error {Code}", app.Code);
                else logger.LogInformation("Request rejected: {Code} {Message}", app.Code, app.Message);
                break;

            case ValidationException validation:
                problem = new ProblemDetails { Status = 400, Title = "One or more validation errors occurred." };
                problem.Extensions["code"] = "validation_failed";
                problem.Extensions["errors"] = validation.Errors
                    .GroupBy(e => e.PropertyName)
                    .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray());
                break;

            case DbUpdateConcurrencyException:
                problem = new ProblemDetails { Status = 409, Title = "The resource was modified by someone else. Reload and retry." };
                problem.Extensions["code"] = "concurrency_conflict";
                break;

            case DbUpdateException { InnerException: Npgsql.PostgresException { SqlState: "23505" } }:
                problem = new ProblemDetails { Status = 409, Title = "A record with the same unique value already exists." };
                problem.Extensions["code"] = "duplicate";
                break;

            case BadHttpRequestException bad:
                problem = new ProblemDetails { Status = bad.StatusCode, Title = "The request was malformed." };
                problem.Extensions["code"] = "bad_request";
                break;

            case OperationCanceledException when context.RequestAborted.IsCancellationRequested:
                context.Response.StatusCode = 499;
                return true;

            default:
                logger.LogError(exception, "Unhandled exception for {Method} {Path}", context.Request.Method, context.Request.Path);
                problem = new ProblemDetails { Status = 500, Title = "An unexpected error occurred." };
                problem.Extensions["code"] = "internal_error";
                break;
        }

        context.Response.StatusCode = problem.Status ?? 500;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = problem,
            Exception = exception
        });
    }
}
