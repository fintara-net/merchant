namespace PermissionApp.Application.Features.Lending;

/// <summary>A bank the lending system (LOS) offers loans through</summary>
public sealed record LendingBank(string Id, string Code, string Name);

/// <summary>Calls to the lending system (OneBNPL LOS)</summary>
public interface ILosClient
{
    /// <summary>The active banks, by name</summary>
    Task<IReadOnlyList<LendingBank>> GetBanksAsync(CancellationToken cancellationToken);
}

/// <summary>LOS is not set up, didn't answer, or answered with an error</summary>
public sealed class LosUnavailableException(string message, Exception? inner = null) : Exception(message, inner);
