using FieldEvents.Application.Common;
using FieldEvents.Domain;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace FieldEvents.Api.ErrorHandling;

/// <summary>
/// Translates exceptions into RFC 7807 ProblemDetails responses in one place,
/// so controllers stay free of try/catch and every error has the same shape.
/// </summary>
public sealed class ApiExceptionHandler(IProblemDetailsService problemDetails, ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        // Order matters: specific domain exceptions before their DomainException base class.
        var (status, title) = exception switch
        {
            NotFoundException => (StatusCodes.Status404NotFound, "Not found"),
            ForbiddenAccessException or TransitionForbiddenException => (StatusCodes.Status403Forbidden, "Forbidden"),
            UnauthorizedAccessException => (StatusCodes.Status401Unauthorized, "Unauthorized"),
            InvalidStateTransitionException => (StatusCodes.Status409Conflict, "Invalid state transition"),
            ConcurrencyConflictException => (StatusCodes.Status409Conflict, "Concurrent update"),
            ValidationException or DomainException => (StatusCodes.Status400BadRequest, "Request rejected"),
            NotImplementedException => (StatusCodes.Status501NotImplemented, "Not implemented (skeleton)"),
            _ => (StatusCodes.Status500InternalServerError, "Unexpected error")
        };

        if (status >= 500 && status != StatusCodes.Status501NotImplemented)
            logger.LogError(exception, "Unhandled exception");
        else
            logger.LogInformation("Request failed with {Status}: {Message}", status, exception.Message);

        httpContext.Response.StatusCode = status;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = new ProblemDetails
            {
                Status = status,
                Title = title,
                // Internal details are never leaked for unexpected errors.
                Detail = status == StatusCodes.Status500InternalServerError ? null : exception.Message
            }
        });
    }
}
