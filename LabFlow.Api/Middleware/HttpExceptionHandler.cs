using LabFlow.Application.Shared.Exceptions;
using LabFlow.Domain.Shared;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace LabFlow.Api.Middleware;

/// <summary>
/// Translates Application and Domain exceptions into HTTP responses with a ProblemDetails body (DDD 0.2).
/// Any other exception is left to the default handler, which returns 500 without internal details.
/// </summary>
public sealed class HttpExceptionHandler : IExceptionHandler
{
    private readonly IProblemDetailsService _problemDetails;

    public HttpExceptionHandler(IProblemDetailsService problemDetails)
    {
        _problemDetails = problemDetails;
    }

    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (Map(exception) is not { } mapped)
        {
            return false;
        }

        var (status, title) = mapped;
        httpContext.Response.StatusCode = status;
        return await _problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = new ProblemDetails
            {
                Status = status,
                Title = title,
                Detail = exception.Message
            }
        });
    }

    internal static (int Status, string Title)? Map(Exception exception) => exception switch
    {
        NotFoundException => (StatusCodes.Status404NotFound, "Not found"),
        ForbiddenException => (StatusCodes.Status403Forbidden, "Forbidden"),
        ConflictException => (StatusCodes.Status409Conflict, "Conflict"),
        ConcurrencyException => (StatusCodes.Status409Conflict, "Concurrent change"),
        ValidationException => (StatusCodes.Status400BadRequest, "Invalid request"),
        DomainException => (StatusCodes.Status422UnprocessableEntity, "Business rule violated"),
        _ => null
    };
}
