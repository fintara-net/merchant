using System.Diagnostics;
using MediatR;
using Microsoft.Extensions.Logging;

namespace PermissionApp.Application.Behaviors;

public sealed class LoggingBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    private readonly ILoggerFactory _loggerFactory;

    public LoggingBehavior(ILoggerFactory loggerFactory)
    {
        _loggerFactory = loggerFactory;
    }

    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        // Logged under the request's own module namespace (e.g. PermissionApp.Application.Features.Users)
        // instead of this generic behavior's own type - that's what makes per-module MinimumLevel.Override
        // entries in appsettings.json actually mean something, instead of every module logging as one
        // indistinguishable "LoggingBehavior" category.
        var logger = _loggerFactory.CreateLogger(typeof(TRequest).Namespace ?? typeof(LoggingBehavior<TRequest, TResponse>).FullName!);
        var requestName = typeof(TRequest).Name;
        var stopwatch = Stopwatch.StartNew();

        using (logger.BeginScope("{RequestName}", requestName))
        {
            logger.LogInformation("Handling {RequestName}", requestName);

            try
            {
                var response = await next(cancellationToken);
                logger.LogInformation("Handled {RequestName} in {ElapsedMilliseconds}ms", requestName, stopwatch.ElapsedMilliseconds);
                return response;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "{RequestName} failed after {ElapsedMilliseconds}ms", requestName, stopwatch.ElapsedMilliseconds);
                throw;
            }
        }
    }
}
