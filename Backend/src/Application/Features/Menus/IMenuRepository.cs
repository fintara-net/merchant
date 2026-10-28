using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Menus;

public interface IMenuRepository
{
    Task AddAsync(Menu menu, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Menu>> GetAllActiveAsync(CancellationToken cancellationToken = default);
}
