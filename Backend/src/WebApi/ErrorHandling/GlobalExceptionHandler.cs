using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace PermissionApp.WebApi.ErrorHandling;

// Catches anything not already caught by a controller's own try/catch. Never leaks exception
// details to the client - the full exception is only ever written to the log. In Development,
// this handler is not registered at all; ASP.NET Core's built-in developer exception page (auto-
// enabled by WebApplication.CreateBuilder when the environment is Development) is unaffected.
public sealed class GlobalExceptionHandler : IExceptionHandler
{
    private readonly ILogger<GlobalExceptionHandler> _logger;

    public GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger)
    {
        _logger = logger;
    }

    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        _logger.LogError(exception, "Unhandled exception on {Method} {Path}", httpContext.Request.Method, httpContext.Request.Path);

        var (status, message) = Classify(exception);

        httpContext.Response.StatusCode = status;
        await httpContext.Response.WriteAsJsonAsync(new { message }, cancellationToken);
        return true;
    }

    private static (int Status, string Message) Classify(Exception exception)
    {
        if (exception is DbUpdateException { InnerException: PostgresException pg })
        {
            if (pg.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                return (StatusCodes.Status409Conflict, "A record with the same unique value already exists.");
            }

            if (pg.SqlState == PostgresErrorCodes.ForeignKeyViolation)
            {
                return (StatusCodes.Status409Conflict, "This record cannot be changed because other data still depends on it.");
            }
        }

        return (StatusCodes.Status500InternalServerError, "An unexpected error occurred.");
    }
}
