using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.LogLevelSettings;

public interface ILogLevelSettingsRepository
{
    Task<IReadOnlyList<LogLevelSetting>> GetAllAsync(CancellationToken cancellationToken = default);
    Task AddAsync(LogLevelSetting setting, CancellationToken cancellationToken = default);
}
