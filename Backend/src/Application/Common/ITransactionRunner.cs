namespace PermissionApp.Application.Common;

/// <summary>Runs work in one database transaction: everything is saved, or nothing is.</summary>
public interface ITransactionRunner
{
    Task<T> RunAsync<T>(Func<Task<T>> work, CancellationToken cancellationToken = default);
}
