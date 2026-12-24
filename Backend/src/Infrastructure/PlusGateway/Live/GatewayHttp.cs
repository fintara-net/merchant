using System.Diagnostics;
using System.Net.Http.Headers;
using Microsoft.Extensions.Logging;
using PermissionApp.Application.Features.Lending.Gateway;
using PermissionApp.Infrastructure.PlusGateway.Wire;

namespace PermissionApp.Infrastructure.PlusGateway.Live;

/// <summary>An answer the gateway gave: its HTTP status and envelope.</summary>
internal sealed record GatewayAnswer<T>(int Status, Envelope<T> Envelope, int? RetryAfterSeconds)
{
    public bool Succeeded => Status is >= 200 and < 300 && Envelope.Success;
}

/// <summary>
/// One call to the gateway: signed (SigningHandler), timed out by the client, never retried.
/// No answer, a 5xx or something that isn't the gateway's JSON counts against the breaker and is
/// "unavailable". Logs the step, status, code and time only; never a body.
/// </summary>
internal sealed class GatewayHttp(HttpClient http, CircuitBreaker breaker, ILogger<GatewayHttp> logger)
{
    private const int MaxAnswerBytes = 1_048_576;

    /// <summary>Whether calls are paused after repeated failures.</summary>
    public bool IsPaused => breaker.IsOpen;

    public async Task<GatewayAnswer<T>> SendAsync<T>(
        GatewayStep step, HttpMethod method, string path, object? body, CancellationToken cancellationToken)
    {
        if (breaker.IsOpen)
        {
            throw new PlusGatewayUnavailableException("The Plus Gateway is paused after repeated failures.");
        }

        using var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            request.Content = new ByteArrayContent(GatewayJson.Write(body));
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "utf-8" };
        }

        var timer = Stopwatch.StartNew();
        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw Failure(step, timer, "timed out", null);
        }
        catch (HttpRequestException e)
        {
            throw Failure(step, timer, "couldn't be reached", e);
        }

        using (response)
        {
            var status = (int)response.StatusCode;
            byte[] bytes;
            try
            {
                bytes = await ReadAsync(response, cancellationToken);
            }
            catch (Exception e) when (e is HttpRequestException or IOException
                || (e is OperationCanceledException && !cancellationToken.IsCancellationRequested))
            {
                throw Failure(step, timer, $"broke off its answer (HTTP {status})", e);
            }

            var envelope = Envelope.TryRead<T>(bytes);
            if (envelope is null || status >= 500)
            {
                throw Failure(step, timer, $"answered HTTP {status} {envelope?.Code ?? "without the gateway's JSON"}", null);
            }

            breaker.Succeeded();
            logger.LogInformation("Plus Gateway {Step}: HTTP {Status} {Code} in {Ms} ms (correlation {CorrelationId})",
                step, status, envelope.Code, timer.ElapsedMilliseconds, envelope.CorrelationId);
            var retryAfter = response.Headers.RetryAfter?.Delta is { } delta ? (int)Math.Ceiling(delta.TotalSeconds) : (int?)null;
            return new GatewayAnswer<T>(status, envelope, retryAfter);
        }
    }

    private static async Task<byte[]> ReadAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > MaxAnswerBytes) throw new IOException("The answer is too large.");
            buffer.Write(chunk, 0, read);
        }
        return buffer.ToArray();
    }

    /// <summary>A success answer missing what the step needs: counted like no answer.</summary>
    public PlusGatewayUnavailableException BadAnswer(GatewayStep step) => Failure(step, null, "gave an answer we can't use", null);

    /// <summary>A failure the breaker counts; the message names no customer data.</summary>
    private PlusGatewayUnavailableException Failure(GatewayStep step, Stopwatch? timer, string what, Exception? inner)
    {
        var opened = breaker.Failed();
        logger.LogWarning("Plus Gateway {Step} {What} after {Ms} ms{Opened}",
            step, what, timer?.ElapsedMilliseconds ?? 0, opened ? "; pausing calls for 30 seconds" : "");
        return new PlusGatewayUnavailableException($"The Plus Gateway {what} ({step}).", inner);
    }
}
