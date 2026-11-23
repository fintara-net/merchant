using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using PermissionApp.Application.Features.Lending;

namespace PermissionApp.Infrastructure.Lending;

public sealed class LosOptions
{
    public const string Section = "Los";
    public string BaseUrl { get; set; } = "";
    public int TimeoutSeconds { get; set; } = 10;
}

/// <summary>
/// Reads LOS's envelope { success, code, message, data } (API spec v1.0, "Get Bank List").
/// Never logs customer data.
/// </summary>
public sealed class LosClient(HttpClient http, ILogger<LosClient> logger) : ILosClient
{
    public async Task<IReadOnlyList<LendingBank>> GetBanksAsync(CancellationToken cancellationToken)
    {
        if (http.BaseAddress is null)
        {
            throw new LosUnavailableException("Lending isn't set up on this server yet (Los:BaseUrl).");
        }

        LosEnvelope<BankListData>? body;
        try
        {
            body = await http.GetFromJsonAsync<LosEnvelope<BankListData>>("api/v1/banks", cancellationToken);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            if (cancellationToken.IsCancellationRequested) throw; // the user left the page
            logger.LogWarning(e, "LOS bank list request failed");
            throw new LosUnavailableException("The lending system didn't respond. Try again in a moment.", e);
        }

        if (body is not { Success: true })
        {
            logger.LogWarning("LOS bank list answered with code {Code}", body?.Code);
            throw new LosUnavailableException("The lending system couldn't list the banks. Try again in a moment.");
        }

        // The spec: show only active banks
        return (body.Data?.Banks ?? [])
            .Where(b => b.IsActive && !string.IsNullOrWhiteSpace(b.BankId))
            .Select(b => new LendingBank(b.BankId!, b.BankCode ?? "", b.BankName ?? b.BankId!))
            .OrderBy(b => b.Name)
            .ToList();
    }

    private sealed record LosEnvelope<T>(bool Success, string? Code, string? Message, T? Data);
    private sealed record BankListData(List<LosBank>? Banks);
    private sealed record LosBank(string? BankId, string? BankCode, string? BankName, bool IsActive);
}
