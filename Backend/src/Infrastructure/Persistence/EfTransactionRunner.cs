using Microsoft.EntityFrameworkCore;
using PermissionApp.Application.Common;

namespace PermissionApp.Infrastructure.Persistence;

/// <summary>Wraps work in one database transaction on the request's DbContext.</summary>
public sealed class EfTransactionRunner : ITransactionRunner
{
    private readonly AppDbContext _dbContext;

    public EfTransactionRunner(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<T> RunAsync<T>(Func<Task<T>> work, CancellationToken cancellationToken = default)
    {
        // Already inside a transaction: just join it
        if (_dbContext.Database.CurrentTransaction is not null)
        {
            return await work();
        }

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var result = await work();
            await transaction.CommitAsync(cancellationToken);
            return result;
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            // Forget the half-saved entities so nothing else in this request saves them later
            _dbContext.ChangeTracker.Clear();
            throw;
        }
    }
}
