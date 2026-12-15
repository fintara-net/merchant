using System.Text.Json;
using System.Text.Json.Serialization;

namespace PermissionApp.Infrastructure.PlusGateway.Wire;

/// <summary>The gateway's JSON: camelCase, nulls left out, numbers also read from strings.</summary>
internal static class GatewayJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static byte[] Write<T>(T body) => JsonSerializer.SerializeToUtf8Bytes(body, Options);
}

internal sealed record GatewayFieldError(string? Field, string? Message);

/// <summary>Every gateway answer: <c>{ success, code, message, correlationId, data, errors }</c>.</summary>
internal sealed record Envelope<T>(
    bool Success, string? Code, string? Message, string? CorrelationId, T? Data, IReadOnlyList<GatewayFieldError>? Errors);

internal static class Envelope
{
    /// <summary>The answer, or null when it isn't one (an HTML error page, an empty body, broken JSON).</summary>
    public static Envelope<T>? TryRead<T>(ReadOnlySpan<byte> json)
    {
        if (json.IsEmpty) return null;
        try
        {
            var envelope = JsonSerializer.Deserialize<Envelope<T>>(json, GatewayJson.Options);
            return string.IsNullOrWhiteSpace(envelope?.Code) ? null : envelope;
        }
        catch (Exception e) when (e is NotSupportedException or JsonException or InvalidOperationException)
        {
            return null;
        }
    }
}
