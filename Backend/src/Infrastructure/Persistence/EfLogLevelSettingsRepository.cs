using Microsoft.EntityFrameworkCore;
using PermissionApp.Application.Features.LogLevelSettings;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Infrastructure.Persistence;

public sealed class EfLogLevelSettingsRepository : ILogLevelSettingsRepository
{
    private readonly AppDbContext _dbContext;

    public EfLogLevelSettingsRepository(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<IReadOnlyList<LogLevelSetting>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        return await _dbContext.LogLevelSettings.ToListAsync(cancellationToken);
    }

    public async Task AddAsync(LogLevelSetting setting, CancellationToken cancellationToken = default)
    {
        await _dbContext.LogLevelSettings.AddAsync(setting, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }
}
